using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Notifications;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// The real settings modules over fake files, a fake startup store, and fake windows. Two
/// accounts exist, and the saved order is second, first unless a test says otherwise.
/// </summary>
internal sealed class SettingsTestContext : IAsyncDisposable
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    internal static readonly Guid First = CoordinatorEnvironment.First;
    internal static readonly Guid Second = CoordinatorEnvironment.Second;

    private readonly SettingsTestStorage _storage;

    private SettingsTestContext(SettingsTestOptions options, TestPreferenceFileSystem files)
    {
        _storage = new SettingsTestStorage(options, files);
        Coordinator = new SettingsCoordinator(new SettingsCoordinatorContext(
            ViewModel.AccountList,
            ViewModel.ShowPreferencesNotice,
            ViewModel.ShowQuotaNotice,
            _storage.Owner.Sessions,
            Accounts.LoadAsync,
            _storage.Owner.CurrentExecutableFailureMessage,
            PublishNotifications,
            Messages.Add,
            Windows));
    }

    internal SettingsCoordinator Coordinator { get; }

    internal FakeSettingsWindowHost Windows { get; } = new();

    internal FakeStartupRegistrationStore Startup => _storage.Startup;

    internal TestPreferenceFileSystem Files => _storage.Files;

    /// <summary>The display file, which waits if the options say so.</summary>
    internal DisplayPreferencesGatedFileSystem DisplayFile => _storage.DisplayFile;

    /// <summary>The notification file, which waits if the options say so.</summary>
    internal DisplayPreferencesGatedFileSystem NotificationFile => _storage.NotificationFile;

    internal TrayPopupViewModel ViewModel { get; } =
        AccountListPreviewSupport.CreatePopup(First, Second);

    internal List<NotificationPreferences> PublishedNotifications { get; } = [];

    internal List<string> Messages { get; } = [];

    internal Action? OnNotificationsPublished { get; set; }

    internal FakeAccountOrderSource Accounts { get; } = new();

    internal IReadOnlyList<Guid> PopupOrder =>
        [.. ViewModel.AccountList.Items.Select(item => item.AccountId.Value)];

    internal static async Task<SettingsTestContext> CreateAsync(SettingsTestOptions? options = null)
    {
        options ??= new SettingsTestOptions();
        return new SettingsTestContext(options, await SettingsTestStorage.CreateFilesAsync(options));
    }

    internal Task LoadAsync(CancellationToken cancellationToken = default) =>
        Coordinator.LoadAsync(cancellationToken).WaitAsync(Timeout, CancellationToken.None);

    /// <summary>
    /// Requests a window and returns once that request waits, with the task that ends when
    /// the window has closed.
    /// </summary>
    internal async Task<Task> RequestWindowAsync()
    {
        var requests = await Task.Run(
            () => new[] { Coordinator.OpenSettingsAsync(CancellationToken.None) });
        return requests[0].WaitAsync(Timeout);
    }

    /// <summary>Opens a window on its own thread, because a modal window blocks its opener.</summary>
    internal Task OpenAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => Coordinator.OpenSettingsAsync(cancellationToken), CancellationToken.None)
            .WaitAsync(Timeout, CancellationToken.None);

    internal async Task<(FakeSettingsWindow Window, Task Turn)> OpenWindowAsync()
    {
        var turn = OpenAsync();
        return (await Windows.NextShownAsync(), turn);
    }

    internal void StopSessions() => _storage.Owner.Sessions.StopAdmission();

    /// <summary>
    /// Releases everything that a test still holds and waits for the work to end. It does
    /// not throw if the work does not end, so that the failure of the test stays visible.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        Windows.BeforeWindowThread = null;
        Accounts.Release();
        _storage.Release();
        Coordinator.Dispose();
        await Coordinator.Completion.WaitAsync(Timeout)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await _storage.DisposeAsync();
    }

    private void PublishNotifications(NotificationPreferences preferences)
    {
        PublishedNotifications.Add(preferences);
        OnNotificationsPublished?.Invoke();
    }
}
