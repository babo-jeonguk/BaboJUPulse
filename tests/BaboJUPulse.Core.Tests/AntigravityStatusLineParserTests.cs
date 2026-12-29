using System.Text;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityStatusLineParserTests : AntigravityCaptureTestBase
{
    [Fact]
    public async Task MapsFractionalZeroAndDynamicBucketsWithoutInferringNames()
    {
        const string quota = """
            {
              "gemini-weekly": { "remaining_fraction": 0.9378, "reset_time": "2026-07-06T07:50:32Z" },
              "custom-zero": { "remaining_fraction": 0 },
              "disabled-bucket": { "remaining_fraction": 0.5, "disabled": true },
              "amount-only": { "remaining_amount": 42 }
            }
            """;

        var result = await ParseAsync(StatusLine(quota: quota));

        Assert.Equal(AntigravityParseOutcome.Success, result.Outcome);
        var payload = Assert.IsType<AntigravityStatusLinePayload>(result.Payload);
        Assert.Equal(DefaultEmail, payload.Email);
        Assert.Equal("Pro", payload.PlanTier);
        Assert.Equal("1.4.5", payload.CliVersion);
        Assert.Equal(DefaultConversation, payload.ConversationId);
        Assert.Equal(2, payload.Buckets.Count);
        Assert.Equal("custom-zero", payload.Buckets[0].Id);
        Assert.Equal(0m, payload.Buckets[0].RemainingFraction);
        Assert.Equal("gemini-weekly", payload.Buckets[1].Id);
        Assert.Equal(0.9378m, payload.Buckets[1].RemainingFraction);
        Assert.Equal(
            DateTimeOffset.Parse("2026-07-06T07:50:32Z", System.Globalization.CultureInfo.InvariantCulture),
            payload.Buckets[1].ResetsAt);
    }

    [Fact]
    public async Task AbsentNullAndEmptyQuotaAreValidNoWindowReceipts()
    {
        foreach (var json in new[]
        {
            StatusLine(quota: "{}"),
            StatusLine(quota: "null"),
            """{"email":"developer@example.com"}""",
        })
        {
            var result = await ParseAsync(json);
            Assert.Equal(AntigravityParseOutcome.Success, result.Outcome);
            Assert.Empty(Assert.IsType<AntigravityStatusLinePayload>(result.Payload).Buckets);
        }
    }

    [Fact]
    public async Task MissingOrEmptyEmailIsIdentityUnavailableNotMalformedQuota()
    {
        foreach (var json in new[]
        {
            StatusLine(email: null, quota: FractionalQuota),
            StatusLine(email: string.Empty, quota: FractionalQuota),
            StatusLine(email: "   ", quota: FractionalQuota),
        })
        {
            var result = await ParseAsync(json);
            Assert.Equal(AntigravityParseOutcome.IdentityUnavailable, result.Outcome);
            Assert.Null(result.Payload);
        }
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("not-json")]
    [InlineData("""{"email":12,"quota":{}}""")]
    [InlineData("""{"email":"developer@example.com","email":"other@example.com","quota":{}}""")]
    [InlineData("""{"email":"developer@example.com","quota":[]}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"a":{"remaining_fraction":-0.1}}}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"a":{"remaining_fraction":1.1}}}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"a":{"remaining_fraction":"0.5"}}}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"a":{"remaining_fraction":0.5,"remaining_amount":1}}}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"a":{"remaining_amount":"many"}}}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"a":{"remaining_fraction":0.5,"disabled":"no"}}}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"a":12}}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"a":{"remaining_fraction":0.5,"remaining_fraction":0.6}}}""")]
    [InlineData("""{"email":"developer@example.com","quota":{"":{"remaining_fraction":0.5}}}""")]
    public async Task MalformedInputFailsClosed(string json)
    {
        var result = await ParseAsync(json);
        Assert.Equal(AntigravityParseOutcome.Malformed, result.Outcome);
        Assert.Null(result.Payload);
    }

    [Fact]
    public async Task InvalidRawUtf8FailsClosedInConsumedIgnoredAndPropertyNameContent()
    {
        byte[][] cases =
        [
            [.. Encoding.UTF8.GetBytes("{\"email\":\"dev"), 0xFF, .. Encoding.UTF8.GetBytes("@example.com\",\"quota\":{}}")],
            [.. Encoding.UTF8.GetBytes("{\"email\":\"developer@example.com\",\"quota\":{},\""), 0xFF, .. Encoding.UTF8.GetBytes("\":1}")],
            [.. Encoding.UTF8.GetBytes("{\"email\":\"developer@example.com\",\"quota\":{},\"ignored\":{\"nested\":\""), 0xE2, 0x82, .. Encoding.UTF8.GetBytes("\"}}")],
            [.. Encoding.UTF8.GetBytes("{\"email\":\"developer@example.com\",\"quota\":{},\"ignored\":{\"nested"), 0xFF, .. Encoding.UTF8.GetBytes("\":1}}")],
        ];

        foreach (var utf8 in cases)
        {
            var result = await ParseBytesAsync(utf8);
            Assert.Equal(AntigravityParseOutcome.Malformed, result.Outcome);
            Assert.Null(result.Payload);
        }
    }

    [Fact]
    public async Task MalformedEscapedUnicodeFailsClosedInConsumedIgnoredAndPropertyNameContent()
    {
        var cases = new[]
        {
            """{"email":"\uD800","quota":{}}""",
            """{"email":"developer@example.com","\uD800":1,"quota":{}}""",
            """{"email":"developer@example.com","quota":{},"ignored":"\uD800"}""",
            """{"email":"\uDC00","quota":{}}""",
        };

        foreach (var json in cases)
        {
            var result = await ParseAsync(json);
            Assert.Equal(AntigravityParseOutcome.Malformed, result.Outcome);
            Assert.Null(result.Payload);
        }
    }

    [Fact]
    public async Task BomRemainsMalformed()
    {
        var result = await ParseBytesAsync(
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(StatusLine(quota: FractionalQuota))]);

        Assert.Equal(AntigravityParseOutcome.Malformed, result.Outcome);
        Assert.Null(result.Payload);
    }

    [Fact]
    public async Task ValidMultibyteUtf8PreservesNonAsciiContent()
    {
        var result = await ParseAsync(StatusLine(
            planTier: "플랜 A",
            conversationId: "대화-1",
            quota: """{"버킷-가":{"remaining_fraction":0.25}}"""));

        Assert.Equal(AntigravityParseOutcome.Success, result.Outcome);
        var payload = Assert.IsType<AntigravityStatusLinePayload>(result.Payload);
        Assert.Equal("플랜 A", payload.PlanTier);
        Assert.Equal("대화-1", payload.ConversationId);
        Assert.Equal("버킷-가", Assert.Single(payload.Buckets).Id);
    }

    [Fact]
    public async Task InvalidResetIsOmittedAndCountdownIsNeverUsed()
    {
        var result = await ParseAsync(StatusLine(
            quota: """{"a":{"remaining_fraction":0.5,"reset_time":"later","reset_in_seconds":3600}}"""));

        Assert.Equal(AntigravityParseOutcome.Success, result.Outcome);
        var bucket = Assert.Single(Assert.IsType<AntigravityStatusLinePayload>(result.Payload).Buckets);
        Assert.Null(bucket.ResetsAt);

        var offsetless = await ParseAsync(StatusLine(
            quota: """{"a":{"remaining_fraction":0.5,"reset_time":"2026-07-06T07:50:32"}}"""));
        Assert.Null(Assert.Single(
            Assert.IsType<AntigravityStatusLinePayload>(offsetless.Payload).Buckets).ResetsAt);
    }

    [Fact]
    public async Task UnsafePlanAndVersionTextIsDroppedWithoutDiscardingQuota()
    {
        var result = await ParseAsync(StatusLine(
            planTier: new string('P', 65),
            version: "1.4.5 secret/path"));

        Assert.Equal(AntigravityParseOutcome.Success, result.Outcome);
        var payload = Assert.IsType<AntigravityStatusLinePayload>(result.Payload);
        Assert.Null(payload.PlanTier);
        Assert.Null(payload.CliVersion);
    }

    [Fact]
    public async Task ConversationIdentifierFallsBackToSessionAndEmptyIsAbsent()
    {
        var sessionOnly = await ParseAsync(StatusLine(conversationId: null, sessionId: "session-b"));
        Assert.Equal(
            "session-b",
            Assert.IsType<AntigravityStatusLinePayload>(sessionOnly.Payload).ConversationId);

        var empty = await ParseAsync(StatusLine(conversationId: string.Empty, sessionId: string.Empty));
        Assert.Null(Assert.IsType<AntigravityStatusLinePayload>(empty.Payload).ConversationId);
    }

    [Fact]
    public async Task OversizedStdinIsRejectedBeforeParsing()
    {
        using var input = new MemoryStream(new byte[PassiveCapturePaths.MaximumFileBytes + 1]);
        var result = await AntigravityStatusLineParser.ReadAsync(input, CancellationToken.None);
        Assert.Equal(AntigravityParseOutcome.Malformed, result.Outcome);
    }

    [Fact]
    public async Task TooManyBucketsFailsClosed()
    {
        var buckets = string.Join(
            ",",
            Enumerable.Range(0, AntigravityStatusLineParser.MaximumBuckets + 1)
                .Select(index => $"\"bucket-{index}\":{{\"remaining_fraction\":0.5}}"));
        var result = await ParseAsync(StatusLine(quota: "{" + buckets + "}"));
        Assert.Equal(AntigravityParseOutcome.Malformed, result.Outcome);
    }

    private static async Task<AntigravityParseResult> ParseBytesAsync(byte[] utf8)
    {
        using var input = new MemoryStream(utf8);
        return await AntigravityStatusLineParser.ReadAsync(input, CancellationToken.None);
    }
}
