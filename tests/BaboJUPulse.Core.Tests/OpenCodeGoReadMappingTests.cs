using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class OpenCodeGoReadMappingTests
{
    [Fact]
    public async Task ValidReadMapsAllThreeConsumedWindows()
    {
        var result = await ReadAsync(OpenCodeGoTestSupport.ValidUsageJson);

        Assert.True(result.IsSuccess);
        var observation = result.Observation;
        Assert.NotNull(observation);
        Assert.Equal(3, observation.Windows.Count);
        Assert.Equal(30m, observation.Windows.Single(window => window.Key == "rolling").Value);
        Assert.Equal(TimeSpan.FromHours(5), observation.Windows.Single(window => window.Key == "rolling").Duration);
        Assert.Equal(TimeSpan.FromDays(7), observation.Windows.Single(window => window.Key == "weekly").Duration);
        Assert.Null(observation.Windows.Single(window => window.Key == "monthly").Duration);
        Assert.Null(observation.BankedResets);
        Assert.Null(observation.PlanLabel);
        Assert.Equal(observation.ObservedAt, observation.AcquiredAt);
        Assert.Equal("OpenCode Go usage", observation.Source.InterfaceName);
    }

    [Fact]
    public async Task MissingMeterIsUnavailableWhileZeroIsValid()
    {
        var result = await ReadAsync("""{"usage":{"rolling":{"status":"ok","percent":0,"resetsAt":null}}}""");

        Assert.True(result.IsSuccess);
        var window = Assert.Single(result.Observation?.Windows ?? Array.Empty<QuotaWindow>());
        Assert.Equal("rolling", window.Key);
        Assert.Equal(0m, window.Value);
        Assert.Null(window.ResetsAt);
    }

    [Fact]
    public async Task InvalidResetTimeKeepsTheOtherwiseValidMeter()
    {
        var result = await ReadAsync("""{"usage":{"weekly":{"percent":12,"resetsAt":"not-a-time"}}}""");

        Assert.True(result.IsSuccess);
        var window = Assert.Single(result.Observation?.Windows ?? Array.Empty<QuotaWindow>());
        Assert.Equal(12m, window.Value);
        Assert.Null(window.ResetsAt);
    }

    [Theory]
    [InlineData("""{"usage":{}}""")]
    [InlineData("""{"usage":{"rolling":{"percent":101}}}""")]
    [InlineData("""{"usage":{"rolling":{"percent":-1}}}""")]
    [InlineData("""{"usage":{"rolling":{"percent":12.5}}}""")]
    [InlineData("""{"usage":{"rolling":null}}""")]
    [InlineData("""{"notUsage":{}}""")]
    [InlineData("not-json")]
    public async Task MissingOrMalformedMetersFailClosed(string json)
    {
        var result = await ReadAsync(json);

        Assert.Equal(QuotaFailureKind.Malformed, result.Failure?.Kind);
    }

    private static async Task<QuotaReadResult> ReadAsync(string json)
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.JsonResponse(json)));
        return await OpenCodeGoTestSupport.ReadAsync(OpenCodeGoTestSupport.Key("oc_sk_mapping"), handler);
    }
}
