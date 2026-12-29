using System.Globalization;
using System.IO;
using System.Text;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
