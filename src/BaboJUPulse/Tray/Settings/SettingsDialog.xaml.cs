using System.Windows;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

public partial class SettingsDialog : Window
{
    private readonly SettingsDialogView _view;

    internal SettingsDialog(
        SettingsDraft draft,
        Action<IReadOnlyList<Guid>> previewAccountOrder,
        SettingsDiscardPromptHost promptHost)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(previewAccountOrder);
        ArgumentNullException.ThrowIfNull(promptHost);

        InitializeComponent();
        DialogFocusCues.Attach(this);
        DataContext = draft;
        DialogWorkArea.Attach(this);
        _view = new SettingsDialogView(
            this,
            draft,
            previewAccountOrder,
            promptHost);
    }

    internal event EventHandler? ApplyRequested;

    internal bool TryBeginBusy() => _view.TryBeginBusy();

    internal void EndBusy(string? announcement) => _view.EndBusy(announcement);

    internal void CloseForShutdown() => _view.CloseForShutdown();

    internal void RequestExplicitCancel() => _view.RequestExplicitCancel();

    internal void Announce(string? message) => _view.Announce(message);

    internal void RaiseApplyRequested() =>
        ApplyRequested?.Invoke(this, EventArgs.Empty);
}
