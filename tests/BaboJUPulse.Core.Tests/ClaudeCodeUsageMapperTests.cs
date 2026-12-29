using System.Text.Json;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// The full-read cases of TasteCode's limits.test.ts (Apache-2.0) at 4d0479b; see
/// THIRD_PARTY_NOTICES.md.
/// </summary>
public sealed class ClaudeCodeUsageMapperTests
{
    [Fact]
    public void MapsEveryReportedWindowAndResetTime()
    {
        AssertWindows(
            """
            {"rate_limits_available":true,"rate_limits":{
              "five_hour":{"utilization":42.5,"resets_at":"2026-08-22T10:00:00Z"},
              "seven_day":{"utilization":80,"resets_at":"2026-08-25T00:00:00Z"},
              "seven_day_sonnet":{"utilization":0,"resets_at":null},
              "seven_day_opus":null,
              "seven_day_oauth_apps":{"utilization":null,"resets_at":null},
              "model_scoped":[{"display_name":"fable","utilization":55,"resets_at":"2026-08-26T00:00:00Z"}],
              "extra_usage":{"is_enabled":true,"utilization":12}}}
            """,
            Window("five_hour", "Session", 42.5m, "2026-08-22T10:00:00Z", 300),
            Window("seven_day", "Weekly", 80m, "2026-08-25T00:00:00Z", 10_080),
            Window("seven_day_sonnet", "Sonnet weekly", 0m, null, 10_080),
            Window("model:fable", "Fable weekly", 55m, "2026-08-26T00:00:00Z", 10_080),
            Window("extra_usage", "Extra usage", 12m, null, null));
    }

    [Fact]
    public void MapsTheShapeClaudeCodeReports()
    {
        AssertWindows(
            """
            {"rate_limits_available":true,"subscription_type":"max","rate_limits":{
              "five_hour":{"utilization":49,"resets_at":"2026-10-17T01:09:59.645762+00:00","used_dollars":null,"limit_dollars":null,"remaining_dollars":null,"locked_reason":null},
              "seven_day":null,"seven_day_oauth_apps":null,"seven_day_opus":null,"seven_day_sonnet":null,"seven_day_cowork":null,
              "extra_usage":{"is_enabled":false,"utilization":null},
              "limits":[{"kind":"session","group":"session","percent":49,"is_active":true},{"kind":"weekly_scoped","group":"weekly","percent":0,"is_active":false}],
              "model_scoped":[{"display_name":"Fable","utilization":0,"resets_at":"2026-10-23T06:00:00+00:00"}]}}
            """,
            Window("five_hour", "Session", 49m, "2026-10-17T01:09:59.645762+00:00", 300),
            Window("model:fable", "Fable weekly", 0m, "2026-10-23T06:00:00+00:00", 10_080));
    }

    [Fact]
    public void ClampsPercentagesAndDropsRepeatedAndUnnamedModels()
    {
        AssertWindows(
            """
            {"rate_limits_available":true,"rate_limits":{
              "seven_day_sonnet":{"utilization":130,"resets_at":null},
              "model_scoped":[
                {"display_name":"Sonnet","utilization":20,"resets_at":null},
                {"display_name":" ","utilization":30,"resets_at":null}]}}
            """,
            Window("seven_day_sonnet", "Sonnet weekly", 100m, null, 10_080));
    }

    [Fact]
    public void AModelKeyIsLowercasedBeforeOtherCharactersAreReplaced()
    {
        AssertWindows(
            """
            {"rate_limits_available":true,"rate_limits":{
              "model_scoped":[{"display_name":"\u212A2","utilization":20,"resets_at":null}]}}
            """,
            Window("model:k2", "\u212A2 weekly", 20m, null, 10_080));
    }

    [Fact]
    public void ASignInWithoutPlanLimitsIsNotAFailedRead()
    {
        AssertFailure(
            QuotaFailureKind.NoSubscriptionQuota,
            """{"rate_limits_available":false,"rate_limits":null}""");
    }

    [Fact]
    public void AvailableLimitsThatCameBackEmptyAreAFailedRead()
    {
        AssertFailure(
            QuotaFailureKind.Transient,
            """{"rate_limits_available":true,"rate_limits":null}""");
    }

    [Theory]
    [InlineData("""{"rate_limits_available":true,"rate_limits":"changed"}""")]
    [InlineData("""{"rate_limits_available":true}""")]
    [InlineData("""{"rate_limits":{}}""")]
    [InlineData("""{"rate_limits_available":true,"rate_limits":{"five_hour":{"utilization":20,"resets_at":"not-a-date"}}}""")]
    [InlineData("""{"rate_limits_available":true,"rate_limits":{"five_hour":{"utilization":20,"resets_at":"12:34"}}}""")]
    [InlineData("""{"rate_limits_available":true,"rate_limits":{"five_hour":{"utilization":"20","resets_at":null}}}""")]
    [InlineData("""{"rate_limits_available":true,"rate_limits":{"five_hour":{"percent":20,"resets_at":null}}}""")]
    [InlineData("""{"rate_limits_available":true,"rate_limits":{"model_scoped":{}}}""")]
    [InlineData("""{"rate_limits_available":true,"rate_limits":{"extra_usage":{"utilization":1}}}""")]
    [InlineData("[]")]
    public void AChangedShapeIsMalformed(string usage)
    {
        AssertFailure(QuotaFailureKind.Malformed, usage);
    }

    private static void AssertWindows(string usage, params QuotaWindow[] expected)
    {
        using var document = JsonDocument.Parse(usage);
        Assert.Equal(expected, ClaudeCodeUsageMapper.Map(document.RootElement));
    }

    private static void AssertFailure(QuotaFailureKind kind, string usage)
    {
        using var document = JsonDocument.Parse(usage);
        var exception = Assert.Throws<ClaudeCodeUsageException>(
            () => ClaudeCodeUsageMapper.Map(document.RootElement));
        Assert.Equal(kind, exception.Kind);
    }

    private static QuotaWindow Window(
        string id,
        string label,
        decimal used,
        string? resetsAt,
        int? minutes) =>
        new(
            $"claude-code:{id}",
            label,
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            used,
            unit: null,
            resetsAt is null
                ? null
                : DateTimeOffset.Parse(resetsAt, System.Globalization.CultureInfo.InvariantCulture),
            minutes is { } value ? TimeSpan.FromMinutes(value) : null);
}
