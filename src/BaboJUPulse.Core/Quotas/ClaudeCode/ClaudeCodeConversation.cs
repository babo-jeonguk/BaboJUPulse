using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// The control messages of one Claude Code process: it asks for the usage, and it answers
/// what the process asks meanwhile. Ported from `ClaudeCliQuery` in TasteCode (Apache-2.0)
/// at 4d0479b, cli-runtime.ts; see THIRD_PARTY_NOTICES.md.
/// </summary>
internal sealed class ClaudeCodeConversation
{
    /// <summary>JavaScript's parser has no depth limit, and an unknown field may be deep.</summary>
    private static readonly JsonDocumentOptions AnyDepth = new() { MaxDepth = int.MaxValue };

    private readonly string _usageRequestId = Guid.NewGuid().ToString("D");
    private readonly TaskCompletionSource<JsonElement> _usage = new(
        TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly ClaudeCodeProcess _process;

    /// <summary>Requests and answers are written from different threads.</summary>
    private readonly TextWriter _input;

    /// <summary>The latest message was an error result; its text explains the exit that follows.</summary>
    private string? _errorResult;

    internal ClaudeCodeConversation(ClaudeCodeProcess process)
    {
        _process = process;
        _input = TextWriter.Synchronized(process.Input);
    }

    /// <summary>The usage answer, or a <see cref="ClaudeCodeRequestException"/>.</summary>
    internal Task<JsonElement> Usage => _usage.Task;

    internal void RequestUsage()
    {
        try
        {
            Send("control_request", Guid.NewGuid().ToString("D"), "request", new JsonObject
            {
                ["subtype"] = "initialize",
                ["systemPrompt"] = new JsonArray(string.Empty),
            });
            Send("control_request", _usageRequestId, "request", new JsonObject
            {
                ["subtype"] = "get_usage",
                ["skip_behaviors"] = true,
            });
        }
        catch (IOException)
        {
            // The process has already ended; reading its output reports that.
        }
    }

    /// <summary>
    /// Keeps reading to the end after the answer, so a closing process never waits on a
    /// full pipe.
    /// </summary>
    internal async Task ReadOutputAsync()
    {
        try
        {
            while (await _process.Output.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                ReadLine(line);
            }

            var exitCode = await _process.WaitForExitCodeAsync().ConfigureAwait(false);
            _usage.TrySetException(new ClaudeCodeRequestException(
                exitCode != 0 && _errorResult is { } text ? text : "The process ended without an answer."));
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            _usage.TrySetException(new ClaudeCodeRequestException("The process output failed.", exception));
        }
    }

    private void ReadLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(line, AnyDepth);
            OnMessage(document.RootElement);
        }
        catch (JsonException)
        {
            // Not a protocol line.
        }
    }

    private void OnMessage(JsonElement message)
    {
        switch (Text(message, "type"))
        {
            case "control_response":
                OnResponse(Property(message, "response"));
                return;
            case "control_request":
                Answer(message);
                return;
            case null or "control_cancel_request" or "keep_alive" or "transcript_mirror":
                return;
            case "result":
                _errorResult = ErrorText(message);
                return;
            default:
                _errorResult = null;
                return;
        }
    }

    private void OnResponse(JsonElement response)
    {
        if (Text(response, "request_id") != _usageRequestId)
        {
            foreach (var pending in Items(Property(Property(response, "response"), "pending_permission_requests")))
            {
                Answer(pending);
            }

            return;
        }

        if (Text(response, "subtype") == "success")
        {
            // A success without a payload is a changed shape; the mapper rejects it.
            var usage = Property(response, "response");
            _usage.TrySetResult(usage.ValueKind == JsonValueKind.Undefined ? usage : usage.Clone());
        }
        else if (Text(response, "subtype") == "error" && Text(response, "error") is { } error)
        {
            _usage.TrySetException(new ClaudeCodeRequestException(error));
        }
    }

    /// <summary>Declines or refuses what the process asks; a usage read grants nothing.</summary>
    private void Answer(JsonElement message)
    {
        var subtype = Text(Property(message, "request"), "subtype");
        if (Text(message, "request_id") is not { } id ||
            subtype is null or "remote_tool_call" or "remote_plumbing_call" or "remote_tools_probe"
                or "remote_tools_reannounce" or "request_user_dialog")
        {
            return;
        }

        var response = new JsonObject
        {
            ["subtype"] = subtype == "elicitation" ? "success" : "error",
            ["request_id"] = id,
        };
        if (subtype == "elicitation")
        {
            response["response"] = new JsonObject { ["action"] = "decline" };
        }
        else
        {
            response["error"] = $"Unsupported control request subtype: {subtype}";
        }

        try
        {
            Send("control_response", null, "response", response);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The input is closed: the read is over.
        }
    }

    private void Send(string type, string? requestId, string name, JsonObject content)
    {
        var message = new JsonObject { ["type"] = type };
        if (requestId is not null)
        {
            message["request_id"] = requestId;
        }

        message[name] = content;
        _input.Write(message.ToJsonString() + "\n");
        _input.Flush();
    }

    private static string? ErrorText(JsonElement result)
    {
        if (Property(result, "is_error").ValueKind != JsonValueKind.True)
        {
            return null;
        }

        var text = Text(result, "subtype") == "success"
            ? Text(result, "result")
            : string.Join("; ", Items(Property(result, "errors"))
                .Where(error => error.ValueKind == JsonValueKind.String)
                .Select(error => error.GetString()?.Trim())
                .Where(error => !string.IsNullOrEmpty(error)));
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>The named property, or an undefined element when there is none.</summary>
    private static JsonElement Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value
            : default;

    private static string? Text(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static JsonElement.ArrayEnumerator Items(JsonElement element) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : default;
}
