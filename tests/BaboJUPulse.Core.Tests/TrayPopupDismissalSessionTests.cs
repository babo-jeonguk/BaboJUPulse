using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

public sealed class TrayPopupDismissalSessionTests
{
    [Fact]
    public void OutsidePointerInGuardHidesAndLateTickCannotActivateReopen()
    {
        var popup = new PopupSessionHarness();
        popup.Send(PopupSignal.OpenRequested);
        var guard = popup.Session.PendingWork;
        Assert.Equal(PopupWorkKind.OpeningGuard, guard.Kind);
        Assert.True(guard.Ticket > 0);

        popup.IsActive = false;
        popup.PointerDown = true;
        _ = popup.Send(PopupSignal.Deactivated);
        Assert.Equal(PopupEffectKind.Hide, popup.LastEffect);
        Assert.False(popup.IsVisible);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);

        var effects = popup.Effects.Count;
        var late = popup.Send(PopupSignal.GuardElapsed, guard.Ticket);
        Assert.Equal(PopupEffectKind.None, late.Kind);
        Assert.Equal(effects, popup.Effects.Count);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateGuard));
        Assert.False(popup.IsVisible);
    }

    [Fact]
    public void BothOpeningActivationsFailAndWindowSettlesHidden()
    {
        var popup = new PopupSessionHarness { ActivationSucceeds = false };
        popup.Send(PopupSignal.OpenRequested);
        Assert.Equal(1, popup.Count(PopupEffectKind.ActivateInitial));
        var guard = popup.Session.PendingWork;
        Assert.Equal(PopupWorkKind.OpeningGuard, guard.Kind);

        _ = popup.Send(PopupSignal.GuardElapsed, guard.Ticket);

        Assert.Equal(1, popup.Count(PopupEffectKind.ActivateGuard));
        Assert.Equal(1, popup.Count(PopupEffectKind.Hide));
        Assert.False(popup.IsVisible);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        Assert.Equal(
            [PopupEffectKind.Show, PopupEffectKind.ActivateInitial, PopupEffectKind.ActivateGuard, PopupEffectKind.Hide],
            popup.EffectKinds.ToArray());
    }

    [Fact]
    public void ReadFocusLossThenEndInsideGuardHidesWithoutAnyActivation()
    {
        var popup = new PopupSessionHarness();
        long guardTicket = 0;
        popup.DuringShow = () =>
        {
            guardTicket = popup.Session.PendingWork.Ticket;
            popup.ManualRead = true;
            popup.IsActive = false;
            _ = popup.Send(PopupSignal.Deactivated);
        };
        popup.Send(PopupSignal.OpenRequested);

        Assert.True(popup.IsVisible);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateInitial));
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);

        popup.ManualRead = false;
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.ReadChanged);
        Assert.Equal(1, popup.Count(PopupEffectKind.Hide));
        Assert.False(popup.IsVisible);

        var late = popup.Send(PopupSignal.GuardElapsed, guardTicket);
        Assert.Equal(PopupEffectKind.None, late.Kind);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateGuard));
    }

    [Fact]
    public void ReadHoldSurvivesGuardThenEndsOnce()
    {
        var popup = new PopupSessionHarness();
        popup.ManualRead = true;
        popup.Send(PopupSignal.OpenRequested);
        var guardTicket = FindGuardTicket(popup);
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);

        var guard = popup.Send(PopupSignal.GuardElapsed, guardTicket);
        Assert.Equal(PopupEffectKind.None, guard.Kind);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateGuard));

        popup.ManualRead = false;
        _ = popup.Send(PopupSignal.ReadChanged);
        _ = popup.Send(PopupSignal.ReadChanged);
        Assert.Equal(1, popup.Count(PopupEffectKind.Hide));
        Assert.False(popup.IsVisible);
    }

    [Fact]
    public void NoSecondEventForLaterOutsideClickUntilReadEnds()
    {
        var popup = new PopupSessionHarness();
        popup.Send(PopupSignal.OpenRequested);
        popup.ManualRead = true;
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);
        var hideCount = popup.Count(PopupEffectKind.Hide);
        Assert.Equal(0, hideCount);

        // The later outside click produces no second Deactivated signal while inactive.
        Assert.True(popup.IsVisible);
        popup.ManualRead = false;
        _ = popup.Send(PopupSignal.ReadChanged);
        Assert.Equal(1, popup.Count(PopupEffectKind.Hide));

        _ = popup.Send(PopupSignal.Deactivated);
        Assert.Equal(1, popup.Count(PopupEffectKind.Hide));
    }

    [Fact]
    public void ReactivationDuringReadPreventsCompletionFromHidingActivePopup()
    {
        var popup = new PopupSessionHarness();
        popup.Send(PopupSignal.OpenRequested);
        popup.ManualRead = true;
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);
        popup.IsActive = true;
        _ = popup.Send(PopupSignal.Activated);

        popup.ManualRead = false;
        _ = popup.Send(PopupSignal.ReadChanged);

        Assert.Equal(0, popup.Count(PopupEffectKind.Hide));
        Assert.True(popup.IsVisible);
    }

    [Fact]
    public void ModalWinsOverPointerAndReadEndThenOuterCloseRestoresOnce()
    {
        var popup = new PopupSessionHarness();
        popup.Send(PopupSignal.OpenRequested);
        popup.IsActive = false;
        popup.ManualRead = true;
        popup.PointerDown = true;
        popup.IsOwnModal = true;
        _ = popup.Send(PopupSignal.Deactivated);
        Assert.Equal(0, popup.Count(PopupEffectKind.Hide));

        popup.ManualRead = false;
        _ = popup.Send(PopupSignal.ReadChanged);
        Assert.Equal(0, popup.Count(PopupEffectKind.Hide));

        popup.IsOwnModal = false;
        popup.PointerDown = false;
        _ = popup.Send(PopupSignal.ModalLeft);
        var restore = popup.Session.PendingWork;
        Assert.Equal(PopupWorkKind.DeferredRestore, restore.Kind);
        popup.DuringActivate = () =>
        {
            popup.IsActive = true;
            _ = popup.Send(PopupSignal.Activated);
        };
        _ = popup.Send(PopupSignal.RestoreDue, restore.Ticket);

        Assert.Equal(1, popup.Count(PopupEffectKind.ActivateRestore));
        Assert.Equal(0, popup.Count(PopupEffectKind.Hide));
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        Assert.True(popup.IsVisible);
        var late = popup.Send(PopupSignal.RestoreDue, restore.Ticket);
        Assert.Equal(PopupEffectKind.None, late.Kind);
    }

    [Fact]
    public void DialogThatDeactivatesThePopupBeforeTheModalLoopStartsKeepsAndRestoresIt()
    {
        var popup = SettledPopup();

        // WPF disables the popup, shows the dialog, and only then enters the modal loop.
        popup.IsOwnModal = true;
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);
        Assert.True(popup.IsVisible);
        _ = popup.Send(PopupSignal.ModalEntered);

        // Closing activates the popup before the modal loop ends.
        popup.IsActive = true;
        _ = popup.Send(PopupSignal.Activated);
        popup.IsOwnModal = false;
        _ = popup.Send(PopupSignal.ModalLeft);
        _ = popup.Send(PopupSignal.RestoreDue, popup.Session.PendingWork.Ticket);

        Assert.True(popup.IsVisible);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateRestore));
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);
        Assert.False(popup.IsVisible);
    }

    [Fact]
    public void DialogThatClosesBeforeItsModalLoopReturnsThePopupToNormalDismissal()
    {
        var popup = SettledPopup();
        popup.IsOwnModal = true;
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);

        popup.IsOwnModal = false;
        popup.IsActive = true;
        _ = popup.Send(PopupSignal.Activated);
        Assert.True(popup.IsVisible);

        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);
        Assert.False(popup.IsVisible);
    }

    [Fact]
    public void GuardDuringModalDoesNotActivateOwner()
    {
        var popup = new PopupSessionHarness();
        long guardTicket = 0;
        popup.DuringShow = () =>
        {
            guardTicket = popup.Session.PendingWork.Ticket;
            popup.IsOwnModal = true;
            _ = popup.Send(PopupSignal.ModalEntered);
        };
        popup.Send(PopupSignal.OpenRequested);

        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateInitial));
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        var late = popup.Send(PopupSignal.GuardElapsed, guardTicket);
        Assert.Equal(PopupEffectKind.None, late.Kind);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateGuard));

        popup.IsOwnModal = false;
        _ = popup.Send(PopupSignal.ModalLeft);
        var restore = popup.Session.PendingWork;
        _ = popup.Send(PopupSignal.RestoreDue, restore.Ticket);
        Assert.Equal(1, popup.Count(PopupEffectKind.ActivateRestore));
    }

    [Fact]
    public void ModalReentryInvalidatesQueuedRestoreAndOldActivationResult()
    {
        var popup = new PopupSessionHarness();
        popup.Send(PopupSignal.OpenRequested);
        popup.IsActive = false;
        popup.IsOwnModal = true;
        _ = popup.Send(PopupSignal.ModalEntered);
        popup.IsOwnModal = false;
        _ = popup.Send(PopupSignal.ModalLeft);
        var firstRestore = popup.Session.PendingWork;

        popup.IsOwnModal = true;
        _ = popup.Send(PopupSignal.ModalEntered);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        _ = popup.Send(PopupSignal.RestoreDue, firstRestore.Ticket);
        popup.IsOwnModal = false;
        _ = popup.Send(PopupSignal.ModalLeft);
        var secondRestore = popup.Session.PendingWork;
        Assert.NotEqual(firstRestore.Ticket, secondRestore.Ticket);

        popup.ActivationSucceeds = false;
        popup.DuringActivate = () =>
        {
            popup.IsOwnModal = true;
            _ = popup.Send(PopupSignal.ModalEntered);
        };
        _ = popup.Send(PopupSignal.RestoreDue, secondRestore.Ticket);
        Assert.Equal(0, popup.Count(PopupEffectKind.Hide));

        popup.DuringActivate = null;
        popup.IsOwnModal = false;
        _ = popup.Send(PopupSignal.ModalLeft);
        var thirdRestore = popup.Session.PendingWork;
        Assert.NotEqual(secondRestore.Ticket, thirdRestore.Ticket);
        popup.ActivationSucceeds = true;
        _ = popup.Send(PopupSignal.RestoreDue, thirdRestore.Ticket);

        Assert.Equal(2, popup.Count(PopupEffectKind.ActivateRestore));
        Assert.True(popup.IsVisible);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FocusLossWithoutPointerKeepsTheQueuedRestore(bool manualRead)
    {
        var popup = QueuedRestoreAfterDialog();
        var restore = popup.Session.PendingWork;
        popup.ManualRead = manualRead;
        popup.IsActive = false;

        _ = popup.Send(PopupSignal.Deactivated);

        Assert.True(popup.IsVisible);
        Assert.Equal(restore, popup.Session.PendingWork);
        _ = popup.Send(PopupSignal.RestoreDue, restore.Ticket);
        Assert.Equal(1, popup.Count(PopupEffectKind.ActivateRestore));
        Assert.True(popup.IsVisible);
        Assert.True(popup.IsActive);
    }

    [Fact]
    public void OutsidePointerInvalidatesTheQueuedRestore()
    {
        var popup = QueuedRestoreAfterDialog();
        var restore = popup.Session.PendingWork;
        popup.IsActive = false;
        popup.PointerDown = true;

        _ = popup.Send(PopupSignal.Deactivated);
        _ = popup.Send(PopupSignal.RestoreDue, restore.Ticket);

        Assert.False(popup.IsVisible);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateRestore));
    }

    [Fact]
    public void AlreadyActiveAfterDialogNeedsNoActivateAndFailedRestoreHides()
    {
        var active = new PopupSessionHarness();
        active.Send(PopupSignal.OpenRequested);
        active.IsActive = false;
        active.IsOwnModal = true;
        _ = active.Send(PopupSignal.ModalEntered);
        active.IsOwnModal = false;
        _ = active.Send(PopupSignal.ModalLeft);
        var activeRestore = active.Session.PendingWork;
        active.IsActive = true;
        _ = active.Send(PopupSignal.RestoreDue, activeRestore.Ticket);
        Assert.Equal(0, active.Count(PopupEffectKind.ActivateRestore));
        Assert.Equal(PopupWorkKind.None, active.Session.PendingWork.Kind);

        var failed = new PopupSessionHarness();
        failed.Send(PopupSignal.OpenRequested);
        failed.IsActive = false;
        failed.IsOwnModal = true;
        _ = failed.Send(PopupSignal.ModalEntered);
        failed.IsOwnModal = false;
        _ = failed.Send(PopupSignal.ModalLeft);
        var failedRestore = failed.Session.PendingWork;
        failed.ActivationSucceeds = false;
        _ = failed.Send(PopupSignal.RestoreDue, failedRestore.Ticket);
        Assert.Equal(1, failed.Count(PopupEffectKind.ActivateRestore));
        Assert.Equal(1, failed.Count(PopupEffectKind.Hide));
        Assert.False(failed.IsVisible);
    }

    [Fact]
    public void EscapeCloseOrExitInvalidatesTimerAndRestoreWithoutStoppingProvider()
    {
        var popup = new PopupSessionHarness();
        popup.Send(PopupSignal.OpenRequested);
        popup.ManualRead = true;
        var guard = popup.Session.PendingWork;
        _ = popup.Send(PopupSignal.DismissRequested);
        Assert.Equal(PopupEffectKind.Hide, popup.LastEffect);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        Assert.True(popup.ManualRead);

        var lateGuard = popup.Send(PopupSignal.GuardElapsed, guard.Ticket);
        Assert.Equal(PopupEffectKind.None, lateGuard.Kind);

        popup.ManualRead = false;
        popup.Send(PopupSignal.OpenRequested);
        popup.IsActive = false;
        popup.IsOwnModal = true;
        _ = popup.Send(PopupSignal.ModalEntered);
        popup.IsOwnModal = false;
        _ = popup.Send(PopupSignal.ModalLeft);
        var restore = popup.Session.PendingWork;
        _ = popup.Send(PopupSignal.DismissRequested);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        _ = popup.Send(PopupSignal.RestoreDue, restore.Ticket);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateRestore));

        popup.ManualRead = true;
        var exit = popup.Send(PopupSignal.ExitRequested);
        Assert.Equal(PopupEffectKind.CloseForExit, exit.Kind);
        Assert.True(popup.Session.IsExiting);
        var secondExit = popup.Send(PopupSignal.ExitRequested);
        Assert.Equal(PopupEffectKind.None, secondExit.Kind);
        var reopen = popup.Send(PopupSignal.OpenRequested);
        Assert.Equal(PopupEffectKind.None, reopen.Kind);
        _ = popup.Send(PopupSignal.Closed);
        Assert.True(popup.Session.IsExiting);
        Assert.True(popup.ManualRead);
    }

    [Fact]
    public void ExitWithAnOpenDialogNeverRestoresOrReopensThePopupWhileShutdownWaits()
    {
        var popup = new PopupSessionHarness();
        popup.Send(PopupSignal.OpenRequested);
        _ = popup.Send(PopupSignal.GuardElapsed, popup.Session.PendingWork.Ticket);
        popup.IsActive = false;
        popup.IsOwnModal = true;
        _ = popup.Send(PopupSignal.ModalEntered);

        var start = popup.Send(PopupSignal.ExitStarted);
        Assert.Equal(PopupEffectKind.Hide, start.Kind);
        Assert.True(popup.Session.IsExiting);
        var effects = popup.Effects.Count;

        // The dialog closes and every later callback runs before the shutdown drain ends.
        popup.IsOwnModal = false;
        _ = popup.Send(PopupSignal.ModalLeft);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        _ = popup.Send(PopupSignal.OpenRequested);
        _ = popup.Send(PopupSignal.ReadChanged);
        _ = popup.Send(PopupSignal.ExitStarted);
        Assert.Equal(effects, popup.Effects.Count);
        Assert.False(popup.IsVisible);

        Assert.Equal(PopupEffectKind.CloseForExit, popup.Send(PopupSignal.ExitRequested).Kind);
        Assert.Equal(PopupEffectKind.None, popup.Send(PopupSignal.ExitRequested).Kind);
    }

    [Fact]
    public void ExitInvalidatesARestoreThatWasAlreadyQueued()
    {
        var popup = QueuedRestoreAfterDialog();
        var restore = popup.Session.PendingWork;
        popup.IsActive = false;

        _ = popup.Send(PopupSignal.ExitStarted);
        _ = popup.Send(PopupSignal.RestoreDue, restore.Ticket);

        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        Assert.Equal(0, popup.Count(PopupEffectKind.ActivateRestore));
        Assert.False(popup.IsVisible);
    }

    [Fact]
    public void ExitWhileHiddenHasNoEffectUntilTheFinalClose()
    {
        var popup = new PopupSessionHarness();

        Assert.Equal(PopupEffectKind.None, popup.Send(PopupSignal.ExitStarted).Kind);
        Assert.Equal(PopupEffectKind.None, popup.Send(PopupSignal.OpenRequested).Kind);
        Assert.Equal(PopupEffectKind.CloseForExit, popup.Send(PopupSignal.ExitRequested).Kind);
    }

    [Fact]
    public void HiddenDialogAndOldCallbacksCannotOpenNewSession()
    {
        var popup = new PopupSessionHarness();
        Assert.Equal(PopupEffectKind.None, popup.Send(PopupSignal.ModalEntered).Kind);
        Assert.Equal(PopupEffectKind.None, popup.Send(PopupSignal.ModalLeft).Kind);
        popup.IsOwnModal = true;
        Assert.Equal(PopupEffectKind.None, popup.Send(PopupSignal.OpenRequested).Kind);
        popup.IsOwnModal = false;

        var firstShow = popup.Send(PopupSignal.OpenRequested);
        var firstGuard = popup.Session.PendingWork;
        _ = popup.Send(PopupSignal.DismissRequested);
        popup.DuringShow = () =>
        {
            popup.IsVisible = false;
            _ = popup.Send(PopupSignal.Hidden);
        };
        var initialActivations = popup.Count(PopupEffectKind.ActivateInitial);
        var hiddenDuringShow = popup.Send(PopupSignal.OpenRequested);
        popup.DuringShow = null;
        Assert.Equal(PopupEffectKind.Show, hiddenDuringShow.Kind);
        Assert.Equal(initialActivations, popup.Count(PopupEffectKind.ActivateInitial));
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
        Assert.NotEqual(firstShow.Ticket, hiddenDuringShow.Ticket);
        var secondShow = popup.Send(PopupSignal.OpenRequested);
        var secondGuard = popup.Session.PendingWork;

        Assert.NotEqual(firstShow.Ticket, secondShow.Ticket);
        Assert.NotEqual(firstGuard.Ticket, secondGuard.Ticket);
        Assert.Equal(PopupEffectKind.None, popup.Send(PopupSignal.Shown, firstShow.Ticket).Kind);
        Assert.Equal(PopupEffectKind.None, popup.Send(PopupSignal.GuardElapsed, firstGuard.Ticket).Kind);
        Assert.Equal(secondGuard, popup.Session.PendingWork);
    }

    [Fact]
    public void ReadStateAlreadyRunningOnReopenOrClearedByDataContextReplacement()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var viewModel = new TrayPopupViewModel(time, TimeSpan.FromSeconds(3));
        var accountId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.Refreshing, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        var popup = new PopupSessionHarness
        {
            ManualRead = viewModel.IsExplicitManualReadRunning,
        };
        Assert.True(popup.ManualRead);

        popup.Send(PopupSignal.OpenRequested);
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);
        Assert.True(popup.IsVisible);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.Ready, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        popup.ManualRead = viewModel.IsExplicitManualReadRunning;
        Assert.False(popup.ManualRead);
        _ = popup.Send(PopupSignal.ReadChanged);
        Assert.False(popup.IsVisible);

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.Refreshing, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        popup.ManualRead = viewModel.IsExplicitManualReadRunning;
        popup.Send(PopupSignal.OpenRequested);
        popup.IsActive = false;
        _ = popup.Send(PopupSignal.Deactivated);
        Assert.True(popup.IsVisible);
        Assert.Equal(PopupWorkKind.None, popup.Session.PendingWork.Kind);
    }

    private static PopupSessionHarness SettledPopup()
    {
        var popup = new PopupSessionHarness();
        popup.Send(PopupSignal.OpenRequested);
        _ = popup.Send(PopupSignal.GuardElapsed, popup.Session.PendingWork.Ticket);
        return popup;
    }

    private static PopupSessionHarness QueuedRestoreAfterDialog()
    {
        var popup = SettledPopup();
        popup.IsActive = false;
        popup.IsOwnModal = true;
        _ = popup.Send(PopupSignal.ModalEntered);
        popup.IsOwnModal = false;
        popup.IsActive = true;
        _ = popup.Send(PopupSignal.ModalLeft);
        Assert.Equal(PopupWorkKind.DeferredRestore, popup.Session.PendingWork.Kind);
        return popup;
    }

    private static long FindGuardTicket(PopupSessionHarness popup)
    {
        foreach (var work in popup.WorkHistory)
        {
            if (work.Kind == PopupWorkKind.OpeningGuard)
            {
                return work.Ticket;
            }
        }

        throw new InvalidOperationException("The opening guard ticket was not recorded.");
    }
}

internal sealed class PopupSessionHarness
{
    private readonly List<PopupEffect> _effects = [];
    private readonly List<PopupWork> _workHistory = [];

    internal TrayPopupDismissalSession Session { get; } = new();

    internal bool IsVisible { get; set; }

    internal bool IsActive { get; set; }

    internal bool IsOwnModal { get; set; }

    internal bool ManualRead { get; set; }

    internal bool PointerDown { get; set; }

    internal bool ActivationSucceeds { get; set; } = true;

    internal Action? DuringShow { get; set; }

    internal Action? DuringActivate { get; set; }

    internal IReadOnlyList<PopupEffect> Effects => _effects;

    internal IReadOnlyList<PopupWork> WorkHistory => _workHistory;

    internal PopupEffectKind LastEffect =>
        _effects.Count == 0 ? PopupEffectKind.None : _effects[^1].Kind;

    internal IReadOnlyList<PopupEffectKind> EffectKinds =>
        [.. _effects.Select(effect => effect.Kind)];

    internal int Count(PopupEffectKind kind) =>
        _effects.Count(effect => effect.Kind == kind);

    internal PopupEffect Send(PopupSignal signal, long ticket = 0)
    {
        var effect = Session.Step(
            signal,
            new PopupFacts(IsActive, IsOwnModal, ManualRead, PointerDown),
            ticket);
        if (effect.Kind != PopupEffectKind.None)
        {
            _effects.Add(effect);
        }

        var work = Session.PendingWork;
        if (work.Kind != PopupWorkKind.None)
        {
            _workHistory.Add(work);
        }

        Perform(effect);
        return effect;
    }

    private void Perform(PopupEffect effect)
    {
        switch (effect.Kind)
        {
            case PopupEffectKind.Show:
                IsVisible = true;
                DuringShow?.Invoke();
                _ = Send(PopupSignal.Shown, effect.Ticket);
                return;
            case PopupEffectKind.Hide:
                IsVisible = false;
                IsActive = false;
                _ = Send(PopupSignal.Hidden);
                return;
            case PopupEffectKind.ActivateInitial:
            case PopupEffectKind.ActivateGuard:
            case PopupEffectKind.ActivateRestore:
            case PopupEffectKind.ActivateByUser:
                DuringActivate?.Invoke();
                if (ActivationSucceeds && IsVisible)
                {
                    IsActive = true;
                }

                _ = Send(PopupSignal.ActivationFinished, effect.Ticket);
                return;
            case PopupEffectKind.CloseForExit:
                IsVisible = false;
                IsActive = false;
                return;
            default:
                return;
        }
    }
}
