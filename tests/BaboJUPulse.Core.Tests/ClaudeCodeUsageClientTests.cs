using System.Text.Json;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeUsageClientTests
{
    [Fact]
    public async Task ReadsUsageWithTheReferenceCallAndCloses()
    {
        using var child = new ClaudeCodeTestChild();

        var usage = await child.CreateClient().ReadAsync(CancellationToken.None);

        Assert.Equal(
            25,
            usage.GetProperty("rate_limits").GetProperty("five_hour").GetProperty("utilization").GetInt32());
        Assert.Equal(
            [
                "-p", "--output-format", "stream-json", "--verbose", "--input-format", "stream-json",
                "--setting-sources=", "--strict-mcp-config", "--no-session-persistence",
                "--settings", """{"disableAllHooks":true}""",
            ],
            child.Read("arguments.txt").ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'));
        AssertRequests(child.Read("requests.txt"));
        Assert.True(child.Exists("closed.txt"), "The child was stopped instead of closed.");
        Assert.Equal("0", child.Read("directory-entries.txt"));
        Assert.False(Directory.Exists(child.Read("directory.txt")), "The working folder was left behind.");
        await child.AssertProcessGoneAsync();
    }

    [Theory]
    [InlineData("signed-out", QuotaFailureKind.AuthRequired)]
    [InlineData("signed-out-stderr", QuotaFailureKind.AuthRequired)]
    [InlineData("signed-out-result", QuotaFailureKind.AuthRequired)]
    [InlineData("signed-out-at-close", QuotaFailureKind.AuthRequired)]
    [InlineData("error", QuotaFailureKind.Transient)]
    [InlineData("exit", QuotaFailureKind.Transient)]
    public async Task AFailedRequestReportsOnlyItsCategory(string mode, object kind)
    {
        using var child = new ClaudeCodeTestChild(mode);

        var exception = await Assert.ThrowsAsync<ClaudeCodeUsageException>(
            () => child.CreateClient().ReadAsync(CancellationToken.None));

        Assert.Equal(kind, exception.Kind);
        Assert.DoesNotContain("private detail", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("example.invalid", exception.ToString(), StringComparison.Ordinal);
        await child.AssertProcessGoneAsync();
    }

    [Theory]
    [InlineData("asks")]
    [InlineData("deep")]
    [InlineData("floods")]
    public async Task QuestionsOrAnUnknownFieldDoNotStopTheAnswer(string mode)
    {
        using var child = new ClaudeCodeTestChild(mode);

        var usage = await child.CreateClient().ReadAsync(CancellationToken.None);

        Assert.True(usage.GetProperty("rate_limits_available").GetBoolean());
    }

    [Theory]
    [InlineData("silent")]
    [InlineData("tree")]
    [InlineData("floods-silent")]
    public async Task AStuckRequestIsStoppedWithItsProcessTree(string mode)
    {
        using var child = new ClaudeCodeTestChild(mode);

        var exception = await Assert.ThrowsAsync<ClaudeCodeUsageException>(
            () => child.CreateClient(TimeSpan.FromSeconds(3)).ReadAsync(CancellationToken.None));

        Assert.Equal(QuotaFailureKind.Transient, exception.Kind);
        await child.AssertProcessGoneAsync();
        if (mode == "tree")
        {
            await child.AssertProcessGoneAsync(Path.Combine("child", "pid.txt"));
        }

        Assert.False(Directory.Exists(child.Read("directory.txt")), "The working folder was left behind.");
    }

    [Fact]
    public async Task AProcessThatIgnoresTheCloseIsStoppedAfterItsAnswer()
    {
        using var child = new ClaudeCodeTestChild("stays");

        await child.CreateClient().ReadAsync(CancellationToken.None);

        await child.AssertProcessGoneAsync();
    }

    [Fact]
    public async Task CancellingTheReadStopsTheProcess()
    {
        using var child = new ClaudeCodeTestChild("silent");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => child.CreateClient().ReadAsync(cancellation.Token));

        await child.AssertProcessGoneAsync();
    }

    [Fact]
    public async Task AProgramThatCannotStartIsAFailedRead()
    {
        using var child = new ClaudeCodeTestChild();
        var client = new ClaudeCodeUsageClient(Path.Combine(child.Folder, "missing.exe"), child.Folder);

        var exception = await Assert.ThrowsAsync<ClaudeCodeUsageException>(
            () => client.ReadAsync(CancellationToken.None));

        Assert.Equal(QuotaFailureKind.Transient, exception.Kind);
    }

    private static void AssertRequests(string text)
    {
        var requests = text.TrimEnd('\n').Split('\n').Select(line => JsonDocument.Parse(line)).ToArray();
        Assert.Equal(2, requests.Length);
        Assert.All(requests, request =>
            Assert.Equal("control_request", request.RootElement.GetProperty("type").GetString()));
        Assert.NotEqual(
            requests[0].RootElement.GetProperty("request_id").GetString(),
            requests[1].RootElement.GetProperty("request_id").GetString());
        Assert.Equal(
            """{"subtype":"initialize","systemPrompt":[""]}""",
            requests[0].RootElement.GetProperty("request").GetRawText());
        Assert.Equal(
            """{"subtype":"get_usage","skip_behaviors":true}""",
            requests[1].RootElement.GetProperty("request").GetRawText());
        foreach (var request in requests)
        {
            request.Dispose();
        }
    }
}
