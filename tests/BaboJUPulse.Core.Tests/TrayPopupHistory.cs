namespace BaboJUPulse.Core.Tests;

/// <summary>One seeded random history of a Tray Popup window and the rules it must keep.</summary>
internal sealed class TrayPopupHistory
{
    private readonly Random _random;
    private readonly FakeTrayPopupWindow _window = new();
    private readonly List<string> _steps = [];
    private readonly (string Name, Action Run)[] _actions;
    private int _dialogs;

    // Startup may take focus once more only until a dialog opens or a read holds the inactive popup.
    private bool _mayRepairFocus;

    internal TrayPopupHistory(int seed)
    {
        _random = new Random(seed);
        _window.ActivationSucceeds = () => Chance(4) != 0;
        _actions =
        [
            ("open", Open),
            ("focus elsewhere", () => LoseFocus(pointerDown: false)),
            ("press outside", () => LoseFocus(pointerDown: true)),
            ("click popup", _window.GainActivation),
            ("open dialog", OpenDialog),
            ("open dialog", OpenDialog),
            ("close dialog", CloseDialog),
            ("dialog closes at once", FlashDialog),
            ("read changes", ChangeRead),
            ("guard ends", EndGuard),
            ("pump", Pump),
            ("pump", Pump),
            ("dismiss", Dismiss),
            ("exit", Exit),
        ];
    }

    public override string ToString() => string.Join(", ", _steps);

    internal void Play()
    {
        Open();
        var count = 1 + Chance(14);
        for (var index = 0; index < count; index++)
        {
            var (name, run) = _actions[Chance(_actions.Length)];
            _steps.Add(name);
            run();
        }

        Drain();
    }

    private void Drain()
    {
        _steps.Add("drain");
        while (_dialogs > 0)
        {
            CloseDialog();
        }

        if (_window.HasManualRead)
        {
            _window.SetManualRead(false);
        }

        EndGuard();
        Pump();
        Assert.False(_window.IsSettlePosted);
        Assert.False(_window.IsGuardRunning);
        Assert.True(!_window.IsVisible || _window.IsActive, "The popup stayed open and inactive.");

        _window.ActivationSucceeds = () => true;
        _window.BeforeVisible = null;
        _window.DuringShow = null;
        _window.Dismissal.Open();
        Assert.Equal(!_window.Dismissal.IsExiting, _window.IsVisible && _window.IsActive);
    }

    private void Open()
    {
        var before = _window.Activations;
        _mayRepairFocus |= !_window.IsVisible;
        _window.BeforeVisible = Chance(40) == 0 ? _window.Dismissal.BeginExit : null;
        _window.DuringShow = Chance(20) switch
        {
            0 => _window.Dismissal.BeginExit,
            1 => _window.Dismissal.Dismiss,
            _ => null,
        };
        _window.Dismissal.Open();
        Assert.InRange(_window.Activations - before, 0, 1);
        Assert.False(_window.Dismissal.IsExiting && (_window.IsVisible || _window.IsGuardRunning));
    }

    private void LoseFocus(bool pointerDown)
    {
        if (_window.HasOwnDialog || !_window.IsActive)
        {
            return;
        }

        _mayRepairFocus &= !_window.HasManualRead;
        _window.LoseActivation(pointerDown);
        Assert.Equal(!pointerDown, _window.IsVisible);
    }

    private void OpenDialog()
    {
        if (_dialogs == 2)
        {
            return;
        }

        var visible = _window.IsVisible;
        _mayRepairFocus = false;
        _dialogs++;
        _window.OpenDialog(pointerDown: Chance(4) == 0);
        Assert.Equal(visible, _window.IsVisible);
    }

    private void CloseDialog()
    {
        if (_dialogs == 0)
        {
            return;
        }

        _dialogs--;
        _window.CloseDialog(ownerReactivated: Chance(2) == 0);
    }

    private void FlashDialog()
    {
        if (_dialogs == 0)
        {
            var visible = _window.IsVisible;
            _mayRepairFocus = false;
            _window.OpenDialogThatClosesAtOnce(ownerReactivated: Chance(2) == 0, pumpsWhileOpen: Chance(2) == 0);
            Assert.Equal(visible, _window.IsVisible);
        }
    }

    private void ChangeRead()
    {
        _window.SetManualRead(!_window.HasManualRead);
        _mayRepairFocus &= _window.IsActive || !_window.HasManualRead;
    }

    private void EndGuard()
    {
        var held = !_mayRepairFocus || _window.HasOwnDialog || _window.HasManualRead || _window.IsActive;
        var before = _window.Activations;
        _window.EndGuard();
        Assert.InRange(_window.Activations - before, 0, held ? 0 : 1);
    }

    private void Pump()
    {
        var visible = _window.IsVisible;
        var kept = _window.IsActive || _window.HasOwnDialog || _window.HasManualRead;
        var before = _window.Activations;
        _window.Pump();
        Assert.Equal(before, _window.Activations);
        Assert.True(!visible || !kept || _window.IsVisible, "A popup in use was closed.");
    }

    private void Dismiss()
    {
        if (!_window.HasOwnDialog)
        {
            _window.Dismissal.Dismiss();
            Assert.False(_window.IsVisible);
        }
    }

    private void Exit()
    {
        if (Chance(3) == 0)
        {
            _window.Dismissal.BeginExit();
            Assert.False(_window.IsVisible);
        }
    }

    private int Chance(int bound) => _random.Next(bound);
}
