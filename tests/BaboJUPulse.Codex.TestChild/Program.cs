using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BaboJUPulse.Codex.TestChild;

public static class TestChildMarker
{
}

internal static class Program
{
    private static readonly string NormalAccount =
        """
        {"account":{"type":"chatgpt","email":"person@example.invalid","planType":"plus","workspaceName":"Example"},"requiresOpenaiAuth":true,"userId":"user-1"}
        """;

    private static readonly string AlternateAccount =
        """
        {"account":{"type":"chatgpt","email":"other@example.invalid","planType":"pro","workspaceName":"Other"},"requiresOpenaiAuth":true,"userId":"user-2"}
        """;

    private static readonly string NormalRateLimits =
        """
        {"accountId":"account-1","ordinaryUsageAllowed":true,"rateLimits":{"primary":{"usedPercent":10,"resetsAt":1767225600,"windowDurationMins":300}},"rateLimitsByLimitId":{"codex":{"limitId":"codex","limitName":"Codex","planType":"plus","primary":{"usedPercent":25,"resetsAt":1767225600,"windowDurationMins":300},"secondary":{"usedPercent":50,"resetsAt":1767312000,"windowDurationMins":10080}},"other":{"limitId":"other","limitName":"Other","primary":{"usedPercent":0,"resetsAt":null,"windowDurationMins":null}}},"rateLimitResetCredits":{"availableCount":2,"credits":[{"id":"credit-1","resetType":"codexRateLimits","status":"available","grantedAt":1767000000,"expiresAt":1768000000}]}}
        """;

    public static async Task<int> Main(string[] args)
    {
        var codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrWhiteSpace(codexHome))
        {
            return 2;
        }

        var mode = await ReadModeAsync(codexHome).ConfigureAwait(false);
        await File.WriteAllTextAsync(
            Path.Combine(codexHome, "pid.txt"),
            Environment.ProcessId.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
        await File.WriteAllLinesAsync(
            Path.Combine(codexHome, "arguments.txt"),
            args).ConfigureAwait(false);

        if (string.Equals(mode, "stderrflood", StringComparison.Ordinal))
        {
            for (var index = 0; index < 2000; index++)
            {
                await Console.Error.WriteLineAsync("noise without raw provider data").ConfigureAwait(false);
            }
        }

        var accountReadCount = 0;
        string? line;
        while ((line = await Console.In.ReadLineAsync().ConfigureAwait(false)) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (!root.TryGetProperty("method", out var methodElement) ||
                methodElement.ValueKind != JsonValueKind.String)
            {
                if (root.TryGetProperty("id", out var responseId) &&
                    responseId.TryGetInt32(out var responseNumber) &&
                    responseNumber == 500)
                {
                    await File.WriteAllTextAsync(
                        Path.Combine(codexHome, "server-request-response.txt"),
                        root.TryGetProperty("error", out _) ? "error" : "unexpected").ConfigureAwait(false);
                }

                continue;
            }

            var method = methodElement.GetString();
            if (method is null)
            {
                continue;
            }

            await File.AppendAllTextAsync(
                Path.Combine(codexHome, "methods.txt"),
                method + Environment.NewLine).ConfigureAwait(false);

            if (string.Equals(method, "initialized", StringComparison.Ordinal))
            {
                continue;
            }

            if (!root.TryGetProperty("id", out var idElement) || !idElement.TryGetInt32(out var id))
            {
                continue;
            }

            switch (method)
            {
                case "initialize":
                    await WriteResultAsync(
                        id,
                        $$"""{"codexHome":"{{codexHome.Replace("\\", "\\\\")}}","platformFamily":"windows","platformOs":"{{(mode == "linux" ? "linux" : "windows")}}","userAgent":"codex-cli 0.172.0"}""").ConfigureAwait(false);
                    break;
                case "account/read":
                    accountReadCount++;
                    await HandleAccountReadAsync(codexHome, mode, id, accountReadCount).ConfigureAwait(false);
                    break;
                case "account/rateLimits/read":
                    await HandleRateLimitsAsync(codexHome, mode, id).ConfigureAwait(false);
                    break;
            }
        }

        return 0;
    }

    private static async Task HandleAccountReadAsync(string codexHome, string mode, int id, int count)
    {
        _ = codexHome;
        if (string.Equals(mode, "signedout", StringComparison.Ordinal))
        {
            await WriteResultAsync(id, """{"account":null,"requiresOpenaiAuth":true,"userId":null}""").ConfigureAwait(false);
            return;
        }

        if (string.Equals(mode, "apikey", StringComparison.Ordinal))
        {
            await WriteResultAsync(id, """{"account":{"type":"apiKey"},"requiresOpenaiAuth":true,"userId":null}""").ConfigureAwait(false);
            return;
        }

        if (string.Equals(mode, "missinguser", StringComparison.Ordinal))
        {
            await WriteResultAsync(id, """{"account":{"type":"chatgpt","email":null,"planType":"plus","workspaceName":"Example"},"requiresOpenaiAuth":true,"userId":null}""").ConfigureAwait(false);
            return;
        }

        if (string.Equals(mode, "longplan", StringComparison.Ordinal))
        {
            var longPlan = new string('p', 200);
            await WriteResultAsync(
                id,
                $$"""{"account":{"type":"chatgpt","email":null,"planType":"{{longPlan}}","workspaceName":"Example"},"requiresOpenaiAuth":true,"userId":"user-1"}""").ConfigureAwait(false);
            return;
        }

        if (string.Equals(mode, "mismatch", StringComparison.Ordinal) && count >= 2)
        {
            await WriteResultAsync(id, AlternateAccount).ConfigureAwait(false);
            return;
        }

        if (string.Equals(mode, "alternate", StringComparison.Ordinal))
        {
            await WriteResultAsync(id, AlternateAccount).ConfigureAwait(false);
            return;
        }

        await WriteResultAsync(id, NormalAccount).ConfigureAwait(false);
    }

    private static async Task HandleRateLimitsAsync(string codexHome, string mode, int id)
    {
        switch (mode)
        {
            case "hang":
            case "hangread":
                await Task.Delay(TimeSpan.FromMinutes(5)).ConfigureAwait(false);
                return;
            case "exit":
                Environment.Exit(3);
                return;
            case "malformed":
                await Console.Out.WriteLineAsync("not-json").ConfigureAwait(false);
                return;
            case "oversize":
                await Console.Out.WriteLineAsync(new string('x', 8192)).ConfigureAwait(false);
                return;
            case "badpercent":
                await WriteResultAsync(id, """{"accountId":"account-1","rateLimits":{},"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":101}}}}""").ConfigureAwait(false);
                return;
            case "badreset":
                await WriteResultAsync(id, """{"accountId":"account-1","rateLimits":{},"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":12,"resetsAt":999999999999999999,"windowDurationMins":-1}}}}""").ConfigureAwait(false);
                return;
            case "missingaccountid":
                await WriteResultAsync(id, """{"accountId":null,"rateLimits":{"primary":{"usedPercent":12}},"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":12}}}}""").ConfigureAwait(false);
                return;
            case "zeroreset":
                await WriteResultAsync(id, """{"accountId":"account-1","rateLimits":{"primary":{"usedPercent":0}},"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":0}}},"rateLimitResetCredits":{"availableCount":0,"credits":[]}}""").ConfigureAwait(false);
                return;
            case "nobanked":
                await WriteResultAsync(id, """{"accountId":"account-1","rateLimits":{"primary":{"usedPercent":0}},"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":0}}},"rateLimitResetCredits":null}""").ConfigureAwait(false);
                return;
            case "emptykeyed":
                await WriteResultAsync(id, """{"accountId":"account-1","rateLimits":{"primary":{"usedPercent":10}},"rateLimitsByLimitId":{}}""").ConfigureAwait(false);
                return;
            case "duplicatebucket":
                var duplicate =
                    "{\"id\":" + id.ToString(CultureInfo.InvariantCulture) +
                    ",\"result\":{\"accountId\":\"account-1\",\"rateLimits\":{},\"rateLimitsByLimitId\":{\"codex\":{\"primary\":{\"usedPercent\":10}},\"codex\":{\"primary\":{\"usedPercent\":20}}}}}";
                await Console.Out.WriteLineAsync(duplicate).ConfigureAwait(false);
                return;
            case "sparse":
                await Console.Out.WriteLineAsync("""{"method":"account/rateLimits/updated","params":{"rateLimits":{}}}""").ConfigureAwait(false);
                await WriteResultAsync(id, NormalRateLimits).ConfigureAwait(false);
                return;
            case "workspacerouting":
                await Console.Out.WriteLineAsync("""{"method":"account/updated","params":{"reason":"workspaceRoutingReady"}}""").ConfigureAwait(false);
                await WriteResultAsync(id, NormalRateLimits).ConfigureAwait(false);
                return;
            case "accountchange":
                await Console.Out.WriteLineAsync("""{"method":"account/updated"}""").ConfigureAwait(false);
                await WriteResultAsync(id, NormalRateLimits).ConfigureAwait(false);
                return;
            case "serverrequest":
                await Console.Out.WriteLineAsync("""{"id":500,"method":"account/logout","params":{}}""").ConfigureAwait(false);
                await WaitForServerRequestErrorAsync(codexHome).ConfigureAwait(false);
                await WriteResultAsync(id, NormalRateLimits).ConfigureAwait(false);
                return;
            case "alternate":
            case "sameuserotheraccount":
                await WriteResultAsync(id, NormalRateLimits.Replace("account-1", "account-2", StringComparison.Ordinal)).ConfigureAwait(false);
                return;
            default:
                await WriteResultAsync(id, NormalRateLimits).ConfigureAwait(false);
                return;
        }
    }

    private static async Task WaitForServerRequestErrorAsync(string codexHome)
    {
        string? line;
        while ((line = await Console.In.ReadLineAsync().ConfigureAwait(false)) is not null)
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.TryGetProperty("id", out var idElement) &&
                idElement.TryGetInt32(out var id) &&
                id == 500)
            {
                await File.WriteAllTextAsync(
                    Path.Combine(codexHome, "server-request-response.txt"),
                    root.TryGetProperty("error", out _) ? "error" : "unexpected").ConfigureAwait(false);
                return;
            }
        }
    }

    private static Task WriteResultAsync(int id, string result)
    {
        var response = new JsonObject
        {
            ["id"] = id,
            ["result"] = JsonNode.Parse(result),
        };
        return Console.Out.WriteLineAsync(response.ToJsonString());
    }

    private static async Task<string> ReadModeAsync(string codexHome)
    {
        var path = Path.Combine(codexHome, "mode.txt");
        return File.Exists(path)
            ? (await File.ReadAllTextAsync(path).ConfigureAwait(false)).Trim()
            : "normal";
    }
}
