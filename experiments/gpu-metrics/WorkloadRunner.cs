using System.ComponentModel;
using System.Diagnostics;

namespace GpuMetricsProbe;

public sealed class WorkloadRunner : IAsyncDisposable
{
    private readonly string _profileDirectory;
    private Process? _process;
    private string? _cleanupWarning;

    private WorkloadRunner(string profileDirectory) => _profileDirectory = profileDirectory;

    public string? CleanupWarning => _cleanupWarning;

    public static WorkloadRunner? TryStart(out string? error)
    {
        error = null;
        string? edgePath = FindEdge();
        if (edgePath is null)
        {
            error = "Microsoft Edge was not found in the standard installation locations.";
            return null;
        }

        string workloadPath = Path.Combine(AppContext.BaseDirectory, "Workload.html");
        if (!File.Exists(workloadPath))
        {
            error = "Workload.html was not found next to the probe executable.";
            return null;
        }

        string profileDirectory = Path.Combine(
            Path.GetTempPath(),
            "gpu-metrics-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profileDirectory);

        var startInfo = new ProcessStartInfo(edgePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        startInfo.ArgumentList.Add("--headless=new");
        startInfo.ArgumentList.Add("--disable-gpu-sandbox");
        startInfo.ArgumentList.Add("--enable-gpu");
        startInfo.ArgumentList.Add("--use-angle=d3d11");
        startInfo.ArgumentList.Add("--disable-software-rasterizer");
        startInfo.ArgumentList.Add("--no-first-run");
        startInfo.ArgumentList.Add("--window-size=1280,720");
        startInfo.ArgumentList.Add("--user-data-dir=" + profileDirectory);
        startInfo.ArgumentList.Add(new Uri(workloadPath).AbsoluteUri);

        try
        {
            Process? process = Process.Start(startInfo);
            if (process is null)
            {
                error = "Edge process did not start.";
                Directory.Delete(profileDirectory, recursive: true);
                return null;
            }

            return new WorkloadRunner(profileDirectory) { _process = process };
        }
        catch (Win32Exception exception)
        {
            error = $"Edge process could not start: {exception.Message}";
            Directory.Delete(profileDirectory, recursive: true);
            return null;
        }
        catch (InvalidOperationException exception)
        {
            error = $"Edge process could not start: {exception.Message}";
            Directory.Delete(profileDirectory, recursive: true);
            return null;
        }
    }

    public async Task StopAsync()
    {
        Process? process = _process;
        _process = null;
        if (process is not null)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // The process exited between the check and the kill.
            }
            catch (Win32Exception exception)
            {
                _cleanupWarning = $"Edge process could not be stopped: {exception.Message}";
            }

            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _cleanupWarning = "Edge process did not exit within five seconds.";
            }

            process.Dispose();
        }

        if (Directory.Exists(_profileDirectory))
        {
            try
            {
                Directory.Delete(_profileDirectory, recursive: true);
            }
            catch (IOException exception)
            {
                _cleanupWarning = $"Temporary Edge profile could not be removed: {exception.Message}";
            }
            catch (UnauthorizedAccessException exception)
            {
                _cleanupWarning = $"Temporary Edge profile could not be removed: {exception.Message}";
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
    }

    private static string? FindEdge()
    {
        string[] candidates =
        [
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft",
                "Edge",
                "Application",
                "msedge.exe"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Microsoft",
                "Edge",
                "Application",
                "msedge.exe"),
        ];

        foreach (string candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
