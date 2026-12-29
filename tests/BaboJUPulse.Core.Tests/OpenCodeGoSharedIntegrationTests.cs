using System.Net;
using System.Text;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class OpenCodeGoSharedIntegrationTests
{
    [Fact]
    public async Task RealCompositionEnrollsActivatesAndReadsThroughSharedWorkflows()
    {
        var result = await OpenCodeGoSharedIntegrationScenario.RunEnrollmentAsync();

        Assert.True(result.EnrollmentSucceeded);
        Assert.True(result.HasProviderSecretReference);
        Assert.Equal(2, result.ProtectedEntryCount);
        Assert.True(result.SecretAbsentFromJson);
        Assert.Equal("rolling", result.WindowKey);
        Assert.Equal(30m, result.WindowValue);
    }

    [Fact]
    public async Task DeletingTheProtectedSecretStopsActiveMonitoringBeforeARequest()
    {
        var result = await OpenCodeGoSharedIntegrationScenario.RunDeletedSecretWhileActiveAsync();

        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, result.Status);
        Assert.Equal(0, result.HandlerCallsAfterMutation);
    }

    [Fact]
    public async Task ReplacingTheProtectedSecretStopsActiveMonitoringBeforeARequest()
    {
        var result = await OpenCodeGoSharedIntegrationScenario.RunReplacedSecretWhileActiveAsync();

        Assert.Equal(QuotaRefreshStatus.AccountMismatch, result.Status);
        Assert.Equal(0, result.HandlerCallsAfterMutation);
    }

    [Fact]
    public async Task MissingProtectedSecretSettlesBeforeAProviderRequest()
    {
        var result = await OpenCodeGoSharedIntegrationScenario.RunMissingSecretAsync();

        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, result.Status);
        Assert.Equal(0, result.HandlerCallsAfterFailure);
    }

    [Fact]
    public async Task ChangedProtectedSecretSettlesBeforeAProviderRequest()
    {
        var result = await OpenCodeGoSharedIntegrationScenario.RunChangedSecretAsync();

        Assert.Equal(QuotaRefreshStatus.AccountMismatch, result.Status);
        Assert.Equal(0, result.HandlerCallsAfterFailure);
    }

    [Fact]
    public async Task HeaderInvalidKeyFailsAsMalformedWithoutSendingARequest()
    {
        var (kind, calls) = await FetchHeaderInvalidKeyAsync();

        Assert.Equal(QuotaFailureKind.Malformed, kind);
        Assert.Equal(0, calls);
    }

    private static async Task<(QuotaFailureKind? Kind, int Calls)> FetchHeaderInvalidKeyAsync()
    {
        using var handler = OpenCodeGoHttpTestSupport.CreateJsonHandler();
        using var transport = OpenCodeGoHttpTestSupport.CreateTransport(handler);
        var fetch = await transport.FetchAsync(
            Encoding.UTF8.GetBytes("oc_sk_bad\nkey_0123456789"),
            CancellationToken.None);
        return (fetch.Failure?.Kind, handler.Calls);
    }

    [Fact]
    public void ProductionHandlerDisablesRedirectsCookiesProxyAndDecompression()
    {
        using var handler = OpenCodeGoHttpTransport.CreateHandler(
            new OpenCodeGoProviderOptions());
        var sockets = Assert.IsType<SocketsHttpHandler>(handler);

        Assert.False(sockets.AllowAutoRedirect);
        Assert.False(sockets.UseCookies);
        Assert.False(sockets.UseProxy);
        Assert.Null(sockets.Proxy);
        Assert.Equal(DecompressionMethods.None, sockets.AutomaticDecompression);
        Assert.Equal(TimeSpan.FromSeconds(10), sockets.ConnectTimeout);
    }
}
