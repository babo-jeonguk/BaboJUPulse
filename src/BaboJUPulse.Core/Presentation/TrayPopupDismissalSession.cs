namespace BaboJUPulse.Core.Presentation;

public enum PopupSignal
{
    OpenRequested,
    Shown,
    Activated,
    Deactivated,
    GuardElapsed,
    ModalEntered,
    ModalLeft,
    RestoreDue,
    ActivationFinished,
    ReadChanged,
    DismissRequested,
    Hidden,
    ExitStarted,
    ExitRequested,
    Closed,
}

public readonly record struct PopupFacts(
    bool IsActive,
    bool OwnModal,
    bool ManualRead,
    bool PointerDown);

public enum PopupEffectKind
{
    None,
    Show,
    ActivateInitial,
    ActivateGuard,
    ActivateRestore,
    ActivateByUser,
    Hide,
    CloseForExit,
}

public readonly record struct PopupEffect(PopupEffectKind Kind, long Ticket);

public enum PopupWorkKind
{
    None,
    OpeningGuard,
    DeferredRestore,
}

public readonly record struct PopupWork(PopupWorkKind Kind, long Ticket);

/// <summary>
/// Owns the Tray Popup dismissal session as one dispatcher-confined state machine. Each
/// event returns at most one physical effect; one-shot work and activation completions
/// carry non-reused tickets so stale callbacks cannot hide or activate a newer session.
/// The WPF host supplies real window facts and performs the requested effect.
/// </summary>
public sealed class TrayPopupDismissalSession
{
    private enum DismissalPhase
    {
        Hidden,
        Opening,
        Normal,
        HeldInactiveForRead,
        Modal,
        RestoreQueued,
        Exiting,
    }

    private DismissalPhase _phase = DismissalPhase.Hidden;
    private bool _closeRequested;
    private bool _closed;
    private long _nextTicket;
    private long _openingTicket;
    private long _guardTicket;
    private long _restoreTicket;
    private long _activationTicket;
    private PopupEffectKind _activationKind;

    public PopupWork PendingWork
    {
        get
        {
            if (_phase == DismissalPhase.Opening && _guardTicket != 0)
            {
                return new PopupWork(PopupWorkKind.OpeningGuard, _guardTicket);
            }

            if (_phase == DismissalPhase.RestoreQueued && _restoreTicket != 0)
            {
                return new PopupWork(PopupWorkKind.DeferredRestore, _restoreTicket);
            }

            return default;
        }
    }

    public bool IsExiting => _phase == DismissalPhase.Exiting || _closed;

    public PopupEffect Step(PopupSignal signal, PopupFacts facts, long ticket = 0)
    {
        if (signal == PopupSignal.Closed)
        {
            return OnClosed();
        }

        if (signal == PopupSignal.ExitRequested)
        {
            return OnExitRequested();
        }

        if (_closed || _phase == DismissalPhase.Exiting)
        {
            return default;
        }

        return signal switch
        {
            PopupSignal.OpenRequested => OnOpenRequested(facts),
            PopupSignal.Shown => OnShown(facts, ticket),
            PopupSignal.Activated => OnActivated(facts),
            PopupSignal.Deactivated => OnDeactivated(facts),
            PopupSignal.GuardElapsed => OnGuardElapsed(facts, ticket),
            PopupSignal.ModalEntered => OnModalEntered(),
            PopupSignal.ModalLeft => OnModalLeft(facts),
            PopupSignal.RestoreDue => OnRestoreDue(facts, ticket),
            PopupSignal.ActivationFinished => OnActivationFinished(facts, ticket),
            PopupSignal.ReadChanged => OnReadChanged(facts),
            PopupSignal.DismissRequested => OnDismissRequested(),
            PopupSignal.Hidden => OnHidden(),
            PopupSignal.ExitStarted => OnExitStarted(),
            _ => default,
        };
    }

    private bool IsVisiblePhase =>
        _phase is DismissalPhase.Opening or
            DismissalPhase.Normal or
            DismissalPhase.HeldInactiveForRead or
            DismissalPhase.Modal or
            DismissalPhase.RestoreQueued;

    private PopupEffect OnOpenRequested(PopupFacts facts)
    {
        if (facts.OwnModal || _phase is DismissalPhase.Modal or DismissalPhase.RestoreQueued)
        {
            return default;
        }

        if (_phase == DismissalPhase.Hidden)
        {
            _phase = DismissalPhase.Opening;
            _openingTicket = NextTicket();
            _guardTicket = NextTicket();
            _activationTicket = 0;
            _activationKind = PopupEffectKind.None;
            return new PopupEffect(PopupEffectKind.Show, _openingTicket);
        }

        var activation = StartActivation(PopupEffectKind.ActivateByUser);
        return new PopupEffect(PopupEffectKind.ActivateByUser, activation);
    }

    private PopupEffect OnShown(PopupFacts facts, long ticket)
    {
        if (_phase != DismissalPhase.Opening ||
            ticket == 0 ||
            ticket != _openingTicket ||
            facts.IsActive ||
            facts.OwnModal ||
            _activationKind == PopupEffectKind.ActivateInitial)
        {
            return default;
        }

        var activation = StartActivation(PopupEffectKind.ActivateInitial);
        return new PopupEffect(PopupEffectKind.ActivateInitial, activation);
    }

    private PopupEffect OnActivated(PopupFacts facts)
    {
        // A dialog can close before its modal loop starts, and then no ModalLeft follows.
        if (_phase == DismissalPhase.HeldInactiveForRead ||
            (_phase == DismissalPhase.Modal && !facts.OwnModal))
        {
            _phase = DismissalPhase.Normal;
        }

        return default;
    }

    private PopupEffect OnDeactivated(PopupFacts facts)
    {
        if (!IsVisiblePhase)
        {
            return default;
        }

        if (facts.OwnModal)
        {
            EnterModal();
            return default;
        }

        if (facts.PointerDown)
        {
            return Hide();
        }

        if (_phase is DismissalPhase.Modal or DismissalPhase.RestoreQueued)
        {
            return default;
        }

        if (facts.ManualRead)
        {
            HoldForRead();
            return default;
        }

        return _phase == DismissalPhase.Opening ? default : Hide();
    }

    private PopupEffect OnGuardElapsed(PopupFacts facts, long ticket)
    {
        if (_phase != DismissalPhase.Opening || ticket == 0 || ticket != _guardTicket)
        {
            return default;
        }

        _guardTicket = 0;
        _openingTicket = 0;
        if (facts.OwnModal)
        {
            _phase = DismissalPhase.Modal;
            return default;
        }

        if (facts.IsActive)
        {
            _phase = DismissalPhase.Normal;
            return default;
        }

        if (facts.ManualRead)
        {
            _phase = DismissalPhase.HeldInactiveForRead;
            return default;
        }

        var activation = StartActivation(PopupEffectKind.ActivateGuard);
        return new PopupEffect(PopupEffectKind.ActivateGuard, activation);
    }

    private PopupEffect OnModalEntered()
    {
        if (!IsVisiblePhase)
        {
            return default;
        }

        EnterModal();
        return default;
    }

    private PopupEffect OnModalLeft(PopupFacts facts)
    {
        if (_phase != DismissalPhase.Modal || facts.OwnModal)
        {
            return default;
        }

        _phase = DismissalPhase.RestoreQueued;
        _restoreTicket = NextTicket();
        return default;
    }

    private PopupEffect OnRestoreDue(PopupFacts facts, long ticket)
    {
        if (_phase != DismissalPhase.RestoreQueued || ticket == 0 || ticket != _restoreTicket)
        {
            return default;
        }

        _restoreTicket = 0;
        if (facts.OwnModal)
        {
            _phase = DismissalPhase.Modal;
            return default;
        }

        if (facts.IsActive)
        {
            _phase = DismissalPhase.Normal;
            return default;
        }

        var activation = StartActivation(PopupEffectKind.ActivateRestore);
        return new PopupEffect(PopupEffectKind.ActivateRestore, activation);
    }

    private PopupEffect OnActivationFinished(PopupFacts facts, long ticket)
    {
        if (ticket == 0 || ticket != _activationTicket)
        {
            return default;
        }

        var kind = _activationKind;
        _activationTicket = 0;
        _activationKind = PopupEffectKind.None;
        return kind switch
        {
            PopupEffectKind.ActivateInitial => FinishInitialActivation(facts),
            PopupEffectKind.ActivateGuard => FinishGuardActivation(facts),
            PopupEffectKind.ActivateRestore => FinishRestoreActivation(facts),
            PopupEffectKind.ActivateByUser => FinishUserActivation(facts),
            _ => default,
        };
    }

    private PopupEffect FinishInitialActivation(PopupFacts facts)
    {
        if (_phase != DismissalPhase.Opening)
        {
            return default;
        }

        if (facts.OwnModal)
        {
            EnterModal();
        }

        return default;
    }

    private PopupEffect FinishGuardActivation(PopupFacts facts)
    {
        if (_phase != DismissalPhase.Opening)
        {
            return default;
        }

        _openingTicket = 0;
        if (facts.OwnModal)
        {
            _phase = DismissalPhase.Modal;
            return default;
        }

        if (facts.IsActive)
        {
            _phase = DismissalPhase.Normal;
            return default;
        }

        if (facts.ManualRead)
        {
            _phase = DismissalPhase.HeldInactiveForRead;
            return default;
        }

        return Hide();
    }

    private PopupEffect FinishRestoreActivation(PopupFacts facts)
    {
        if (!IsVisiblePhase)
        {
            return default;
        }

        if (facts.OwnModal)
        {
            _phase = DismissalPhase.Modal;
            return default;
        }

        if (facts.IsActive)
        {
            _phase = DismissalPhase.Normal;
            return default;
        }

        return Hide();
    }

    private PopupEffect FinishUserActivation(PopupFacts facts)
    {
        if (!IsVisiblePhase)
        {
            return default;
        }

        if (facts.OwnModal)
        {
            EnterModal();
            return default;
        }

        if (facts.IsActive && _phase == DismissalPhase.HeldInactiveForRead)
        {
            _phase = DismissalPhase.Normal;
        }

        return default;
    }

    private PopupEffect OnReadChanged(PopupFacts facts)
    {
        if (_phase != DismissalPhase.HeldInactiveForRead || facts.ManualRead)
        {
            return default;
        }

        if (facts.OwnModal)
        {
            EnterModal();
            return default;
        }

        if (facts.IsActive)
        {
            _phase = DismissalPhase.Normal;
            return default;
        }

        return Hide();
    }

    private PopupEffect OnDismissRequested() =>
        IsVisiblePhase ? Hide() : default;

    private PopupEffect OnHidden()
    {
        _phase = DismissalPhase.Hidden;
        ClearTransientState();
        return default;
    }

    private PopupEffect OnExitStarted()
    {
        var wasVisible = IsVisiblePhase;
        _phase = DismissalPhase.Exiting;
        ClearTransientState();
        return wasVisible ? new PopupEffect(PopupEffectKind.Hide, 0) : default;
    }

    private PopupEffect OnExitRequested()
    {
        if (_closed || _closeRequested)
        {
            return default;
        }

        _closeRequested = true;
        _phase = DismissalPhase.Exiting;
        ClearTransientState();
        return new PopupEffect(PopupEffectKind.CloseForExit, 0);
    }

    private PopupEffect OnClosed()
    {
        _closed = true;
        _phase = DismissalPhase.Exiting;
        ClearTransientState();
        return default;
    }

    private void EnterModal()
    {
        _phase = DismissalPhase.Modal;
        ClearTransientState();
    }

    private void HoldForRead()
    {
        _phase = DismissalPhase.HeldInactiveForRead;
        ClearTransientState();
    }

    private PopupEffect Hide()
    {
        _phase = DismissalPhase.Hidden;
        ClearTransientState();
        return new PopupEffect(PopupEffectKind.Hide, 0);
    }

    private void ClearTransientState()
    {
        _openingTicket = 0;
        _guardTicket = 0;
        _restoreTicket = 0;
        _activationTicket = 0;
        _activationKind = PopupEffectKind.None;
    }

    private long StartActivation(PopupEffectKind kind)
    {
        _activationTicket = NextTicket();
        _activationKind = kind;
        return _activationTicket;
    }

    private long NextTicket() => ++_nextTicket;
}
