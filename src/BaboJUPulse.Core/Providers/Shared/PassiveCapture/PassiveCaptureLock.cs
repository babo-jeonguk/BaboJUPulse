using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace BaboJUPulse.Core.Providers.Shared.PassiveCapture;

/// <summary>
/// Bounded cross-process coordination for one capture generation. The helper, the
/// adapter's read, and removal use the same named mutex so a late writer cannot race a
/// marker deletion. A crash abandons the mutex; the next waiter proceeds conservatively.
/// </summary>
internal sealed class PassiveCaptureLock : IDisposable
{
    private const int NameHashCharacters = 32;

    private readonly Mutex _mutex;
    private bool _held;

    private PassiveCaptureLock(Mutex mutex)
    {
        _mutex = mutex;
        _held = true;
    }

    internal static PassiveCaptureLock? TryAcquire(
        PassiveCapturePaths paths,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "The coordination timeout must be positive.");
        }

        var mutex = new Mutex(initiallyOwned: false, CreateName(paths));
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

            return new PassiveCaptureLock(mutex);
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
    }

    private static string CreateName(PassiveCapturePaths paths)
    {
        var normalized = OperatingSystem.IsWindows()
            ? paths.GenerationDirectory.ToUpperInvariant()
            : paths.GenerationDirectory;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return paths.Layout.MutexNamePrefix + Convert.ToHexString(hash)[..NameHashCharacters];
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
