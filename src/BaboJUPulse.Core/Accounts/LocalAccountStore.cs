using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BaboJUPulse.Core.Accounts;

public sealed record LocalAccountLoadResult(
    AccountConfiguration? Configuration,
    bool RequiresReconfirmation);

/// <summary>
/// Stores the minimal non-secret account configuration beside the current user's
/// local application data. Writes use a temporary file in the same directory and an
/// atomic replace. The file is not roaming and is marked not content-indexed.
/// </summary>
public sealed class LocalAccountStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _filePath;

    public LocalAccountStore()
        : this(CreateDefaultPath())
    {
    }

    public LocalAccountStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
    }

    public string FilePath => _filePath;

    public async Task<LocalAccountLoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new LocalAccountLoadResult(null, RequiresReconfirmation: false);
        }

        string json;
        try
        {
            json = await File.ReadAllTextAsync(_filePath, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            return new LocalAccountLoadResult(null, RequiresReconfirmation: true);
        }
        catch (UnauthorizedAccessException)
        {
            return new LocalAccountLoadResult(null, RequiresReconfirmation: true);
        }

        try
        {
            var file = JsonSerializer.Deserialize<AccountConfigurationFile>(json, SerializerOptions);
            if (file is null ||
                file.Version != AccountConfiguration.CurrentVersion ||
                file.Account is null ||
                !file.Account.IsUsable(out _))
            {
                return new LocalAccountLoadResult(null, RequiresReconfirmation: true);
            }

            return new LocalAccountLoadResult(file.Account, RequiresReconfirmation: false);
        }
        catch (JsonException)
        {
            return new LocalAccountLoadResult(null, RequiresReconfirmation: true);
        }
    }

    public async Task SaveAsync(AccountConfiguration? configuration, CancellationToken cancellationToken)
    {
        if (configuration is null)
        {
            await DeleteAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!configuration.IsUsable(out var reason))
        {
            throw new ArgumentException(reason, nameof(configuration));
        }

        var directory = Path.GetDirectoryName(_filePath) ??
            throw new InvalidOperationException("The account configuration directory is unavailable.");
        Directory.CreateDirectory(directory);

        var temporaryPath = Path.Combine(
            directory,
            $"{Path.GetFileName(_filePath)}.{Guid.NewGuid():N}.tmp");
        var file = new AccountConfigurationFile
        {
            Version = AccountConfiguration.CurrentVersion,
            Account = configuration,
        };

        try
        {
            await WriteFileAsync(temporaryPath, file, cancellationToken).ConfigureAwait(false);
            ReplaceFile(temporaryPath, _filePath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public Task DeleteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (File.Exists(_filePath))
        {
            File.Delete(_filePath);
        }

        return Task.CompletedTask;
    }

    private static async Task WriteFileAsync(
        string temporaryPath,
        AccountConfigurationFile file,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            temporaryPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await JsonSerializer.SerializeAsync(stream, file, SerializerOptions, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void ReplaceFile(string temporaryPath, string destinationPath)
    {
        File.Move(temporaryPath, destinationPath, overwrite: true);
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(destinationPath, File.GetAttributes(destinationPath) | FileAttributes.NotContentIndexed);
        }
    }

    private static string CreateDefaultPath()
    {
        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApplicationData))
        {
            throw new InvalidOperationException("The local application data directory is unavailable.");
        }

        return Path.Combine(localApplicationData, "BaboJUPulse", "accounts.json");
    }
}
