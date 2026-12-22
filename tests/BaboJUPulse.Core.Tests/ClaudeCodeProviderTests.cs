using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeProviderTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ReadsDocumentedWindowsAndZeroAsValidValues()
    {
        using var context = await ClaudeCodeProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""
            {"session_id":"session-a","version":"2.1.312","rate_limits":{
              "five_hour":{"used_percentage":12.5,"resets_at":1893456000},
              "seven_day":{"used_percentage":0}
            }}
            """);

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Configuration.CreateQuotaAccount(),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Observation);
        Assert.Equal(2, result.Observation.Windows.Count);
        Assert.Equal(12.5m, result.Observation.Windows[0].Value);
        Assert.Equal(0m, result.Observation.Windows[1].Value);
        Assert.Equal(QuotaObservationTimeBasis.LocalContentReceipt, result.Observation.TimeBasis);
        Assert.Equal(QuotaDeliveryMode.Passive, result.Observation.Source.DeliveryMode);
        Assert.Equal(Start, result.Observation.ObservedAt);
        Assert.Equal(Start, result.Observation.AcquiredAt);
    }

    [Fact]
    public async Task ValidReceiptWithNoWindowsIsSuccessNotAuthFailureOrZero()
    {
        using var context = await ClaudeCodeProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""{"session_id":"session-a","version":"2.1.312"}""");

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Configuration.CreateQuotaAccount(),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Observation?.Windows ?? []);
    }

    [Fact]
    public async Task MissingSnapshotIsNonSuspendingNotAvailable()
    {
        using var context = await ClaudeCodeProviderTestFactory.CreateAsync(Start);

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Configuration.CreateQuotaAccount(),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(QuotaFailureKind.NotAvailable, result.Failure?.Kind);
    }

    [Fact]
    public async Task MissingMarkerIsMalformedInsteadOfNoData()
    {
        using var context = await ClaudeCodeProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":25}}}""");
        var paths = ClaudeCodeCapturePaths.Create(context.Root, context.Generation);
        File.Delete(paths.MarkerPath);

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Configuration.CreateQuotaAccount(),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(QuotaFailureKind.Malformed, result.Failure?.Kind);
    }

    [Fact]
    public async Task WrongGenerationSnapshotIsAnAccountMismatch()
    {
        using var context = await ClaudeCodeProviderTestFactory.CreateAsync(Start);
        using var other = await ClaudeCodeProviderTestFactory.CreateAsync(Start);
        await other.WriteAsync("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":50}}}""");
        context.CopySnapshotFrom(other);

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Configuration.CreateQuotaAccount(),
            CancellationToken.None);

        Assert.Equal(QuotaFailureKind.AccountMismatch, result.Failure?.Kind);
    }

    [Fact]
    public async Task ChangedBindingKeyIsAnAccountMismatch()
    {
        using var context = await ClaudeCodeProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":50}}}""");

        var result = await context.CreateProvider(
            RandomNumberGenerator.GetBytes(32)).ReadQuotaAsync(
                context.Configuration.CreateQuotaAccount(),
                CancellationToken.None);

        Assert.Equal(QuotaFailureKind.AccountMismatch, result.Failure?.Kind);
    }

    [Fact]
    public async Task UnsupportedAndMalformedSnapshotsFailClosed()
    {
        using var context = await ClaudeCodeProviderTestFactory.CreateAsync(Start);
        context.WriteRawSnapshot("""{"version":99}""");
        var unsupported = await context.CreateProvider().ReadQuotaAsync(
            context.Configuration.CreateQuotaAccount(),
            CancellationToken.None);
        Assert.Equal(QuotaFailureKind.Unsupported, unsupported.Failure?.Kind);

        context.WriteRawSnapshot("""{"version":1""");
        var malformed = await context.CreateProvider().ReadQuotaAsync(
            context.Configuration.CreateQuotaAccount(),
            CancellationToken.None);
        Assert.Equal(QuotaFailureKind.Malformed, malformed.Failure?.Kind);
    }

    [Fact]
    public async Task ConflictingValuesAreUnavailableInsteadOfFresh()
    {
        using var context = await ClaudeCodeProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":10}}}""");
        context.Time.Advance(TimeSpan.FromSeconds(1));
        await context.WriteAsync("""{"session_id":"session-b","rate_limits":{"five_hour":{"used_percentage":11}}}""");

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Configuration.CreateQuotaAccount(),
            CancellationToken.None);

        Assert.Equal(QuotaFailureKind.Conflict, result.Failure?.Kind);
    }
}
