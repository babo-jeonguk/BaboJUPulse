using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using BaboJUPulse.Core.Presentation.Dialogs;
using BaboJUPulse.Core.Presentation.Popup;

namespace BaboJUPulse.Tray.SharedUi;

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

    /// <summary>Optional secondary line under the body, such as a provider name.</summary>
    internal string Caption { get; init; } = string.Empty;

    /// <summary>Optional consequence rows; when present the body names their subject.</summary>
    internal IReadOnlyList<PulsePromptEffect> Effects { get; init; } = [];
}

/// <summary>One consequence row in a prompt, colored by whether it destroys something.</summary>
internal sealed record PulsePromptEffect(string Label, string Text, bool IsDestructive);

/// <summary>
/// Small UI-thread presentation boundary for owned confirmations and notices. Each
/// display gets a fresh PulsePromptDialog instance with the invoking window as owner.
/// Duplicate confirmations are rejected without consent; completed notices are retained
/// while another prompt is active so concurrent cleanup feedback is not lost. No lock is
/// held across modal dispatch.
/// </summary>
internal sealed class PulsePromptHost
{
    private const int MaximumPendingNotices = 32;

    private readonly Dispatcher _dispatcher;
    private readonly Action<Window> _attachDialogTheme;
    private readonly Func<bool> _isStopping;
    private readonly Action<string, TrayNoticeSeverity>? _persistentNoticeFallback;
    private readonly Window? _popup;
    private readonly object _gate = new();
    private readonly List<PendingNotice> _pendingNotices = [];
    private PulsePromptDialog? _activePrompt;
    private Window? _activeOwner;
    private bool _activeOwnerLost;
    private volatile bool _stopping;
    private bool _drainingNotices;

    internal PulsePromptHost(
        Dispatcher dispatcher,
        Action<Window> attachDialogTheme,
        Func<bool> isStopping,
        Action<string, TrayNoticeSeverity>? persistentNoticeFallback = null,
        Window? popup = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);
        ArgumentNullException.ThrowIfNull(isStopping);
        _dispatcher = dispatcher;
        _attachDialogTheme = attachDialogTheme;
        _isStopping = isStopping;
        _persistentNoticeFallback = persistentNoticeFallback;
        _popup = popup;
    }

    internal bool Confirm(Window owner, PulsePromptMessage message, string affirmativeText) =>
        Confirm(owner, message, affirmativeText, "Cancel");

    internal bool Confirm(
        Window owner,
        PulsePromptMessage message,
        string affirmativeText,
        string negativeText)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(affirmativeText);
        ArgumentException.ThrowIfNullOrWhiteSpace(negativeText);
        _ = ShowPrompt(owner, message, affirmativeText, negativeText, out var result);
        return result == true;
    }

    internal void ShowNotice(Window owner, PulsePromptMessage message)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(message);
        if (IsStopping())
        {
            return;
        }

        if (!CanUseOwner(owner))
        {
            ReportUnpresentedNotice(message);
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
                EnqueuePendingNoticeLocked(owner, message);
                return;
            }
        }

        var presentation = ShowPrompt(
            owner,
            message,
            affirmativeText: null,
            negativeText: null,
            out _);
        _ = presentation.ReportFallbackOnce(() => ReportUnpresentedNotice(message));
    }

    /// <summary>
    /// The sole ownerless presentation path, reserved for startup failure before a valid
    /// visible tray owner exists. It never synthesizes or reopens a tray host.
    /// </summary>
    internal PromptPresentationLatch ShowOwnerlessNotice(PulsePromptMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var presentation = new PromptPresentationLatch();
        if (!_dispatcher.CheckAccess() || IsStopping())
        {
            return presentation;
        }

        lock (_gate)
        {
            if (IsStoppingLocked() || _activePrompt is not null)
            {
                return presentation;
            }
        }

        PulsePromptDialog? prompt = null;
        var leaseAcquired = false;
        void OnContentRendered(object? sender, EventArgs e) => presentation.MarkContentRendered();
        try
        {
            prompt = new PulsePromptDialog(message, affirmativeText: null, negativeText: null);
            prompt.ContentRendered += OnContentRendered;
            _attachDialogTheme(prompt);

            lock (_gate)
            {
                if (IsStoppingLocked() || _activePrompt is not null)
                {
                    return presentation;
                }

                _activePrompt = prompt;
                _activeOwner = null;
                _activeOwnerLost = false;
                leaseAcquired = true;
            }

            _ = prompt.ShowDialog();
            presentation.MarkCompletedNormally();
            return presentation;
        }
        catch (Exception exception) when (IsPresentationFailure(exception))
        {
            Trace.TraceWarning(
                "BaboJUPulse could not display the startup failure prompt (" +
                exception.GetType().Name +
                ").");
            return presentation;
        }
        finally
        {
            if (prompt is not null)
            {
                prompt.ContentRendered -= OnContentRendered;
            }

            if (leaseAcquired && prompt is not null)
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_activePrompt, prompt))
                    {
                        _activePrompt = null;
                        _activeOwner = null;
                        _activeOwnerLost = false;
                    }
                }

                CloseWithoutConsent(prompt);
            }
        }
    }

    internal void Stop()
    {
        lock (_gate)
        {
            _stopping = true;
            _pendingNotices.Clear();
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

    internal void AttachDialog(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _attachDialogTheme(window);
    }

    private PromptPresentationLatch ShowPrompt(
        Window owner,
        PulsePromptMessage message,
        string? affirmativeText,
        string? negativeText,
        out bool? dialogResult)
    {
        var presentation = new PromptPresentationLatch();
        dialogResult = null;
        if (!CanUseOwner(owner) || IsStopping())
        {
            return presentation;
        }

        lock (_gate)
        {
            if (IsStoppingLocked() || _activePrompt is not null)
            {
                return presentation;
            }
        }

        PulsePromptDialog? prompt = null;
        var leaseAcquired = false;
        var subscribed = false;
        void OnContentRendered(object? sender, EventArgs e) => presentation.MarkContentRendered();
        try
        {
            prompt = new PulsePromptDialog(message, affirmativeText, negativeText);
            prompt.Owner = owner;
            prompt.ContentRendered += OnContentRendered;
            _attachDialogTheme(prompt);

            lock (_gate)
            {
                if (IsStoppingLocked() || _activePrompt is not null || !CanUseOwner(owner))
                {
                    return presentation;
                }

                _activePrompt = prompt;
                _activeOwner = owner;
                _activeOwnerLost = false;
                leaseAcquired = true;
            }

            owner.Closing += OnActiveOwnerClosing;
            owner.Closed += OnActiveOwnerClosed;
            subscribed = true;
            var result = prompt.ShowDialog();
            presentation.MarkCompletedNormally();
            if (IsStopping() || OwnerWasLost(prompt) || !CanUseOwner(owner))
            {
                return presentation;
            }

            dialogResult = result;
            return presentation;
        }
        catch (Exception exception) when (IsPresentationFailure(exception))
        {
            Trace.TraceWarning(
                "BaboJUPulse could not display a prompt owned by " +
                owner.GetType().Name +
                " (" +
                exception.GetType().Name +
                ").");
            return presentation;
        }
        finally
        {
            if (prompt is not null)
            {
                prompt.ContentRendered -= OnContentRendered;
            }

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

            SchedulePendingNoticeDrain();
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

    private void EnqueuePendingNoticeLocked(Window owner, PulsePromptMessage message)
    {
        if (_pendingNotices.Any(notice =>
                ReferenceEquals(notice.Owner, owner) &&
                notice.Message == message))
        {
            return;
        }

        if (_pendingNotices.Count >= MaximumPendingNotices)
        {
            var informational = _pendingNotices.FindIndex(notice =>
                notice.Message.Tone == PulsePromptTone.Information);
            if (informational < 0)
            {
                if (message.Tone == PulsePromptTone.Information)
                {
                    return;
                }

                informational = 0;
            }

            _pendingNotices.RemoveAt(informational);
        }

        _pendingNotices.Add(new PendingNotice(owner, message));
    }

    private void DrainPendingNotice()
    {
        lock (_gate)
        {
            if (_drainingNotices || _activePrompt is not null)
            {
                return;
            }

            if (_pendingNotices.Count == 0)
            {
                return;
            }

            if (IsStoppingLocked())
            {
                _pendingNotices.Clear();
                return;
            }

            _drainingNotices = true;
        }

        try
        {
            while (true)
            {
                PendingNotice pending;
                lock (_gate)
                {
                    if (_activePrompt is not null)
                    {
                        return;
                    }

                    if (IsStoppingLocked())
                    {
                        _pendingNotices.Clear();
                        return;
                    }

                    if (_pendingNotices.Count == 0)
                    {
                        return;
                    }

                    pending = _pendingNotices[0];
                    _pendingNotices.RemoveAt(0);
                }

                if (IsStopping())
                {
                    lock (_gate)
                    {
                        _pendingNotices.Clear();
                    }

                    return;
                }

                if (!CanUseOwner(pending.Owner))
                {
                    ReportUnpresentedNotice(pending.Message);
                    continue;
                }

                var presentation = ShowPrompt(
                    pending.Owner,
                    pending.Message,
                    affirmativeText: null,
                    negativeText: null,
                    out _);
                _ = presentation.ReportFallbackOnce(
                    () => ReportUnpresentedNotice(pending.Message));

                if (IsStopping())
                {
                    lock (_gate)
                    {
                        _pendingNotices.Clear();
                    }

                    return;
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _drainingNotices = false;
            }
        }
    }

    private void SchedulePendingNoticeDrain()
    {
        if (!_dispatcher.CheckAccess() ||
            _dispatcher.HasShutdownStarted ||
            _dispatcher.HasShutdownFinished)
        {
            return;
        }

        lock (_gate)
        {
            if (_drainingNotices || _activePrompt is not null || _pendingNotices.Count == 0)
            {
                return;
            }

            if (IsStoppingLocked())
            {
                _pendingNotices.Clear();
                return;
            }
        }

        try
        {
            _ = _dispatcher.InvokeAsync(DrainPendingNotice, DispatcherPriority.Normal);
        }
        catch (InvalidOperationException exception)
        {
            Trace.TraceWarning(
                "BaboJUPulse could not schedule a prompt notice (" +
                exception.GetType().Name +
                ").");
            ReportPendingNoticesAfterScheduleFailure();
        }
    }

    private void ReportPendingNoticesAfterScheduleFailure()
    {
        List<PendingNotice> pending;
        lock (_gate)
        {
            pending = [.. _pendingNotices];
            _pendingNotices.Clear();
        }

        foreach (var notice in pending)
        {
            ReportUnpresentedNotice(notice.Message);
        }
    }

    private void ReportUnpresentedNotice(PulsePromptMessage message)
    {
        if (IsStopping() || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return;
        }

        if (_persistentNoticeFallback is not { } fallback)
        {
            Trace.TraceWarning(
                "BaboJUPulse could not present a prompt notice and no persistent notice path is available.");
            return;
        }

        try
        {
            fallback(message.Body, ToFeedbackSeverity(message.Tone));
        }
        catch (Exception exception) when (IsPresentationFailure(exception))
        {
            Trace.TraceWarning(
                "BaboJUPulse could not report an unpresented prompt notice (" +
                exception.GetType().Name +
                ").");
        }
    }

    private static TrayNoticeSeverity ToFeedbackSeverity(PulsePromptTone tone) =>
        tone == PulsePromptTone.Information
            ? TrayNoticeSeverity.Information
            : TrayNoticeSeverity.Warning;

    private void RestoreOwnerFocus(Window owner)
    {
        if (ReferenceEquals(owner, _popup))
        {
            return;
        }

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

    private bool OwnerWasLost(PulsePromptDialog prompt)
    {
        lock (_gate)
        {
            return ReferenceEquals(_activePrompt, prompt) && _activeOwnerLost;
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
            XamlParseException or
            ResourceReferenceKeyNotFoundException;

    private sealed record PendingNotice(Window Owner, PulsePromptMessage Message);
}
