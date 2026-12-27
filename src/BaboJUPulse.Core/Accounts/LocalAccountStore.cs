using System.Globalization;
using System.IO;
using System.Text;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

public enum AccountCollectionProblemKind
{
    InvalidRecord,
    DuplicateAccountId,
    DuplicateCaptureGeneration,
    DuplicateProvider,
    AccountLimitExceeded,
}

/// <summary>
/// A non-destructive description of a record-level collection problem. It never carries
/// raw record content, credentials, or capture material.
/// </summary>
public sealed record AccountCollectionProblem(
    AccountCollectionProblemKind Kind,
    Guid? AccountId,
    string Reason);

/// <summary>
/// The typed result of reading the local account configuration. A collection with any
/// problem is read-only recovery: <see cref="Accounts"/> exposes uniquely valid records
/// for display only and never authorizes a read, cleanup, or rewrite.
/// </summary>
public sealed record LocalAccountLoadResult
{
    public LocalAccountLoadResult(
        IReadOnlyList<AccountConfiguration> accounts,
        IReadOnlyList<AccountCollectionProblem> problems,
        bool envelopeUnreadable,
        bool isLegacyVersion2)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(problems);

        Accounts = accounts;
        Problems = problems;
        EnvelopeUnreadable = envelopeUnreadable;
        IsLegacyVersion2 = isLegacyVersion2;
    }

    public IReadOnlyList<AccountConfiguration> Accounts { get; }

    public IReadOnlyList<AccountCollectionProblem> Problems { get; }

    public bool EnvelopeUnreadable { get; }

    public bool IsLegacyVersion2 { get; }

    public bool IsReadOnly => EnvelopeUnreadable || Problems.Count > 0;

    public bool RequiresReconfirmation => IsReadOnly;

    public AccountConfiguration? Configuration =>
        !IsReadOnly && Accounts.Count == 1 ? Accounts[0] : null;

    public static LocalAccountLoadResult Missing { get; } = new([], [], false, false);
}

public enum AccountStoreOutcome
{
    Success,
    ReadOnly,
    LimitReached,
    DuplicateProvider,
    DuplicateAccountId,
    AccountNotFound,
    Conflict,
    ContextConflict,
    ContextRequired,
    ContextUnavailable,
    StorageFailure,
}

public sealed record AccountStoreResult(AccountStoreOutcome Outcome)
{
    public bool IsSuccess => Outcome == AccountStoreOutcome.Success;

    internal AccountOperationResult ToAccountOperationResult() => Outcome switch
    {
        AccountStoreOutcome.DuplicateProvider or AccountStoreOutcome.LimitReached =>
            AccountOperationResult.ProviderFailure(
                new QuotaReadFailure(QuotaFailureKind.EnrollmentLimitReached)),
        AccountStoreOutcome.ContextConflict =>
            AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.DuplicateContext)),
        AccountStoreOutcome.ContextRequired =>
            AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.ContextRequired)),
        AccountStoreOutcome.ContextUnavailable =>
            AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.ContextUnavailable)),
        _ => AccountOperationResult.StorageFailure,
    };

    public static AccountStoreResult Success { get; } = new(AccountStoreOutcome.Success);

    public static AccountStoreResult StorageFailure { get; } = new(AccountStoreOutcome.StorageFailure);

    public static AccountStoreResult ReadOnly { get; } = new(AccountStoreOutcome.ReadOnly);
}

/// <summary>
/// Stores the local non-secret **Account Collection**. Version-2 reads are migrated
/// lazily on the first successful mutation. Every mutation is account-scoped, serialized
/// in-process and across processes through a same-directory lease, and written through a
/// same-directory temporary file. Invalid or ambiguously owned records make the whole
/// collection read-only rather than silently rewriting or dropping them.
/// </summary>
public sealed class LocalAccountStore : IDisposable
{
    /// <summary>
    /// This release permits up to 32 configured or recoverable Accounts in total,
    /// including disabled and cleanup-incomplete records. The schema does not encode
    /// this implementation guard, and it is not a provider entitlement.
    /// </summary>
    public const int MaximumEnrollmentSlots = 32;

    /// <summary>
    /// A larger parse bound lets the reader report an over-capacity collection as a
    /// read-only record problem instead of treating every oversized file as an
    /// unreadable envelope. It is not a product promise and never enables a write.
    /// </summary>
    public const int MaximumParsedRecords = MaximumEnrollmentSlots * 2;

    public const int MaximumFileBytes = 256 * 1024;

    private static readonly TimeSpan CrossProcessLeaseTimeout = TimeSpan.FromSeconds(5);

    private readonly string _filePath;
    private readonly ProviderCatalog _providers;
    private readonly IAccountStoreFileSystem _fileSystem;
    private readonly SemaphoreSlim _mutationGate = new(1, 1);
    private bool _disposed;

    public LocalAccountStore(string filePath, ProviderCatalog providers)
        : this(filePath, providers, PhysicalAccountStoreFileSystem.Instance)
    {
    }

    internal LocalAccountStore(
        string filePath,
        ProviderCatalog providers,
        IAccountStoreFileSystem fileSystem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(fileSystem);
        _filePath = Path.GetFullPath(filePath);
        _providers = providers;
        _fileSystem = fileSystem;
    }

    public string FilePath => _filePath;

    /// <summary>
    /// The current user's local **Account Collection** path. The application-lifetime
    /// owner and the store must use this same path.
    /// </summary>
    public static string DefaultFilePath => CreateDefaultPath();

    public async Task<LocalAccountLoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        var read = await _fileSystem
            .ReadAllTextAsync(_filePath, MaximumFileBytes, cancellationToken)
            .ConfigureAwait(false);
        return AccountCollectionReader.Read(read, _providers);
    }

    /// <summary>
    /// Adds one new Account only when the collection is healthy, the provider-local
    /// policy permits another record, and the account identity is unique.
    /// </summary>
    public Task<AccountStoreResult> AddAsync(
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return AddCoreAsync(configuration, durableValidator: null, cancellationToken);
    }

    internal Task<AccountStoreResult> AddAsync(
        AccountConfiguration configuration,
        AccountStoreDurableValidator durableValidator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(durableValidator);
        return AddCoreAsync(configuration, durableValidator, cancellationToken);
    }

    private Task<AccountStoreResult> AddCoreAsync(
        AccountConfiguration configuration,
        AccountStoreDurableValidator? durableValidator,
        CancellationToken cancellationToken) =>
        MutateAsync(
            records =>
            {
                if (!configuration.IsUsable(out _))
                {
                    return MutationResult.Rejected(AccountStoreOutcome.StorageFailure);
                }

                if (records.Count >= MaximumEnrollmentSlots)
                {
                    return MutationResult.Rejected(AccountStoreOutcome.LimitReached);
                }

                if (records.Any(record => record.AccountId == configuration.AccountId))
                {
                    return MutationResult.Rejected(AccountStoreOutcome.DuplicateAccountId);
                }

                if (!_providers.AllowsMultipleAccounts(configuration.ProviderId) &&
                    records.Any(record => string.Equals(
                        record.ProviderId,
                        configuration.ProviderId,
                        StringComparison.Ordinal)))
                {
                    return MutationResult.Rejected(AccountStoreOutcome.DuplicateProvider);
                }

                if (durableValidator?.Invoke(records) is { } validationOutcome)
                {
                    return MutationResult.Rejected(validationOutcome);
                }

                return MutationResult.Accepted([.. records, configuration]);
            },
            cancellationToken);

    /// <summary>
    /// Replaces exactly one existing record by its local account identity only when the
    /// protected ownership still matches the record the caller inspected. It never
    /// creates a missing record, changes an unrelated record, or overwrites a newer
    /// binding with stale references.
    /// </summary>
    public Task<AccountStoreResult> UpdateAsync(
        AccountConfiguration configuration,
        CancellationToken cancellationToken) =>
        UpdateCoreAsync(configuration, configuration, durableValidator: null, cancellationToken);

    /// <summary>
    /// Replaces one record only when the current record still matches the expected
    /// protected ownership. Rebinds and rollbacks pass the exact record version they
    /// wrote so a stale transaction cannot overwrite a newer binding.
    /// </summary>
    internal Task<AccountStoreResult> UpdateAsync(
        AccountConfiguration expected,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return UpdateCoreAsync(expected, configuration, durableValidator: null, cancellationToken);
    }

    internal Task<AccountStoreResult> UpdateAsync(
        AccountConfiguration expected,
        AccountConfiguration configuration,
        AccountStoreDurableValidator durableValidator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(durableValidator);
        return UpdateCoreAsync(expected, configuration, durableValidator, cancellationToken);
    }

    private Task<AccountStoreResult> UpdateCoreAsync(
        AccountConfiguration expected,
        AccountConfiguration configuration,
        AccountStoreDurableValidator? durableValidator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return MutateAsync(
            records =>
            {
                if (!configuration.IsUsable(out _))
                {
                    return MutationResult.Rejected(AccountStoreOutcome.StorageFailure);
                }

                if (expected.AccountId != configuration.AccountId)
                {
                    return MutationResult.Rejected(AccountStoreOutcome.Conflict);
                }

                var index = IndexOf(records, configuration.AccountId);
                if (index < 0)
                {
                    return MutationResult.Rejected(AccountStoreOutcome.AccountNotFound);
                }

                if (!HasSameProtectedOwnership(records[index], expected))
                {
                    return MutationResult.Rejected(AccountStoreOutcome.Conflict);
                }

                if (!_providers.AllowsMultipleAccounts(configuration.ProviderId) &&
                    records.Where((_, candidate) => candidate != index).Any(record =>
                        string.Equals(record.ProviderId, configuration.ProviderId, StringComparison.Ordinal)))
                {
                    return MutationResult.Rejected(AccountStoreOutcome.DuplicateProvider);
                }

                if (durableValidator?.Invoke(records) is { } validationOutcome)
                {
                    return MutationResult.Rejected(validationOutcome);
                }

                var updated = records.ToArray();
                updated[index] = configuration;
                return MutationResult.Accepted(updated);
            },
            cancellationToken);
    }

    /// <summary>
    /// Removes exactly one record by its local account identity. An already-absent record
    /// is a successful idempotent retry.
    /// </summary>
    public Task<AccountStoreResult> RemoveAsync(
        Guid accountId,
        CancellationToken cancellationToken) =>
        RemoveCoreAsync(accountId, expected: null, cancellationToken);

    /// <summary>
    /// Removes one account only if its protected ownership still matches the record the
    /// caller inspected. A concurrent rebind or replacement produces an explicit conflict
    /// instead of deleting the newer record with stale references.
    /// </summary>
    internal Task<AccountStoreResult> RemoveAsync(
        AccountConfiguration expected,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return RemoveCoreAsync(expected.AccountId, expected, cancellationToken);
    }

    private Task<AccountStoreResult> RemoveCoreAsync(
        Guid accountId,
        AccountConfiguration? expected,
        CancellationToken cancellationToken) =>
        MutateAsync(
            records =>
            {
                var index = IndexOf(records, accountId);
                if (index < 0)
                {
                    return MutationResult.Accepted(records);
                }

                if (expected is not null && !HasSameProtectedOwnership(records[index], expected))
                {
                    return MutationResult.Rejected(AccountStoreOutcome.Conflict);
                }

                var remaining = records.ToList();
                remaining.RemoveAt(index);
                return MutationResult.Accepted(remaining);
            },
            cancellationToken);

    private static bool HasSameProtectedOwnership(
        AccountConfiguration current,
        AccountConfiguration expected) =>
        current.AccountId == expected.AccountId &&
        string.Equals(current.ProviderId, expected.ProviderId, StringComparison.Ordinal) &&
        current.BindingKeyId == expected.BindingKeyId &&
        string.Equals(current.BindingFingerprint, expected.BindingFingerprint, StringComparison.Ordinal) &&
        current.ProviderSecretKeyId == expected.ProviderSecretKeyId &&
        current.AuthorizationKind == expected.AuthorizationKind;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _mutationGate.Dispose();
    }

    private async Task<AccountStoreResult> MutateAsync(
        Func<IReadOnlyList<AccountConfiguration>, MutationResult> mutation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mutation);
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var lease = await _fileSystem
                .AcquireExclusiveLeaseAsync(_filePath, CrossProcessLeaseTimeout, cancellationToken)
                .ConfigureAwait(false);
            return await MutateUnderLeaseAsync(mutation, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception) ||
            exception is TimeoutException)
        {
            return AccountStoreResult.StorageFailure;
        }
        finally
        {
            _mutationGate.Release();
        }
    }

    private async Task<AccountStoreResult> MutateUnderLeaseAsync(
        Func<IReadOnlyList<AccountConfiguration>, MutationResult> mutation,
        CancellationToken cancellationToken)
    {
        CleanupOwnedTemporaryFiles();
        var load = await ReadCurrentAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return AccountStoreResult.ReadOnly;
        }

        return await ApplyAsync(mutation, load.Accounts, cancellationToken).ConfigureAwait(false);
    }

    private async Task<LocalAccountLoadResult> ReadCurrentAsync(CancellationToken cancellationToken)
    {
        var read = await _fileSystem
            .ReadAllTextAsync(_filePath, MaximumFileBytes, cancellationToken)
            .ConfigureAwait(false);
        return AccountCollectionReader.Read(read, _providers);
    }

    private async Task<AccountStoreResult> ApplyAsync(
        Func<IReadOnlyList<AccountConfiguration>, MutationResult> mutation,
        IReadOnlyList<AccountConfiguration> records,
        CancellationToken cancellationToken)
    {
        var result = mutation(records);
        if (result.Records is null)
        {
            return new AccountStoreResult(result.Outcome);
        }

        if (result.Records.Count == 0)
        {
            _fileSystem.Delete(_filePath);
            return AccountStoreResult.Success;
        }

        return await AccountCollectionWriter
            .CommitAsync(_fileSystem, _filePath, _providers, result.Records, cancellationToken)
            .ConfigureAwait(false);
    }

    private void CleanupOwnedTemporaryFiles()
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            return;
        }

        foreach (var candidate in _fileSystem.EnumerateOwnedTemporaryFiles(directory, Path.GetFileName(_filePath)))
        {
            TryDelete(candidate);
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            _fileSystem.Delete(path);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
        }
    }

    private static int IndexOf(IReadOnlyList<AccountConfiguration> records, Guid accountId)
    {
        for (var index = 0; index < records.Count; index++)
        {
            if (records[index].AccountId == accountId)
            {
                return index;
            }
        }

        return -1;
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

    private readonly record struct MutationResult(
        AccountStoreOutcome Outcome,
        IReadOnlyList<AccountConfiguration>? Records)
    {
        internal static MutationResult Accepted(IReadOnlyList<AccountConfiguration> records) =>
            new(AccountStoreOutcome.Success, records);

        internal static MutationResult Rejected(AccountStoreOutcome outcome) => new(outcome, null);
    }
}

internal enum AccountFileReadStatus
{
    Missing,
    Success,
    TooLarge,
    Failed,
}

internal sealed record AccountFileReadResult(AccountFileReadStatus Status, string Text)
{
    internal static AccountFileReadResult Missing { get; } = new(AccountFileReadStatus.Missing, string.Empty);

    internal static AccountFileReadResult Failed { get; } = new(AccountFileReadStatus.Failed, string.Empty);
}

internal interface IAccountStoreFileSystem
{
    Task<AccountFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken);

    Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken);

    void MoveReplace(string sourcePath, string destinationPath);

    void Delete(string path);

    void CreateDirectory(string path);

    IEnumerable<string> EnumerateOwnedTemporaryFiles(string directory, string fileNamePrefix);

    Task<IDisposable> AcquireExclusiveLeaseAsync(
        string path,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}

internal sealed class PhysicalAccountStoreFileSystem : IAccountStoreFileSystem
{
    private static readonly UTF8Encoding StrictUtf8Instance = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    internal static PhysicalAccountStoreFileSystem Instance { get; } = new();

    public async Task<AccountFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            // Allow an atomic replacement while this read is in progress. Without
            // FileShare.Delete a Windows reader would make File.Move fail with a
            // sharing violation after the writer has already produced valid bytes.
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            while (true)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                if (buffer.Length + read > maximumBytes)
                {
                    return new AccountFileReadResult(AccountFileReadStatus.TooLarge, string.Empty);
                }

                await buffer
                    .WriteAsync(chunk.AsMemory(0, read), cancellationToken)
                    .ConfigureAwait(false);
            }

            return new AccountFileReadResult(
                AccountFileReadStatus.Success,
                StrictUtf8Instance.GetString(buffer.ToArray()));
        }
        catch (FileNotFoundException)
        {
            return AccountFileReadResult.Missing;
        }
        catch (DirectoryNotFoundException)
        {
            return AccountFileReadResult.Missing;
        }
        catch (IOException)
        {
            return AccountFileReadResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return AccountFileReadResult.Failed;
        }
        catch (DecoderFallbackException)
        {
            return AccountFileReadResult.Failed;
        }
    }

    public async Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public void MoveReplace(string sourcePath, string destinationPath)
    {
        File.Move(sourcePath, destinationPath, overwrite: true);
        if (OperatingSystem.IsWindows())
        {
            try
            {
                File.SetAttributes(
                    destinationPath,
                    File.GetAttributes(destinationPath) | FileAttributes.NotContentIndexed);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public void Delete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public IEnumerable<string> EnumerateOwnedTemporaryFiles(string directory, string fileNamePrefix) =>
        Directory.EnumerateFiles(
            directory,
            string.Create(CultureInfo.InvariantCulture, $"{fileNamePrefix}.*.tmp"));

    public async Task<IDisposable> AcquireExclusiveLeaseAsync(
        string path,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var leasePath = path + ".lock";
        var directory = Path.GetDirectoryName(leasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var deadline = DateTimeOffset.UtcNow + timeout;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(
                    leasePath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.None);
            }
            catch (IOException) when (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(false);
            }
            catch (IOException exception)
            {
                throw new TimeoutException("The account collection lease could not be acquired.", exception);
            }
        }
    }
}
