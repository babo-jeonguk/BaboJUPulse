using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Asks one short-lived Claude Code process for its usage and closes it. No message goes
/// to a model. Ported from TasteCode (Apache-2.0) at 4d0479b, cli-runtime.ts and
/// limits.ts, with the empty working folder of rex-pack (MIT) and the disabled hooks and
/// sign-in failure text of conduit (MIT); see THIRD_PARTY_NOTICES.md.
/// </summary>
internal sealed partial class ClaudeCodeUsageClient
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    private readonly string _executablePath;
    private readonly string _configDirectory;
    private readonly TimeSpan _timeout;

    internal ClaudeCodeUsageClient(
        string executablePath,
        string configDirectory,
        TimeSpan? timeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        _executablePath = executablePath;
        _configDirectory = configDirectory;
        _timeout = timeout ?? DefaultTimeout;
    }

    internal async Task<JsonElement> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var workingDirectory = Directory.CreateTempSubdirectory("babojupulse-claude-");
        try
        {
            return await ReadInAsync(workingDirectory.FullName, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Delete(workingDirectory);
        }
    }

    private async Task<JsonElement> ReadInAsync(
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        await using var process = ClaudeCodeProcess.Start(
            _executablePath,
            _configDirectory,
            workingDirectory);
        var requestId = Guid.NewGuid().ToString("D");
        var answer = new TaskCompletionSource<JsonElement>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var output = ReadOutputAsync(process.Output, requestId, answer);
        try
        {
            await SendAsync(process.Input, requestId).ConfigureAwait(false);
            return await answer.Task.WaitAsync(_timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new ClaudeCodeUsageException(
                QuotaFailureKind.Transient,
                "The Claude Code usage request timed out.",
                exception);
        }
        catch (ClaudeCodeRequestException exception)
        {
            throw CreateFailure(exception, await process.CloseAsync(output).ConfigureAwait(false));
        }
        finally
        {
            await process.CloseAsync(output).ConfigureAwait(false);
        }
    }

    private static async Task SendAsync(StreamWriter input, string requestId)
    {
        var initialize = new JsonObject
        {
            ["subtype"] = "initialize",
            ["systemPrompt"] = new JsonArray(string.Empty),
        };
        var usage = new JsonObject
        {
            ["subtype"] = "get_usage",
            ["skip_behaviors"] = true,
        };

        try
        {
            await input.WriteAsync(
                CreateRequest(Guid.NewGuid().ToString("D"), initialize) +
                CreateRequest(requestId, usage)).ConfigureAwait(false);
            await input.FlushAsync().ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            throw new ClaudeCodeRequestException("The process closed its input.", exception);
        }
    }

    private static string CreateRequest(string requestId, JsonObject request) =>
        new JsonObject
        {
            ["type"] = "control_request",
            ["request_id"] = requestId,
            ["request"] = request,
        }.ToJsonString() + "\n";

    /// <summary>
    /// Completes the answer with the usage response and keeps reading to the end, so a
    /// closing process never waits on a full pipe. Every other line is ignored.
    /// </summary>
    private static async Task ReadOutputAsync(
        StreamReader reader,
        string requestId,
        TaskCompletionSource<JsonElement> answer)
    {
        try
        {
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                ReadLine(line, requestId, answer);
            }

            answer.TrySetException(new ClaudeCodeRequestException("The process ended without an answer."));
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            answer.TrySetException(new ClaudeCodeRequestException("The process output failed.", exception));
        }
    }

    private static void ReadLine(
        string line,
        string requestId,
        TaskCompletionSource<JsonElement> answer)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (!HasText(root, "type", "control_response") ||
                !root.TryGetProperty("response", out var response) ||
                !HasText(response, "request_id", requestId))
            {
                return;
            }

            if (HasText(response, "subtype", "success"))
            {
                // A success without a payload is a changed shape; the mapper rejects it.
                answer.TrySetResult(response.TryGetProperty("response", out var usage)
                    ? usage.Clone()
                    : default);
            }
            else if (HasText(response, "subtype", "error") &&
                response.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.String)
            {
                answer.TrySetException(new ClaudeCodeRequestException(error.GetString() ?? string.Empty));
            }
        }
        catch (JsonException)
        {
            // Not a protocol line.
        }
    }

    private static bool HasText(JsonElement element, string name, string expected) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        value.ValueEquals(expected);

    private static ClaudeCodeUsageException CreateFailure(
        ClaudeCodeRequestException exception,
        string errorText)
    {
        // The process text stays here: neither the message nor the inner exception of the
        // reported failure may carry it.
        return SignInFailure().IsMatch($"{exception.Message}\n{errorText}")
            ? new ClaudeCodeUsageException(
                QuotaFailureKind.AuthRequired,
                "Claude Code is not signed in for this folder.")
            : new ClaudeCodeUsageException(
                QuotaFailureKind.Transient,
                "The Claude Code usage request failed.");
    }

    private static void Delete(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An empty folder left in the temporary directory does not affect the read.
        }
    }

    [GeneratedRegex(
        "not logged in|not authenticated|login required|please log in|please run /login|authentication failed|authentication_error|invalid_api_key|invalid (?:oauth |authentication )?(?:token|credentials)|unauthorized",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SignInFailure();

    /// <summary>A request that got an error or no answer. Its text stays inside the client.</summary>
    private sealed class ClaudeCodeRequestException : Exception
    {
        internal ClaudeCodeRequestException(string message)
            : base(message)
        {
        }

        internal ClaudeCodeRequestException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
