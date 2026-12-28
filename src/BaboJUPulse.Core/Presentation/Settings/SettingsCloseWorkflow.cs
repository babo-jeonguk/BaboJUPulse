using System.Runtime.ExceptionServices;

namespace BaboJUPulse.Core.Presentation.Settings;

public enum SettingsCloseState
{
    Idle,
    PromptQueued,
    PromptOpen,
    AuthorizedClose,
    Stopping,
    Closed,
}

/// <summary>
/// Owns one Settings window's close lifecycle: policy decisions, asynchronous discard
/// prompt scheduling, generation checks, one-shot close permission, and terminal shutdown.
/// WPF stays in the Tray host; this type only schedules and reports transitions through
/// injected callbacks and never persists preference or draft state.
/// </summary>
public sealed class SettingsCloseWorkflow
{
    private readonly object _gate = new();
    private readonly Func<Action, bool> _post;
    private readonly Func<bool> _canShowPrompt;
    private readonly Func<bool?> _showPrompt;
    private readonly Action _dismissPrompt;
    private readonly Action _closeOwner;
    private readonly Action _onPromptQueued;
    private readonly Action<bool> _onPromptEnded;
    private SettingsCloseState _state = SettingsCloseState.Idle;
    private int _generation;
    private bool _allowNextClosing;
    private bool _promptModalOpen;
    private bool _ownerCloseInFlight;

    public SettingsCloseWorkflow(
        Func<Action, bool> post,
        Func<bool> canShowPrompt,
        Func<bool?> showPrompt,
        Action dismissPrompt,
        Action closeOwner,
        Action onPromptQueued,
        Action<bool> onPromptEnded)
    {
        ArgumentNullException.ThrowIfNull(post);
        ArgumentNullException.ThrowIfNull(canShowPrompt);
        ArgumentNullException.ThrowIfNull(showPrompt);
        ArgumentNullException.ThrowIfNull(dismissPrompt);
        ArgumentNullException.ThrowIfNull(closeOwner);
        ArgumentNullException.ThrowIfNull(onPromptQueued);
        ArgumentNullException.ThrowIfNull(onPromptEnded);

        _post = post;
        _canShowPrompt = canShowPrompt;
        _showPrompt = showPrompt;
        _dismissPrompt = dismissPrompt;
        _closeOwner = closeOwner;
        _onPromptQueued = onPromptQueued;
        _onPromptEnded = onPromptEnded;
    }

    public SettingsCloseState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    public bool CanBeginBusy
    {
        get
        {
            lock (_gate)
            {
                return _state == SettingsCloseState.Idle;
            }
        }
    }

    public bool IsConfirming
    {
        get
        {
            lock (_gate)
            {
                return IsConfirmingLocked();
            }
        }
    }

    public bool IsStoppingOrClosed
    {
        get
        {
            lock (_gate)
            {
                return _state is SettingsCloseState.Stopping or SettingsCloseState.Closed;
            }
        }
    }

    public bool RequestWindowDismiss(bool isDirty, bool isBusy)
    {
        int generation;
        lock (_gate)
        {
            if (_state is SettingsCloseState.Stopping or SettingsCloseState.Closed)
            {
                return false;
            }

            var decision = SettingsClosePolicy.Decide(
                SettingsCloseIntent.WindowDismiss,
                isDirty,
                isBusy,
                IsConfirmingLocked());
            if (decision == SettingsCloseDecision.Close)
            {
                return false;
            }

            if (decision == SettingsCloseDecision.Block ||
                _state != SettingsCloseState.Idle)
            {
                return true;
            }

            _state = SettingsCloseState.PromptQueued;
            generation = ++_generation;
        }

        try
        {
            _onPromptQueued();
        }
        catch (Exception)
        {
            AbandonQueuedPrompt(generation);
            throw;
        }

        if (!TryPostPrompt(generation))
        {
            AbandonQueuedPrompt(generation);
        }

        return true;
    }

    public void RequestExplicitCancel(bool isDirty, bool isBusy)
    {
        lock (_gate)
        {
            if (SettingsClosePolicy.Decide(
                    SettingsCloseIntent.ExplicitCancel,
                    isDirty,
                    isBusy,
                    IsConfirmingLocked()) != SettingsCloseDecision.Close ||
                _state != SettingsCloseState.Idle)
            {
                return;
            }

            _state = SettingsCloseState.AuthorizedClose;
            _allowNextClosing = true;
            _generation++;
        }

        CompleteAuthorizedClose(notifyPromptEnded: false);
    }

    public bool ConsumeAuthorizedClose()
    {
        lock (_gate)
        {
            var allowed = _allowNextClosing;
            _allowNextClosing = false;
            return allowed;
        }
    }

    /// <summary>
    /// Marks the owner closing terminal state and attempts a forced close without waiting.
    /// The Tray host's close callback is expected to close a loaded window synchronously
    /// (raising <see cref="MarkClosed"/>) or defer until it loads. If a close attempt
    /// throws, is vetoed, or remains deferred, the state stays <see cref="SettingsCloseState.Stopping"/>
    /// with no close in flight so a later explicit shutdown request can retry once.
    /// </summary>
    public void BeginShutdown()
    {
        var dismiss = false;
        var closeNow = false;
        lock (_gate)
        {
            if (_state == SettingsCloseState.Closed)
            {
                return;
            }

            if (_state == SettingsCloseState.Stopping)
            {
                if (_promptModalOpen)
                {
                    dismiss = true;
                }
                else
                {
                    closeNow = true;
                }
            }
            else
            {
                var previous = _state;
                _state = SettingsCloseState.Stopping;
                _generation++;
                if (_promptModalOpen)
                {
                    dismiss = true;
                }
                else if (previous is SettingsCloseState.PromptQueued or SettingsCloseState.Idle ||
                         previous == SettingsCloseState.AuthorizedClose && !_ownerCloseInFlight)
                {
                    closeNow = true;
                }
            }
        }

        if (dismiss)
        {
            DismissPromptSafely();
        }

        if (closeNow)
        {
            CloseOwnerAfterShutdown();
        }
    }

    public void MarkClosed()
    {
        lock (_gate)
        {
            if (_state == SettingsCloseState.Closed)
            {
                return;
            }

            _state = SettingsCloseState.Closed;
            _generation++;
            _allowNextClosing = false;
            _promptModalOpen = false;
            _ownerCloseInFlight = false;
        }
    }

    private bool IsConfirmingLocked() =>
        _state is SettingsCloseState.PromptQueued or
            SettingsCloseState.PromptOpen or
            SettingsCloseState.AuthorizedClose;

    private bool TryPostPrompt(int generation)
    {
        try
        {
            return _post(() => ShowPrompt(generation));
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (Exception)
        {
            AbandonQueuedPrompt(generation);
            throw;
        }
    }

    private void AbandonQueuedPrompt(int generation)
    {
        lock (_gate)
        {
            if (_state != SettingsCloseState.PromptQueued || _generation != generation)
            {
                return;
            }

            _state = SettingsCloseState.Idle;
            _generation++;
        }

        _onPromptEnded(false);
    }

    private void ShowPrompt(int generation)
    {
        lock (_gate)
        {
            if (_state != SettingsCloseState.PromptQueued || _generation != generation)
            {
                return;
            }
        }

        bool canShow;
        try
        {
            canShow = _canShowPrompt();
        }
        catch (Exception)
        {
            AbandonQueuedPrompt(generation);
            throw;
        }

        if (!canShow)
        {
            AbandonQueuedPrompt(generation);
            return;
        }

        lock (_gate)
        {
            if (_state != SettingsCloseState.PromptQueued || _generation != generation)
            {
                return;
            }

            _state = SettingsCloseState.PromptOpen;
            _promptModalOpen = true;
        }

        bool? result = null;
        Exception? failure = null;
        try
        {
            result = _showPrompt();
        }
        catch (InvalidOperationException)
        {
            result = null;
        }
        catch (Exception exception) when (IsUnexpectedPromptFailure(exception))
        {
            failure = exception;
        }

        HandlePromptResult(generation, result == true);
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private void HandlePromptResult(int generation, bool consent)
    {
        var afterPromptEnded = false;
        var afterAuthorizedClose = false;
        var afterShutdown = false;
        lock (_gate)
        {
            _promptModalOpen = false;
            if (_state == SettingsCloseState.Closed)
            {
                return;
            }

            if (_state == SettingsCloseState.Stopping)
            {
                afterShutdown = true;
            }
            else if (_state == SettingsCloseState.PromptOpen && _generation == generation)
            {
                if (consent)
                {
                    _state = SettingsCloseState.AuthorizedClose;
                    _allowNextClosing = true;
                    _generation++;
                    afterAuthorizedClose = true;
                }
                else
                {
                    _state = SettingsCloseState.Idle;
                    _generation++;
                    afterPromptEnded = true;
                }
            }
            else
            {
                return;
            }
        }

        if (afterShutdown)
        {
            CloseOwnerAfterShutdown();
        }
        else if (afterAuthorizedClose)
        {
            CompleteAuthorizedClose(notifyPromptEnded: true);
        }
        else if (afterPromptEnded)
        {
            _onPromptEnded(false);
        }
    }

    private void CompleteAuthorizedClose(bool notifyPromptEnded)
    {
        lock (_gate)
        {
            if (_state != SettingsCloseState.AuthorizedClose || _ownerCloseInFlight)
            {
                return;
            }

            _allowNextClosing = true;
            _ownerCloseInFlight = true;
        }

        try
        {
            if (notifyPromptEnded)
            {
                _onPromptEnded(true);
            }
        }
        finally
        {
            try
            {
                var ownerAlreadyClosed = false;
                lock (_gate)
                {
                    ownerAlreadyClosed = _state == SettingsCloseState.Closed;
                }

                if (!ownerAlreadyClosed)
                {
                    InvokeCloseOwner();
                }
            }
            finally
            {
                lock (_gate)
                {
                    _allowNextClosing = false;
                    _ownerCloseInFlight = false;
                    if (_state == SettingsCloseState.AuthorizedClose)
                    {
                        _state = SettingsCloseState.Idle;
                        _generation++;
                    }
                }
            }
        }
    }

    private void CloseOwnerAfterShutdown()
    {
        lock (_gate)
        {
            if (_state != SettingsCloseState.Stopping ||
                _promptModalOpen ||
                _ownerCloseInFlight)
            {
                return;
            }

            _ownerCloseInFlight = true;
            _allowNextClosing = true;
        }

        try
        {
            InvokeCloseOwner();
        }
        finally
        {
            lock (_gate)
            {
                _allowNextClosing = false;
                _ownerCloseInFlight = false;
            }
        }
    }

    private static bool IsUnexpectedPromptFailure(Exception exception) =>
        exception is not OutOfMemoryException;

    private void DismissPromptSafely()
    {
        try
        {
            _dismissPrompt();
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void InvokeCloseOwner()
    {
        try
        {
            _closeOwner();
        }
        catch (InvalidOperationException)
        {
        }
    }
}
