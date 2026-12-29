using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// Owns one Claude Code process in its stream-json print mode, from the start to the end
/// of its process tree. Ported from TasteCode (Apache-2.0) at 4d0479b, cli-runtime.ts;
/// see THIRD_PARTY_NOTICES.md.
/// </summary>
internal sealed class ClaudeCodeProcess : IDisposable
{
    /// <summary>The grace between closing stdin and stopping a process that has not exited.</summary>
    private static readonly TimeSpan GracefulExit = TimeSpan.FromSeconds(2);

    private const int ErrorTailLength = 4096;

    private static readonly string[] Arguments =
    [
        "-p",
        "--output-format",
        "stream-json",
        "--verbose",
        "--input-format",
        "stream-json",
        "--setting-sources=",
        "--strict-mcp-config",
        "--no-session-persistence",
        "--settings",
        """{"disableAllHooks":true}""",
    ];

    private readonly Process _process;
    private readonly StringBuilder _errorTail = new();
    private readonly Task _errors;

    private ClaudeCodeProcess(Process process)
    {
        _process = process;
        _errors = ReadErrorsAsync();
    }

    internal StreamWriter Input => _process.StandardInput;

    internal StreamReader Output => _process.StandardOutput;

    internal static ClaudeCodeProcess Start(
        string executablePath,
        string configDirectory,
        string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        ClaudeCodeChildEnvironment.Apply(
            startInfo.Environment,
            configDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
            return new ClaudeCodeProcess(process);
        }
        catch (Win32Exception exception)
        {
            process.Dispose();
            throw NotStarted(exception);
        }
    }

    /// <summary>
    /// Ends the read: closes stdin, stops a process still running after the grace, and
    /// returns the end of what it wrote to stderr. The text can carry account details. The
    /// read calls it once; <paramref name="streams"/> is null when no stream was started.
    /// </summary>
    internal async Task<string> CloseAsync(Task? streams)
    {
        await StopAsync().ConfigureAwait(false);
        if (streams is null)
        {
            return string.Empty;
        }

        // A pipe that a surviving descendant holds open must not block the end of the read.
        await Task.WhenAny(
            Task.WhenAll(streams, _errors),
            Task.Delay(GracefulExit, CancellationToken.None)).ConfigureAwait(false);
        lock (_errorTail)
        {
            return _errorTail.ToString();
        }
    }

    internal async Task<int> WaitForExitCodeAsync()
    {
        await _process.WaitForExitAsync().ConfigureAwait(false);
        return _process.ExitCode;
    }

    /// <summary>Releases the handle only; <see cref="CloseAsync"/> ends the process.</summary>
    public void Dispose() => _process.Dispose();

    private async Task StopAsync()
    {
        try
        {
            _process.StandardInput.Close();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            // The process has already closed its end, or a write it never read is still open.
        }

        if (await ExitsAsync().ConfigureAwait(false))
        {
            return;
        }

        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or AggregateException)
        {
            // It exited between the check and the stop, or part of its tree already had.
        }

        await ExitsAsync().ConfigureAwait(false);
    }

    private async Task<bool> ExitsAsync()
    {
        using var grace = new CancellationTokenSource(GracefulExit);
        try
        {
            await _process.WaitForExitAsync(grace.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task ReadErrorsAsync()
    {
        var buffer = new char[1024];
        try
        {
            int count;
            while ((count = await _process.StandardError.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
            {
                lock (_errorTail)
                {
                    _errorTail.Append(buffer, 0, count);
                    if (_errorTail.Length > ErrorTailLength)
                    {
                        _errorTail.Remove(0, _errorTail.Length - ErrorTailLength);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The tail only refines the failure category; what arrived so far is enough.
        }
    }

    private static ClaudeCodeUsageException NotStarted(Win32Exception exception) =>
        new(QuotaFailureKind.Transient, "Claude Code could not be started.", exception);
}
