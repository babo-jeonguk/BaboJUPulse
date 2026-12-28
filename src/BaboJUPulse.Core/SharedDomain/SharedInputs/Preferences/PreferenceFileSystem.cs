using System.Text;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

internal enum PreferenceFileReadStatus
{
    Missing,
    Success,
    TooLarge,
    Failed,
}

internal sealed record PreferenceFileReadResult(
    PreferenceFileReadStatus Status,
    string Text)
{
    internal static PreferenceFileReadResult Missing { get; } = new(
        PreferenceFileReadStatus.Missing,
        string.Empty);

    internal static PreferenceFileReadResult Failed { get; } = new(
        PreferenceFileReadStatus.Failed,
        string.Empty);
}

internal interface IPreferenceFileSystem
{
    Task<PreferenceFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken);

    Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken);

    void MoveReplace(string sourcePath, string destinationPath);

    void Delete(string path);

    void CreateDirectory(string path);
}

/// <summary>
/// The physical same-directory file operations shared by non-secret preference documents.
/// It reads bounded strict UTF-8 text, writes through a temporary file, and treats only a
/// confirmed absent target as a successful delete.
/// </summary>
internal sealed class PhysicalPreferenceFileSystem : IPreferenceFileSystem
{
    private static readonly UTF8Encoding StrictUtf8Instance = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    internal static PhysicalPreferenceFileSystem Instance { get; } = new();

    public async Task<PreferenceFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var buffer = new MemoryStream();
            var chunk = new byte[4096];
            while (true)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                if (buffer.Length + read > maximumBytes)
                {
                    return new PreferenceFileReadResult(
                        PreferenceFileReadStatus.TooLarge,
                        string.Empty);
                }

                await buffer
                    .WriteAsync(chunk.AsMemory(0, read), cancellationToken)
                    .ConfigureAwait(false);
            }

            return new PreferenceFileReadResult(
                PreferenceFileReadStatus.Success,
                StrictUtf8Instance.GetString(buffer.ToArray()));
        }
        catch (FileNotFoundException)
        {
            return PreferenceFileReadResult.Missing;
        }
        catch (DirectoryNotFoundException)
        {
            return PreferenceFileReadResult.Missing;
        }
        catch (IOException)
        {
            return PreferenceFileReadResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return PreferenceFileReadResult.Failed;
        }
        catch (DecoderFallbackException)
        {
            return PreferenceFileReadResult.Failed;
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

    public void MoveReplace(string sourcePath, string destinationPath) =>
        File.Move(sourcePath, destinationPath, overwrite: true);

    public void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);
}
