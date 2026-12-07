using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the secondary settings surfaces that are independent of Account detail: **Display
/// Preferences** and **Startup**. It keeps both under the same application-lifetime owner
/// and exposes one completion so the owner is retained until either surface's admitted
/// work actually ends.
/// </summary>
internal sealed class TraySecondarySettingsHost : IDisposable
{
    private readonly TrayDisplayPreferencesHost _displayPreferences;
    private readonly TrayStartupRegistrationHost _startup;

    internal TraySecondarySettingsHost(
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        AccountManager accountManager,
        Action<string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(showMessage);

        _displayPreferences = new TrayDisplayPreferencesHost(
            popup,
            viewModel,
            accountManager,
            showMessage);
        try
        {
            _startup = new TrayStartupRegistrationHost(popup);
        }
        catch
        {
            _displayPreferences.Dispose();
            throw;
        }
    }

    internal Task LoadAsync(CancellationToken cancellationToken) =>
        _displayPreferences.LoadAsync(cancellationToken);

    internal async Task<bool> StopAsync()
    {
        var startup = _startup.StopAsync();
        var displayPreferences = _displayPreferences.StopAsync();
        var startupTimedOut = await startup.ConfigureAwait(false);
        var displayPreferencesTimedOut = await displayPreferences.ConfigureAwait(false);
        return startupTimedOut || displayPreferencesTimedOut;
    }

    internal Task Completion => Task.WhenAll(_startup.Completion, _displayPreferences.Completion);

    public void Dispose()
    {
        _startup.Dispose();
        _displayPreferences.Dispose();
    }
}
