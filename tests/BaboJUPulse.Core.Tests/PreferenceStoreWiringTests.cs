using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class PreferenceStoreWiringTests : IDisposable
{
    private readonly string _directory;
    private readonly string _displayPath;
    private readonly string _notificationPath;

    public PreferenceStoreWiringTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulsePreferenceStoreWiringTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _displayPath = Path.Combine(_directory, "display-preferences.json");
        _notificationPath = Path.Combine(_directory, "notification-preferences.json");
    }

    [Fact]
    public void EachStoreNamesItsOwnDocument()
    {
        Assert.Equal("display-preferences.json", Path.GetFileName(DisplayPreferencesStore.DefaultFilePath));
        Assert.Equal("notification-preferences.json", Path.GetFileName(NotificationPreferencesStore.DefaultFilePath));
        Assert.Equal(
            Path.GetDirectoryName(DisplayPreferencesStore.DefaultFilePath),
            Path.GetDirectoryName(NotificationPreferencesStore.DefaultFilePath));
        Assert.Equal(Path.GetFullPath("custom.json"), new DisplayPreferencesStore("custom.json").FilePath);
        Assert.Equal(Path.GetFullPath("custom.json"), new NotificationPreferencesStore("custom.json").FilePath);
        Assert.Equal(64 * 1024, DisplayPreferencesStore.MaximumFileBytes);
        Assert.Equal(64 * 1024, NotificationPreferencesStore.MaximumFileBytes);
    }

    [Fact]
    public async Task SavingToAPathWithoutADirectoryNamesTheDocument()
    {
        var root = Path.GetPathRoot(_directory) ??
            throw new InvalidOperationException("The temporary directory must have a root.");

        var display = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new DisplayPreferencesStore(root).SaveAsync(DisplayPreferences.Default, CancellationToken.None));
        var notification = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new NotificationPreferencesStore(root).SaveAsync(
                NotificationPreferences.Default,
                CancellationToken.None));

        Assert.Equal("The display preference directory is unavailable.", display.Message);
        Assert.Equal("The notification preference directory is unavailable.", notification.Message);
    }

    [Fact]
    public async Task PreferencesTheStoreCouldNotLoadAreNotSaved()
    {
        var accountId = Guid.NewGuid();

        var saved = await new DisplayPreferencesStore(_displayPath).SaveAsync(
            DisplayPreferences.Default with { AccountOrder = [accountId, accountId] },
            CancellationToken.None);

        Assert.Same(DisplayPreferencesStoreResult.StorageFailure, saved);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task ResetReportsItsOutcomeAndThrowsAnEarlierCancellationAtTheCall()
    {
        var denied = new ScriptedPreferenceFileSystem
        {
            BeforeDelete = static () => throw new UnauthorizedAccessException("Injected failure."),
        };
        var display = new DisplayPreferencesStore(_displayPath);
        var notification = new NotificationPreferencesStore(_notificationPath);

        Assert.Same(
            DisplayPreferencesStoreResult.StorageFailure,
            await new DisplayPreferencesStore(_displayPath, denied).ResetAsync(CancellationToken.None));
        Assert.Same(
            NotificationPreferencesStoreResult.StorageFailure,
            await new NotificationPreferencesStore(_notificationPath, denied).ResetAsync(CancellationToken.None));
        Assert.Same(DisplayPreferencesStoreResult.Success, await display.ResetAsync(CancellationToken.None));
        Assert.Same(NotificationPreferencesStoreResult.Success, await notification.ResetAsync(CancellationToken.None));

        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        Assert.ThrowsAny<OperationCanceledException>(void () => _ = display.ResetAsync(canceled.Token));
        Assert.ThrowsAny<OperationCanceledException>(void () => _ = notification.ResetAsync(canceled.Token));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
