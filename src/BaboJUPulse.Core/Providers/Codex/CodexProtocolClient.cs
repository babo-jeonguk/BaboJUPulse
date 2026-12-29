using System.Text.Json;
using System.Text.Json.Nodes;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>
/// Minimal newline-delimited JSON-RPC client for the Codex app server. It sends
/// allowlisted requests, matches response identifiers, ignores sparse quota
/// notifications as snapshots, records account-change notifications, and answers an
/// unexpected server request with an error instead of executing it.
/// </summary>
internal sealed class CodexProtocolClient
{
    private readonly CodexAppServerProcess _process;
    private readonly int _maximumMessageChars;
    private int _nextRequestId;

    internal CodexProtocolClient(CodexAppServerProcess process, int maximumMessageChars)
    {
        ArgumentNullException.ThrowIfNull(process);
        _process = process;
        _maximumMessageChars = maximumMessageChars;
    }

    internal bool AccountChanged { get; private set; }

    internal async Task SendNotificationAsync(string method, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        var message = new JsonObject
        {
            ["method"] = method,
        };
        await SendAsync(message, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<JsonElement> RequestAsync(
        string method,
        JsonNode? parameters,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        var requestId = ++_nextRequestId;
        var request = new JsonObject
        {
            ["id"] = requestId,
            ["method"] = method,
        };

        if (parameters is not null)
        {
            request["params"] = parameters;
        }

        await SendAsync(request, cancellationToken).ConfigureAwait(false);

        while (true)
        {
            var line = await _process.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                throw new CodexProtocolException(
                    QuotaFailureKind.Transient,
                    "The Codex app-server closed before a response was received.");
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 32 });
            }
            catch (JsonException exception)
            {
                throw new CodexProtocolException(
                    QuotaFailureKind.Malformed,
                    "The Codex app-server message was not valid JSON.",
                    exception);
            }

            using (document)
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    throw new CodexProtocolException(
                        QuotaFailureKind.Malformed,
                        "The Codex app-server message was not an object.");
                }

                if (root.TryGetProperty("method", out var notificationMethod))
                {
                    if (root.TryGetProperty("id", out var serverRequestId))
                    {
                        await SendUnsupportedServerRequestAsync(serverRequestId, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        HandleNotification(root, notificationMethod);
                    }

                    continue;
                }

                if (!root.TryGetProperty("id", out var responseId))
                {
                    throw new CodexProtocolException(
                        QuotaFailureKind.Malformed,
                        "The Codex app-server response had no request identifier.");
                }

                if (!responseId.TryGetInt32(out var matchedId) || matchedId != requestId)
                {
                    throw new CodexProtocolException(
                        QuotaFailureKind.Malformed,
                        "The Codex app-server response had an unexpected request identifier.");
                }

                if (root.TryGetProperty("error", out var error))
                {
                    throw CreateError(error);
                }

                if (!root.TryGetProperty("result", out var result))
                {
                    throw new CodexProtocolException(
                        QuotaFailureKind.Malformed,
                        "The Codex app-server response had no result.");
                }

                return result.Clone();
            }
        }
    }

    private async Task SendAsync(JsonObject message, CancellationToken cancellationToken)
    {
        var line = message.ToJsonString();
        if (line.Length > _maximumMessageChars)
        {
            throw new CodexProtocolException(
                QuotaFailureKind.Malformed,
                "The Codex app-server request exceeded the allowed size.");
        }

        await _process.WriteLineAsync(line, cancellationToken).ConfigureAwait(false);
    }

    private async Task SendUnsupportedServerRequestAsync(JsonElement id, CancellationToken cancellationToken)
    {
        var node = JsonNode.Parse(id.GetRawText());
        var response = new JsonObject
        {
            ["id"] = node,
            ["error"] = new JsonObject
            {
                ["code"] = -32601,
                ["message"] = "Unsupported request",
            },
        };
        await SendAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private void HandleNotification(JsonElement root, JsonElement methodElement)
    {
        if (methodElement.ValueKind != JsonValueKind.String)
        {
            return;
        }

        var method = methodElement.GetString();
        if (string.Equals(method, "account/updated", StringComparison.Ordinal))
        {
            if (IsWorkspaceRoutingReady(root))
            {
                return;
            }

            AccountChanged = true;
            return;
        }

        if (string.Equals(method, "account/login/completed", StringComparison.Ordinal) ||
            string.Equals(method, "account/gatewayOAuth/changed", StringComparison.Ordinal))
        {
            AccountChanged = true;
        }
    }

    private static bool IsWorkspaceRoutingReady(JsonElement root) =>
        root.TryGetProperty("params", out var parameters) &&
        parameters.ValueKind == JsonValueKind.Object &&
        parameters.TryGetProperty("reason", out var reason) &&
        reason.ValueKind == JsonValueKind.String &&
        string.Equals(reason.GetString(), "workspaceRoutingReady", StringComparison.Ordinal);

    private static CodexProtocolException CreateError(JsonElement error)
    {
        if (error.ValueKind == JsonValueKind.Object &&
            error.TryGetProperty("code", out var codeElement) &&
            codeElement.TryGetInt32(out var code))
        {
            return code switch
            {
                -32601 => new CodexProtocolException(
                    QuotaFailureKind.Unsupported,
                    "The Codex app-server does not support the required method."),
                -32001 => new CodexProtocolException(
                    QuotaFailureKind.Transient,
                    "The Codex app-server is overloaded."),
                _ => new CodexProtocolException(
                    QuotaFailureKind.Transient,
                    "The Codex app-server returned an error."),
            };
        }

        return new CodexProtocolException(
            QuotaFailureKind.Malformed,
            "The Codex app-server returned an error without a usable code.");
    }
}
