using System.IO;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

internal enum ClaudeCodeFileReadStatus
{
    Missing,
    Success,
    TooLarge,
    Failed,
}

internal sealed record ClaudeCodeFileReadResult(ClaudeCodeFileReadStatus Status, byte[] Content);

/// <summary>
/// Bounded, atomic file primitives for the fixed capture directory. A temporary file is
/// created in the same directory, flushed, and moved over the destination so a reader
/// sees a complete old or new file, never a partial write.
/// </summary>
internal static class ClaudeCodeFileOperations
{
    internal static ClaudeCodeFileReadResult ReadBounded(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new ClaudeCodeFileReadResult(ClaudeCodeFileReadStatus.Missing, []);
            }

            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                FileOptions.SequentialScan);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            while (true)
            {
                var read = stream.Read(chunk);
                if (read == 0)
                {
                    break;
                }

                if (buffer.Length + read > ClaudeCodeCapturePaths.MaximumFileBytes)
                {
                    return new ClaudeCodeFileReadResult(ClaudeCodeFileReadStatus.TooLarge, []);
                }

                buffer.Write(chunk, 0, read);
            }

            return new ClaudeCodeFileReadResult(ClaudeCodeFileReadStatus.Success, buffer.ToArray());
        }
        catch (IOException)
        {
            return new ClaudeCodeFileReadResult(ClaudeCodeFileReadStatus.Failed, []);
        }
        catch (UnauthorizedAccessException)
        {
            return new ClaudeCodeFileReadResult(ClaudeCodeFileReadStatus.Failed, []);
        }
    }

    internal static bool WriteAtomically(
        ClaudeCodeCapturePaths paths,
        string destinationPath,
        Action<Stream> write)
    {
        var fileName = Path.GetFileName(destinationPath);
        var temporaryPath = paths.CreateTemporaryPath(fileName);
        try
        {
            using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.WriteThrough))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, destinationPath, overwrite: true);
            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(
                    destinationPath,
                    File.GetAttributes(destinationPath) | FileAttributes.NotContentIndexed);
            }

            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    internal static bool CleanupTemporaryFiles(ClaudeCodeCapturePaths paths, bool ignoreFailures)
    {
        if (!Directory.Exists(paths.GenerationDirectory))
        {
            return true;
        }

        var success = true;
        foreach (var prefix in new[] { ClaudeCodeCapturePaths.MarkerFileName, ClaudeCodeCapturePaths.SnapshotFileName })
        {
            IEnumerable<string> candidates;
            try
            {
                candidates = Directory.EnumerateFiles(
                    paths.GenerationDirectory,
                    string.Create(
                        System.Globalization.CultureInfo.InvariantCulture,
                        $"{prefix}.*{ClaudeCodeCapturePaths.TemporaryFileSuffix}"));
            }
            catch (IOException)
            {
                success = false;
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                success = false;
                continue;
            }

            foreach (var candidate in candidates)
            {
                success &= TryDelete(candidate);
            }
        }

        return ignoreFailures || success;
    }

    internal static bool TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static void TryDeleteEmptyDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path) &&
                !Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path, recursive: false);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
