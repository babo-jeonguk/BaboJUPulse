using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Writes one version-3 collection through a same-directory temporary file, validates
/// the exact bytes by reading them back, and only then replaces the committed file. A
/// failed precommit step leaves the previous file intact.
/// </summary>
internal static class AccountCollectionWriter
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    internal static async Task<AccountStoreResult> CommitAsync(
        IAccountStoreFileSystem fileSystem,
        string filePath,
        ProviderCatalog providers,
        IReadOnlyList<AccountConfiguration> records,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(records);

        var temporaryPath = CreateTemporaryPath(fileSystem, filePath);
        try
        {
            return await WriteValidateAndReplaceAsync(
                fileSystem,
                temporaryPath,
                filePath,
                providers,
                records,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            TryDelete(fileSystem, temporaryPath);
        }
    }

    private static string CreateTemporaryPath(IAccountStoreFileSystem fileSystem, string filePath)
    {
        var directory = Path.GetDirectoryName(filePath) ??
            throw new InvalidOperationException("The account configuration directory is unavailable.");
        fileSystem.CreateDirectory(directory);
        return Path.Combine(
            directory,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{Path.GetFileName(filePath)}.{Guid.NewGuid():N}.tmp"));
    }

    private static async Task<AccountStoreResult> WriteValidateAndReplaceAsync(
        IAccountStoreFileSystem fileSystem,
        string temporaryPath,
        string filePath,
        ProviderCatalog providers,
        IReadOnlyList<AccountConfiguration> records,
        CancellationToken cancellationToken)
    {
        try
        {
            var json = JsonSerializer.Serialize(
                new AccountCollectionFile
                {
                    Version = AccountCollectionFile.CurrentVersion,
                    Accounts = records,
                },
                SerializerOptions);
            await fileSystem
                .WriteAllTextAsync(temporaryPath, json, cancellationToken)
                .ConfigureAwait(false);

            if (!await IsValidWrittenAsync(fileSystem, temporaryPath, providers, records, cancellationToken)
                .ConfigureAwait(false))
            {
                return AccountStoreResult.StorageFailure;
            }

            fileSystem.MoveReplace(temporaryPath, filePath);
            return AccountStoreResult.Success;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return AccountStoreResult.StorageFailure;
        }
    }

    private static async Task<bool> IsValidWrittenAsync(
        IAccountStoreFileSystem fileSystem,
        string temporaryPath,
        ProviderCatalog providers,
        IReadOnlyList<AccountConfiguration> records,
        CancellationToken cancellationToken)
    {
        var readBack = await fileSystem
            .ReadAllTextAsync(temporaryPath, LocalAccountStore.MaximumFileBytes, cancellationToken)
            .ConfigureAwait(false);
        return AccountCollectionReader.Read(readBack, providers) is
        { IsReadOnly: false, IsLegacyVersion2: false } validated &&
            validated.Accounts.Count == records.Count;
    }

    private static void TryDelete(IAccountStoreFileSystem fileSystem, string path)
    {
        try
        {
            fileSystem.Delete(path);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
        }
    }
}
