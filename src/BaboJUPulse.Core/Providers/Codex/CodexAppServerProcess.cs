using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>
/// Owns one short-lived Codex app-server child. Standard output is read through a
/// bounded line reader, standard error is drained without logging, and cancellation or
/// disposal terminates the owned process tree.
/// </summary>
internal sealed class CodexAppServerProcess : IAsyncDisposable
{
    private readonly Process _process;
    private readonly StreamWriter _input;
    private readonly StreamReader _output;
    private readonly int _maximumMessageChars;
    private readonly TimeSpan _shutdownGrace;
    private readonly char[] _readBuffer = new char[4096];
    private int _readOffset;
    private int _readCount;
    private bool _disposed;

    private CodexAppServerProcess(
        Process process,
        StreamWriter input,
        StreamReader output,
        int maximumMessageChars,
        TimeSpan shutdownGrace)
    {
        _process = process;
        _input = input;
        _output = output;
        _maximumMessageChars = maximumMessageChars;
        _shutdownGrace = shutdownGrace;
    }

    internal bool HasExited
    {
        get
        {
            try
            {
                return _process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
    }

    internal static CodexAppServerProcess Start(CodexProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var startInfo = CreateStartInfo(options);
        var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                process.Dispose();
                throw new CodexProtocolException(
                    QuotaFailureKind.Unsupported,
                    "The Codex app-server process could not be started.");
            }
        }
        catch (Win32Exception exception)
        {
            process.Dispose();
            throw new CodexProtocolException(
                QuotaFailureKind.Unsupported,
                "The Codex app-server process could not be started.",
                exception);
        }
        catch (InvalidOperationException exception)
        {
            process.Dispose();
            throw new CodexProtocolException(
                QuotaFailureKind.Unsupported,
                "The Codex app-server process could not be started.",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            process.Dispose();
            throw new CodexProtocolException(
                QuotaFailureKind.Unsupported,
                "The Codex app-server process could not be started.",
                exception);
        }

        var input = process.StandardInput;
        var output = process.StandardOutput;
        var error = process.StandardError;
        _ = DrainErrorAsync(error);
        return new CodexAppServerProcess(process, input, output, options.MaximumMessageChars, options.ShutdownGrace);
    }

    internal async Task WriteLineAsync(string line, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(line);
        try
        {
            await _input.WriteAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _input.WriteAsync("\n".AsMemory(), cancellationToken).ConfigureAwait(false);
            await _input.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            throw new CodexProtocolException(
                QuotaFailureKind.Transient,
                "The Codex app-server input closed unexpectedly.",
                exception);
        }
        catch (ObjectDisposedException exception)
        {
            throw new CodexProtocolException(
                QuotaFailureKind.Transient,
                "The Codex app-server input is unavailable.",
                exception);
        }
    }

    internal async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        while (true)
        {
            if (_readCount == 0)
            {
                try
                {
                    _readCount = await _output.ReadAsync(_readBuffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                }
                catch (IOException exception)
                {
                    throw new CodexProtocolException(
                        QuotaFailureKind.Transient,
                        "The Codex app-server output closed unexpectedly.",
                        exception);
                }
                catch (ObjectDisposedException exception)
                {
                    throw new CodexProtocolException(
                        QuotaFailureKind.Transient,
                        "The Codex app-server output is unavailable.",
                        exception);
                }

                _readOffset = 0;
                if (_readCount == 0)
                {
                    return builder.Length == 0 ? null : builder.ToString();
                }
            }

            var start = _readOffset;
            for (var index = _readOffset; index < _readCount; index++)
            {
                if (_readBuffer[index] != '\n')
                {
                    continue;
                }

                if (builder.Length + (index - start) > _maximumMessageChars)
                {
                    throw new CodexProtocolException(
                        QuotaFailureKind.Malformed,
                        "The Codex app-server message exceeded the allowed size.");
                }

                builder.Append(_readBuffer, start, index - start);
                _readOffset = index + 1;
                if (_readOffset == _readCount)
                {
                    _readOffset = 0;
                    _readCount = 0;
                }

                return TrimCarriageReturn(builder.ToString());
            }

            builder.Append(_readBuffer, start, _readCount - start);
            _readOffset = 0;
            _readCount = 0;
            if (builder.Length > _maximumMessageChars)
            {
                throw new CodexProtocolException(
                    QuotaFailureKind.Malformed,
                    "The Codex app-server message exceeded the allowed size.");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _input.Close();
        }
        catch (IOException)
        {
        }

        if (!HasExited)
        {
            using var waitCancellation = new CancellationTokenSource();
            var waitTask = _process.WaitForExitAsync(waitCancellation.Token);
            var timeout = Task.Delay(_shutdownGrace);
            var finished = await Task.WhenAny(waitTask, timeout).ConfigureAwait(false);
            if (finished != waitTask)
            {
                await waitCancellation.CancelAsync().ConfigureAwait(false);
                KillTree();
                Observe(waitTask);
            }
            else
            {
                await waitCancellation.CancelAsync().ConfigureAwait(false);
                await waitTask.ConfigureAwait(false);
            }
        }

        _input.Dispose();
        _output.Dispose();
        _process.Dispose();
    }

    internal void KillTree()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (Win32Exception)
        {
        }
        catch (NotSupportedException)
        {
        }
    }

    private static ProcessStartInfo CreateStartInfo(CodexProviderOptions options)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = options.ExecutablePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        startInfo.ArgumentList.Add("-s");
        startInfo.ArgumentList.Add("read-only");
        startInfo.ArgumentList.Add("-a");
        startInfo.ArgumentList.Add("never");
        startInfo.ArgumentList.Add("app-server");
        startInfo.ArgumentList.Add("--listen");
        startInfo.ArgumentList.Add("stdio://");

        startInfo.Environment.Clear();
        CopyIfPresent(startInfo, "SystemRoot");
        CopyIfPresent(startInfo, "windir");
        CopyIfPresent(startInfo, "SystemDrive");
        CopyIfPresent(startInfo, "TEMP");
        CopyIfPresent(startInfo, "TMP");
        CopyIfPresent(startInfo, "TMPDIR");
        CopyIfPresent(startInfo, "USERPROFILE");
        CopyIfPresent(startInfo, "HOMEDRIVE");
        CopyIfPresent(startInfo, "HOMEPATH");
        CopyIfPresent(startInfo, "HOME");
        CopyIfPresent(startInfo, "LOCALAPPDATA");
        CopyIfPresent(startInfo, "APPDATA");
        CopyIfPresent(startInfo, "PATH");
        CopyIfPresent(startInfo, "PATHEXT");
        CopyIfPresent(startInfo, "COMSPEC");
        CopyIfPresent(startInfo, "DOTNET_ROOT");

        if (options.CodexHome is { } codexHome)
        {
            startInfo.Environment["CODEX_HOME"] = codexHome;
        }

        return startInfo;
    }

    private static void CopyIfPresent(ProcessStartInfo startInfo, string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (!string.IsNullOrEmpty(value))
        {
            startInfo.Environment[name] = value;
        }
    }

    private static async Task DrainErrorAsync(StreamReader reader)
    {
        var buffer = new char[4096];
        try
        {
            while (await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false) > 0)
            {
            }
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private static string TrimCarriageReturn(string value) =>
        value.EndsWith('\r') ? value[..^1] : value;

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
