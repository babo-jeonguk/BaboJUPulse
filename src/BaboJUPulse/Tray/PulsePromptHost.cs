using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;

namespace BaboJUPulse.Tray;

internal enum PulsePromptTone
{
    Information,
    Caution,
    Error,
}

internal sealed record PulsePromptMessage
{
    internal PulsePromptMessage(string heading, string body, PulsePromptTone tone)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(heading);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        if (tone is not (PulsePromptTone.Information or PulsePromptTone.Caution or PulsePromptTone.Error))
        {
            throw new ArgumentOutOfRangeException(nameof(tone));
        }

        Heading = heading;
        Body = body;
        Tone = tone;
    }

    internal string Heading { get; }

    internal string Body { get; }

    internal PulsePromptTone Tone { get; }
}

/// <summary>
/// Small UI-thread presentation boundary for owned confirmations and notices. Each
/// display gets a fresh PulsePromptDialog instance with the invoking window as owner.
/// Duplicate confirmations are rejected without consent; notices complete at most one
/// bounded deferral while another prompt is active. No lock is held across modal dispatch.
/// </summary>
internal sealed class PulsePromptHost
{
    private readonly Dispatcher _dispatcher;
    private readonly Action<Window> _attachDialogTheme;
    private readonly Func<bool> _isStopping;
    private readonly object _gate = new();
    private PulsePromptDialog? _activePrompt;
    private Window? _activeOwner;
    private bool _activeOwnerLost;
    private volatile bool _stopping;
    private PendingNotice? _pendingNotice;

    internal PulsePromptHost(
        Dispatcher dispatcher,
        Action<Window> attachDialogTheme,
        Func<bool> isStopping)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);
        ArgumentNullException.ThrowIfNull(isStopping);
        _dispatcher = dispatcher;
        _attachDialogTheme = attachDialogTheme;
        _isStopping = isStopping;
    }

    internal bool Confirm(Window owner, PulsePromptMessage message, string affirmativeText)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(affirmativeText);
        return ShowPrompt(owner, message, affirmativeText) == true;
    }

    internal void ShowNotice(Window owner, PulsePromptMessage message)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(message);
        if (!CanUseOwner(owner) || IsStopping())
        {
            return;
        }

        lock (_gate)
        {
            if (IsStoppingLocked())
            {
                return;
            }

            if (_activePrompt is not null)
            {
                _pendingNotice = new PendingNotice(owner, message);
                return;
            }
        }

        _ = ShowPrompt(owner, message, affirmativeText: null);
    }

    internal void Stop()
    {
        lock (_gate)
        {
            _stopping = true;
            _pendingNotice = null;
        }

        DismissWithoutConsent();
    }

    internal void DismissWithoutConsent()
    {
        PulsePromptDialog? prompt;
        lock (_gate)
        {
            prompt = _activePrompt;
            if (prompt is not null)
            {
                _activeOwnerLost = true;
            }
        }

        if (prompt is not null)
        {
            DismissPrompt(prompt);
        }
    }

    private bool? ShowPrompt(Window owner, PulsePromptMessage message, string? affirmativeText)
    {
        if (!CanUseOwner(owner) || IsStopping())
        {
            return null;
        }

        lock (_gate)
        {
            if (IsStoppingLocked() || _activePrompt is not null)
            {
                return null;
            }
        }

        PulsePromptDialog? prompt = null;
        var leaseAcquired = false;
        var subscribed = false;
        try
        {
            prompt = new PulsePromptDialog(message, affirmativeText);
            prompt.Owner = owner;
            _attachDialogTheme(prompt);

            lock (_gate)
            {
                if (IsStoppingLocked() || _activePrompt is not null || !CanUseOwner(owner))
                {
                    return null;
                }

                _activePrompt = prompt;
                _activeOwner = owner;
                _activeOwnerLost = false;
                leaseAcquired = true;
            }

            owner.Closing += OnActiveOwnerClosing;
            owner.Closed += OnActiveOwnerClosed;
            subscribed = true;
            return prompt.ShowDialog();
        }
        catch (Exception exception) when (IsPresentationFailure(exception))
        {
            Trace.TraceWarning(
                "BaboJUPulse could not display a prompt owned by " +
                owner.GetType().Name +
                " (" +
                exception.GetType().Name +
                ").");
            return null;
        }
        finally
        {
            if (subscribed)
            {
                owner.Closing -= OnActiveOwnerClosing;
                owner.Closed -= OnActiveOwnerClosed;
            }

            var ownerLost = false;
            if (prompt is not null && leaseAcquired)
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_activePrompt, prompt))
                    {
                        _activePrompt = null;
                        _activeOwner = null;
                        ownerLost = _activeOwnerLost;
                        _activeOwnerLost = false;
                    }
                }

                CloseWithoutConsent(prompt);
            }

            if (leaseAcquired && !ownerLost)
            {
                RestoreOwnerFocus(owner);
            }

            DrainPendingNotice();
        }
    }

    private void OnActiveOwnerClosing(object? sender, CancelEventArgs e) => OnActiveOwnerLost(sender as Window);

    private void OnActiveOwnerClosed(object? sender, EventArgs e) => OnActiveOwnerLost(sender as Window);

    private void OnActiveOwnerLost(Window? owner)
    {
        PulsePromptDialog? prompt;
        lock (_gate)
        {
            if (owner is null || !ReferenceEquals(_activeOwner, owner) || _activePrompt is null)
            {
                return;
            }

            _activeOwnerLost = true;
            prompt = _activePrompt;
        }

        DismissPrompt(prompt);
    }

    private static void DismissPrompt(PulsePromptDialog prompt)
    {
        var dispatcher = prompt.Dispatcher;
        if (!dispatcher.CheckAccess())
        {
            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            {
                return;
            }

            _ = dispatcher.InvokeAsync(new Action(() => CloseWithoutConsent(prompt)));
            return;
        }

        CloseWithoutConsent(prompt);
    }

    private static void CloseWithoutConsent(PulsePromptDialog prompt)
    {
        try
        {
            prompt.Close();
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void DrainPendingNotice()
    {
        while (true)
        {
            PendingNotice? pending;
            lock (_gate)
            {
                if (_activePrompt is not null || _pendingNotice is null)
                {
                    return;
                }

                pending = _pendingNotice;
                _pendingNotice = null;
                if (IsStoppingLocked())
                {
                    return;
                }
            }

            if (!CanUseOwner(pending.Owner) || IsStopping())
            {
                continue;
            }

            _ = ShowPrompt(pending.Owner, pending.Message, affirmativeText: null);
        }
    }

    private void RestoreOwnerFocus(Window owner)
    {
        if (IsStopping() ||
            !CanUseOwner(owner) ||
            !owner.IsVisible ||
            owner.WindowState == WindowState.Minimized)
        {
            return;
        }

        try
        {
            if (!owner.IsActive)
            {
                owner.Activate();
            }

            if (!owner.IsKeyboardFocusWithin)
            {
                _ = owner.Focus();
            }
        }
        catch (InvalidOperationException)
        {
        }
    }

    private bool CanUseOwner(Window owner)
    {
        if (!_dispatcher.CheckAccess() ||
            !ReferenceEquals(owner.Dispatcher, _dispatcher) ||
            _dispatcher.HasShutdownStarted ||
            _dispatcher.HasShutdownFinished ||
            owner.Dispatcher.HasShutdownStarted ||
            owner.Dispatcher.HasShutdownFinished ||
            !owner.IsLoaded)
        {
            return false;
        }

        try
        {
            return new WindowInteropHelper(owner).Handle != IntPtr.Zero;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private bool IsStopping() =>
        _stopping || _isStopping() || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished;

    private bool IsStoppingLocked() =>
        IsStopping();

    private static bool IsPresentationFailure(Exception exception) =>
        exception is ArgumentException or
            InvalidOperationException or
            IOException or
            ExternalException or
            XamlParseException;

    private sealed record PendingNotice(Window Owner, PulsePromptMessage Message);
}
