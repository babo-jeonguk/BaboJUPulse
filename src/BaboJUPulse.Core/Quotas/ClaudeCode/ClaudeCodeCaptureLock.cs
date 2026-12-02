using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Bounded cross-process coordination for one capture generation. The helper, the
/// adapter's read, and removal use the same named mutex so a late writer cannot race a
/// marker deletion. A crash abandons the mutex; the next waiter proceeds conservatively.
/// </summary>
internal sealed class ClaudeCodeCaptureLock : IDisposable
{
    private const string MutexNamePrefix = "BaboJUPulse.ClaudeCode.Capture.";
    private const int NameHashCharacters = 32;

    private readonly Mutex _mutex;
    private bool _held;

    private ClaudeCodeCaptureLock(Mutex mutex)
    {
        _mutex = mutex;
        _held = true;
    }

    internal static ClaudeCodeCaptureLock? TryAcquire(
        ClaudeCodeCapturePaths paths,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "The coordination timeout must be positive.");
        }

        var mutex = new Mutex(initiallyOwned: false, CreateName(paths.GenerationDirectory));
        try
        {
            bool acquired;
            try
            {
                acquired = mutex.WaitOne(timeout);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
            {
                mutex.Dispose();
                return null;
            }

            return new ClaudeCodeCaptureLock(mutex);
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
    }

    private static string CreateName(string generationDirectory)
    {
        var normalized = OperatingSystem.IsWindows()
            ? generationDirectory.ToUpperInvariant()
            : generationDirectory;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return MutexNamePrefix + Convert.ToHexString(hash)[..NameHashCharacters];
    }

    public void Dispose()
    {
        if (!_held)
        {
            return;
        }

        _held = false;
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
