using System.Diagnostics;
using System.Net;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// The Console cases of Paseo's OpenCode Go usage tests, against our transport.
/// </summary>
public sealed class OpenCodeGoConsoleReadTests
{
    private const string FiveHour =
        """
        "fiveHour":{"limitMicroCents":"1200000000","usedMicroCents":"30000000","resetsAt":"2026-11-21T15:00:00.000Z"}
        """;

    [Fact]
    public async Task ConsoleMetersKeepTheExactPercentage()
    {
        var status = Status(
            "go",
            FiveHour,
            """
            "week":{"limitMicroCents":300,"usedMicroCents":0,"resetsAt":"2026-11-23T00:00:00.000Z"}
            """,
            """
            "month":{"limitMicroCents":"100","usedMicroCents":"250","resetsAt":"2026-12-01T00:00:00.000Z"}
            """);

        var (windows, requests) = await ReadAsync(HttpStatusCode.OK, status);

        Assert.Equal(OpenCodeGoHttpTestSupport.ConsoleRequest, requests);
        Assert.Equal(
            [("rolling", "5-hour", 2.5m), ("weekly", "Weekly", 0m), ("monthly", "Monthly", 100m)],
            windows.Select(window => (window.Key, window.Label ?? string.Empty, window.Value)));
        Assert.All(windows, window => Assert.Equal(QuotaWindowDirection.Consumed, window.Direction));
        Assert.Equal("2026-11-21T15:00:00Z", $"{windows[0].ResetsAt?.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}");
        Assert.Equal(5d, windows[0].Duration?.TotalHours);
        Assert.Null(windows[2].Duration);
    }

    [Theory]
    [InlineData("""{"limitMicroCents":"0","usedMicroCents":"0","resetsAt":"2026-11-23T00:00:00.000Z"}""")]
    [InlineData("""{"limitMicroCents":"10","usedMicroCents":"-1","resetsAt":"2026-11-23T00:00:00.000Z"}""")]
    [InlineData("""{"limitMicroCents":"10","usedMicroCents":"1"}""")]
    [InlineData("""{"limitMicroCents":"many","usedMicroCents":"1","resetsAt":"2026-11-23T00:00:00.000Z"}""")]
    [InlineData("""{"limitMicroCents":"10","usedMicroCents":"1","resetsAt":"2026-11-23"}""")]
    [InlineData("""{"limitMicroCents":"10","usedMicroCents":"1","resetsAt":"2026-11-23T00:00Z"}""")]
    [InlineData("""{"limitMicroCents":"10","usedMicroCents":"1","resetsAt":"2026-02-30T00:00:00Z"}""")]
    [InlineData("""{"limitMicroCents":"10","usedMicroCents":"1","resetsAt":"\ud800"}""")]
    [InlineData("null")]
    public async Task UnreadableConsoleMeterIsLeftOut(string week)
    {
        var (windows, requests) = await ReadAsync(
            HttpStatusCode.OK,
            Status("go-plus", FiveHour, $"\"week\":{week}"));

        Assert.Equal(OpenCodeGoHttpTestSupport.ConsoleRequest, requests);
        Assert.Equal("rolling", Assert.Single(windows).Key);
    }

    [Theory]
    [InlineData("2026-11-23T00:00:00Z")]
    [InlineData("2026-11-23T00:00:00.123456789Z")]
    public async Task EveryIsoResetTimeKeepsTheMeter(string resetsAt)
    {
        var (windows, requests) = await ReadAsync(
            HttpStatusCode.OK,
            Status("go", $$"""
                "week":{"limitMicroCents":200,"usedMicroCents":5,"resetsAt":"{{resetsAt}}"}
                """));

        Assert.Equal(OpenCodeGoHttpTestSupport.ConsoleRequest, requests);
        var window = Assert.Single(windows);
        Assert.Equal(2.5m, window.Value);
        Assert.Equal("2026-11-23T00:00:00Z", $"{window.ResetsAt?.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, """{"product":"zen","access":{"meters":{}}}""")]
    [InlineData(HttpStatusCode.OK, """{"product":"\ud800","access":{"meters":{}}}""")]
    [InlineData(HttpStatusCode.OK, """{"product":"go","access":null}""")]
    [InlineData(HttpStatusCode.OK, """{"product":"go","access":{"meters":{}}}""")]
    public async Task AnyConsoleFailureFallsThroughToTheUsageEndpoint(HttpStatusCode code, string status)
    {
        var (windows, requests) = await ReadAsync(code, status);

        Assert.Equal(
            OpenCodeGoHttpTestSupport.ConsoleRequest + OpenCodeGoHttpTestSupport.UsageRequest,
            requests);
        Assert.Equal([30m, 100m, 50m], windows.Select(window => window.Value));
    }

    [Fact]
    public async Task ConsoleNetworkFailureFallsThroughToTheUsageEndpoint()
    {
        using var handler = OpenCodeGoHttpTestSupport.CreateConsoleHandler(
            () => throw new HttpRequestException("offline"));

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_console_offline"),
            handler);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task SilentConsoleFallsThroughToTheUsageEndpointAfterItsLimit()
    {
        var started = Stopwatch.StartNew();
        using var handler = new DelegatingHttpHandler(async (request, cancellationToken) =>
        {
            if (request.RequestUri == OpenCodeGoProviderOptions.ConsoleStatusEndpoint)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return OpenCodeGoHttpTestSupport.JsonResponse(OpenCodeGoTestSupport.ValidUsageJson);
        });

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_console_silent"),
            handler,
            new OpenCodeGoProviderOptions());

        Assert.True(result.IsSuccess);
        Assert.InRange(started.Elapsed.TotalSeconds, 0d, 20d);
        Assert.Equal(2, handler.Calls);
    }

    private static string Status(string product, params string[] meters) =>
        $$"""{"product":"{{product}}","access":{"meters":{""" + string.Join(',', meters) + "}}}";

    private static async Task<(IReadOnlyList<QuotaWindow> Windows, string Requests)> ReadAsync(
        HttpStatusCode code,
        string status)
    {
        using var handler = OpenCodeGoHttpTestSupport.CreateConsoleHandler(
            () => OpenCodeGoHttpTestSupport.JsonResponse(status, code));

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_console"),
            handler);

        return (result.Observation?.Windows ?? [], handler.Requests);
    }
}
