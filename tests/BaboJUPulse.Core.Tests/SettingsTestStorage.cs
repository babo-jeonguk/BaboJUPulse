using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

internal sealed record SettingsTestOptions
{
    /// <summary>The content of both preference files, or null for a saved account order.</summary>
    internal string? RawPreferences { get; init; }

    internal string Executable { get; init; } = CoordinatorEnvironment.CurrentExecutable;

    internal FakeStartupRegistrationStore? Startup { get; init; }

    /// <summary>Whether reading the display file waits for its release.</summary>
    internal bool HoldDisplayRead { get; init; }

    /// <summary>Whether reading the notification file waits for its release.</summary>
    internal bool HoldNotificationRead { get; init; }

    /// <summary>Whether a waiting read of the display file ends when it is canceled.</summary>
    internal bool DisplayReadObservesCancellation { get; init; }
}

/// <summary>Fake files and a fake startup store behind the real sessions.</summary>
internal sealed class SettingsTestStorage : IAsyncDisposable
{
    internal const string DisplayPath = "display-preferences.json";
    internal const string NotificationPath = "notification-preferences.json";

    internal SettingsTestStorage(SettingsTestOptions options, TestPreferenceFileSystem files)
    {
        Files = files;
        DisplayFile = new DisplayPreferencesGatedFileSystem(files)
        {
            BlockReads = options.HoldDisplayRead,
            ObserveCancellation = options.DisplayReadObservesCancellation,
        };
        NotificationFile = new DisplayPreferencesGatedFileSystem(files)
        {
            BlockReads = options.HoldNotificationRead,
        };
        Startup = options.Startup ?? new FakeStartupRegistrationStore();
        Owner = new SettingsSessionOwnership(
            Startup,
            StartupRegistrationCommand.Create(options.Executable),
            new DisplayPreferencesStore(DisplayPath, DisplayFile),
            new NotificationPreferencesStore(NotificationPath, NotificationFile));
    }

    internal SettingsSessionOwnership Owner { get; }

    internal TestPreferenceFileSystem Files { get; }

    internal DisplayPreferencesGatedFileSystem DisplayFile { get; }

    internal DisplayPreferencesGatedFileSystem NotificationFile { get; }

    internal FakeStartupRegistrationStore Startup { get; }

    internal static async Task<TestPreferenceFileSystem> CreateFilesAsync(SettingsTestOptions options)
    {
        var files = new TestPreferenceFileSystem();
        if (options.RawPreferences is { } raw)
        {
            files.Files[new DisplayPreferencesStore(DisplayPath, files).FilePath] = raw;
            files.Files[new NotificationPreferencesStore(NotificationPath, files).FilePath] = raw;
        }
        else
        {
            var saved = await new DisplayPreferencesStore(DisplayPath, files).SaveAsync(
                DisplayPreferences.Default with
                {
                    AccountOrder = [SettingsTestContext.Second, SettingsTestContext.First],
                },
                CancellationToken.None);
            Assert.True(saved.IsSuccess);
        }

        return files;
    }

    internal void Release()
    {
        DisplayFile.ReleaseRead();
        NotificationFile.ReleaseRead();
    }

    public async ValueTask DisposeAsync()
    {
        Release();
        Owner.Dispose();
        await Owner.Completion.WaitAsync(SettingsTestContext.Timeout)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        NotificationFile.Dispose();
        DisplayFile.Dispose();
    }
}
