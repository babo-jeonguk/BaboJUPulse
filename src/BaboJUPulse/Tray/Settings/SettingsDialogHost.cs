using System.Windows;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Startup;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

/// <summary>
/// Shows the WPF Settings dialog over the tray popup, together with its discard prompt and
/// the shared startup confirmation.
/// </summary>
internal sealed class SettingsDialogHost : ISettingsWindowHost
{
    private readonly Window _popup;
    private readonly Action<Window> _attachDialogTheme;
    private readonly PulsePromptHost _promptHost;

    internal SettingsDialogHost(
        Window popup,
        Action<Window> attachDialogTheme,
        PulsePromptHost promptHost)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);
        ArgumentNullException.ThrowIfNull(promptHost);

        _popup = popup;
        _attachDialogTheme = attachDialogTheme;
        _promptHost = promptHost;
    }

    public void Show(
        SettingsDraft draft,
        SettingsWindowActions actions,
        Func<ISettingsWindow, bool> mayShow)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(mayShow);

        async void OnApplyRequested(object? sender, EventArgs e) =>
            await actions.ApplyAsync().ConfigureAwait(true);

        var discardPrompt = new SettingsDiscardPromptHost(_attachDialogTheme, actions.IsStopping);
        var dialog = new SettingsDialog(draft, actions.PreviewAccountOrder, discardPrompt)
        {
            Owner = _popup,
        };
        dialog.ApplyRequested += OnApplyRequested;
        try
        {
            _attachDialogTheme(dialog);
            if (mayShow(new OpenWindow(this, dialog, discardPrompt)))
            {
                _ = dialog.ShowDialog();
            }
        }
        finally
        {
            dialog.ApplyRequested -= OnApplyRequested;
        }
    }

    public bool ConfirmStartupChange(StartupConfirmationRequest request) =>
        ConfirmOver(dialog: null, request);

    public void RunOnWindowThread(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var dispatcher = _popup.Dispatcher;
        if (dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            _ = dispatcher.InvokeAsync(action);
        }
    }

    private bool ConfirmOver(SettingsDialog? dialog, StartupConfirmationRequest request) =>
        StartupConfirmationPrompt.Confirm(_promptHost, dialog, _popup, request);

    private sealed class OpenWindow(
        SettingsDialogHost host,
        SettingsDialog dialog,
        SettingsDiscardPromptHost discardPrompt) : ISettingsWindow
    {
        public void Focus()
        {
            if (!discardPrompt.FocusActivePrompt())
            {
                SettingsDialogWindowInput.Focus(dialog);
            }
        }

        public bool TryBeginBusy() => dialog.TryBeginBusy();

        public void EndBusy(string? announcement) => dialog.EndBusy(announcement);

        public bool ConfirmStartupChange(StartupConfirmationRequest request) =>
            host.ConfirmOver(dialog, request);

        public void CloseForShutdown() => dialog.CloseForShutdown();
    }
}
