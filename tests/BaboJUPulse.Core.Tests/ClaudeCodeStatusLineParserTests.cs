using System.Text;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeStatusLineParserTests
{
    [Fact]
    public void MapsFractionalZeroAndOptionalResetsAndKeepsSessionOnlyInMemory()
    {
        const string json = """
            {
              "hook_event_name": "Status",
              "session_id": "private-session",
              "version": "2.1.312",
              "cwd": "/private/project",
              "rate_limits": {
                "five_hour": { "used_percentage": 12.5, "resets_at": 1893456000 },
                "seven_day": { "used_percentage": 0 },
                "spend_limit": { "used_percentage": 99 }
              },
              "context_window": { "used_percentage": 80 },
              "unknown": { "nested": true }
            }
            """;

        Assert.True(ClaudeCodeStatusLineParser.TryParse(Encoding.UTF8.GetBytes(json), out var payload));
        Assert.NotNull(payload);
        Assert.Equal(12.5m, payload.FiveHour?.UsedPercentage);
        Assert.Equal(1893456000, payload.FiveHour?.ResetsAtEpochSeconds);
        Assert.Equal(0m, payload.SevenDay?.UsedPercentage);
        Assert.Null(payload.SevenDay?.ResetsAtEpochSeconds);
        Assert.Equal("2.1.312", payload.CliVersion);
        Assert.Equal("private-session", payload.SessionId);
    }

    [Fact]
    public void AbsentRateLimitsAndAbsentWindowsAreValidEmptyContent()
    {
        Assert.True(ClaudeCodeStatusLineParser.TryParse(
            Encoding.UTF8.GetBytes("""{"session_id":"session-a","version":"2.1.312"}"""),
            out var noRateLimits));
        Assert.NotNull(noRateLimits);
        Assert.Null(noRateLimits.FiveHour);
        Assert.Null(noRateLimits.SevenDay);

        Assert.True(ClaudeCodeStatusLineParser.TryParse(
            Encoding.UTF8.GetBytes(
                """{"session_id":"session-a","rate_limits":{"seven_day":null}}"""),
            out var absentWindows));
        Assert.NotNull(absentWindows);
        Assert.Null(absentWindows.FiveHour);
        Assert.Null(absentWindows.SevenDay);
    }

    [Theory]
    [InlineData("""{"version":"2.1.312"}""")]
    [InlineData("""{"session_id":null,"version":"2.1.312"}""")]
    [InlineData("""{"session_id":12,"version":"2.1.312"}""")]
    [InlineData("""{"session_id":"","version":"2.1.312"}""")]
    public void MissingOrInvalidSessionIdFailsClosed(string json)
    {
        Assert.False(ClaudeCodeStatusLineParser.TryParse(Encoding.UTF8.GetBytes(json), out _));
    }

    [Theory]
    [InlineData("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":-1}}}""")]
    [InlineData("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":101}}}""")]
    [InlineData("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":"12"}}}""")]
    [InlineData("""{"session_id":"session-a","rate_limits":{"five_hour":{}}}""")]
    [InlineData("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":12},"five_hour":{"used_percentage":13}}}""")]
    [InlineData("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":12,"used_percentage":13}}}""")]
    [InlineData("[]")]
    [InlineData("not-json")]
    public void MalformedPercentageOrDuplicateKeyIsRejected(string json)
    {
        Assert.False(ClaudeCodeStatusLineParser.TryParse(Encoding.UTF8.GetBytes(json), out _));
    }

    [Fact]
    public void InvalidOptionalResetIsOmittedWithoutDiscardingTheWindow()
    {
        Assert.True(ClaudeCodeStatusLineParser.TryParse(
            Encoding.UTF8.GetBytes(
                """{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":10,"resets_at":"later"}}}"""),
            out var payload));

        Assert.NotNull(payload?.FiveHour);
        Assert.Equal(10m, payload.FiveHour.UsedPercentage);
        Assert.Null(payload.FiveHour.ResetsAtEpochSeconds);
    }

    [Fact]
    public void UnsafeVersionTextIsDropped()
    {
        Assert.True(ClaudeCodeStatusLineParser.TryParse(
            Encoding.UTF8.GetBytes(
                """{"session_id":"session-a","version":"2.1.312 secret/path","rate_limits":{}}"""),
            out var payload));
        Assert.Null(payload?.CliVersion);
    }

    [Fact]
    public async Task OversizedStdinIsRejectedBeforeWritingAnything()
    {
        using var input = new MemoryStream(new byte[ClaudeCodeCapturePaths.MaximumFileBytes + 1]);
        var payload = await ClaudeCodeStatusLineParser.ReadAsync(input, CancellationToken.None);
        Assert.Null(payload);
    }
}
