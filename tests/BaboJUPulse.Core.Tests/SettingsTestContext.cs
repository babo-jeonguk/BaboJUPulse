using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// The real settings modules over fake files, a fake startup store, and fake windows. Two
/// accounts exist, and the saved order is second, first unless a test says otherwise.
/// </summary>
internal sealed class SettingsTestContext : IDisposable
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    internal static readonly Guid First = CoordinatorEnvironment.First;
    internal static readonly Guid Second = CoordinatorEnvironment.Second;

    private readonly SettingsTestStorage _storage;

    private SettingsTestContext(SettingsTestStorage storage)
    {
        _storage = storage;
        Coordinator = new SettingsCoordinator(new SettingsCoordinatorContext(
            ViewModel,
            storage.Owner.Sessions,
            Accounts.LoadAsync,
            storage.Owner.CurrentExecutableFailureMessage,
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

    internal static async Task<SettingsTestContext> CreateAsync(SettingsTestOptions? options = null) =>
        new(await SettingsTestStorage.CreateAsync(options ?? new SettingsTestOptions()));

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

    public void Dispose()
    {
        Coordinator.Dispose();
        _storage.Dispose();
    }

    private void PublishNotifications(NotificationPreferences preferences)
    {
        PublishedNotifications.Add(preferences);
        OnNotificationsPublished?.Invoke();
    }
}
