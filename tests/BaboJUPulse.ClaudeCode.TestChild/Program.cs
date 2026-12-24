using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BaboJUPulse.ClaudeCode.TestChild;

public static class TestChildMarker
{
}

/// <summary>
/// A stand-in for Claude Code's stream-json mode. The configuration folder holds the mode
/// to play and receives what the child saw, so a test can check the real call.
/// </summary>
internal static class Program
{
    private const string Usage =
        """
        {"subscription_type":"pro","rate_limits_available":true,"rate_limits":{"five_hour":{"utilization":25,"resets_at":null},"seven_day":{"utilization":50,"resets_at":"2026-10-23T06:00:00+00:00"}}}
        """;

    private const string NoPlan =
        """
        {"subscription_type":null,"rate_limits_available":false,"rate_limits":null}
        """;

    public static async Task<int> Main(string[] args)
    {
        var folder = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return 2;
        }

        var modePath = Path.Combine(folder, "mode.txt");
        var mode = File.Exists(modePath) ? (await File.ReadAllTextAsync(modePath)).Trim() : "usage";
        await RecordAsync(folder, args);
        if (mode == "exit")
        {
            await Console.Error.WriteLineAsync("private detail");
            return 1;
        }

        if (mode == "tree")
        {
            using var descendant = Process.Start(new ProcessStartInfo(Environment.ProcessPath ?? string.Empty)
            {
                Environment = { ["CLAUDE_CONFIG_DIR"] = Directory.CreateDirectory(Path.Combine(folder, "child")).FullName },
                RedirectStandardInput = true,
            });
            await Task.Delay(Timeout.Infinite);
        }

        while (await Console.In.ReadLineAsync() is { } line)
        {
            await SaveAsync(folder, "requests.txt", line + "\n", FileMode.Append);
            await AnswerAsync(mode, line);
        }

        if (mode == "stays")
        {
            await Task.Delay(Timeout.Infinite);
        }

        if (mode == "signed-out-at-close")
        {
            await Console.Error.WriteLineAsync("authentication_error for person@example.invalid");
        }

        await SaveAsync(folder, "closed.txt", "stdin closed");
        return 0;
    }

    private static async Task RecordAsync(string folder, string[] args)
    {
        await SaveAsync(folder, "pid.txt", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        await SaveAsync(folder, "arguments.txt", string.Concat(args.Select(argument => argument + "\n")));
        await SaveAsync(folder, "directory.txt", Environment.CurrentDirectory);
        await SaveAsync(
            folder,
            "directory-entries.txt",
            Directory.EnumerateFileSystemEntries(Environment.CurrentDirectory).Count().ToString(CultureInfo.InvariantCulture));
        await SaveAsync(folder, "starts.txt", "start\n", FileMode.Append);
    }

    /// <summary>Two children can use one folder at once, so neither may lock the other out.</summary>
    private static async Task SaveAsync(
        string folder,
        string name,
        string text,
        FileMode mode = FileMode.Create)
    {
        await using var stream = new FileStream(
            Path.Combine(folder, name),
            mode,
            FileAccess.Write,
            FileShare.ReadWrite);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(text));
    }

    private static async Task AnswerAsync(string mode, string line)
    {
        using var document = JsonDocument.Parse(line);
        var id = document.RootElement.GetProperty("request_id").GetString();
        var subtype = document.RootElement.GetProperty("request").GetProperty("subtype").GetString();
        if (subtype == "initialize")
        {
            await Console.Out.WriteLineAsync("startup noise\n\n{\"type\":\"system\",\"subtype\":\"init\"}");
            await WriteAsync(id, "success", "response", new JsonObject { ["commands"] = new JsonArray() });
            return;
        }

        switch (mode)
        {
            case "silent" or "tree":
                return;
            case "signed-out":
                await WriteAsync(id, "error", "error", "Not logged in. Please run /login");
                return;
            case "signed-out-stderr":
                await Console.Error.WriteLineAsync("authentication_error for person@example.invalid");
                await WriteAsync(id, "error", "error", "request failed");
                return;
            case "signed-out-result":
                await Console.Out.WriteLineAsync(
                    """{"type":"result","subtype":"error_during_execution","is_error":true,"errors":["Not logged in for person@example.invalid"]}""");
                Environment.Exit(1);
                return;
            case "asks":
                await AskAsync("elicitation", "\"response\":{\"action\":\"decline\"}");
                await AskAsync("can_use_tool", "\"subtype\":\"error\"");
                await WriteAsync(id, "success", "response", JsonNode.Parse(Usage));
                return;
            case "floods" or "floods-silent":
                await WriteAsync("another request", "success", "response", new JsonObject
                {
                    ["pending_permission_requests"] = new JsonArray([.. Enumerable.Range(0, 5000).Select(number =>
                        new JsonObject
                        {
                            ["type"] = "control_request",
                            ["request_id"] = $"pending-{number}",
                            ["request"] = new JsonObject { ["subtype"] = "can_use_tool" },
                        })]),
                });
                if (mode == "floods")
                {
                    await WriteAsync(id, "success", "response", JsonNode.Parse(Usage));
                }

                await Task.Delay(Timeout.Infinite);
                return;
            case "deep":
                await WriteAsync(id, "success", "response", JsonNode.Parse(
                    Usage.Replace("{\"subscription_type\"", $"{{\"unknown\":{new string('[', 100)}{new string(']', 100)},\"subscription_type\"", StringComparison.Ordinal),
                    documentOptions: new JsonDocumentOptions { MaxDepth = 200 }));
                return;
            case "error" or "signed-out-at-close":
                await WriteAsync(id, "error", "error", "private detail");
                return;
            default:
                await WriteAsync(id, "success", "response", JsonNode.Parse(mode switch
                {
                    "no-plan" => NoPlan,
                    "changed" => """{"rate_limits_available":true,"rate_limits":"changed"}""",
                    "empty" => """{"rate_limits_available":true,"rate_limits":{}}""",
                    _ => Usage,
                }));
                return;
        }
    }

    /// <summary>Goes on only after the reader sent the expected reply.</summary>
    private static async Task AskAsync(string subtype, string expected)
    {
        await Console.Out.WriteLineAsync(
            $$$"""{"type":"control_request","request_id":"ask-{{{subtype}}}","request":{"subtype":"{{{subtype}}}"}}""");
        while (await Console.In.ReadLineAsync() is { } line)
        {
            if (line.Contains($"\"request_id\":\"ask-{subtype}\"", StringComparison.Ordinal) &&
                line.Contains(expected, StringComparison.Ordinal))
            {
                return;
            }
        }
    }

    private static Task WriteAsync(string? id, string subtype, string name, JsonNode? value) =>
        Console.Out.WriteLineAsync(new JsonObject
        {
            ["type"] = "control_response",
            ["response"] = new JsonObject
            {
                ["subtype"] = subtype,
                ["request_id"] = id,
                [name] = value,
            },
        }.ToJsonString());
}
