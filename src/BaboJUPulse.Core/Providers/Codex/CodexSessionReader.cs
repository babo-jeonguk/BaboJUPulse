using System.Text.Json.Nodes;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Codex;

internal sealed record CodexRawObservation(
    CodexSessionInfo Session,
    CodexAccountInfo Account,
    CodexMappedLimits Limits,
    DateTimeOffset AcquiredAt);

/// <summary>
/// Owns one bounded Codex app-server session: handshake, allowlisted reads, identity
/// checks, and the disposal of the owned child. It returns provider-private data that
/// only the Codex adapter maps into the shared contract.
/// </summary>
internal sealed class CodexSessionReader
{
    private readonly CodexProviderOptions _options;
    private readonly TimeProvider _timeProvider;

    internal CodexSessionReader(CodexProviderOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
    }

    internal async Task<CodexRawObservation> ReadAsync(
        bool excludeResetCreditDetails,
        CancellationToken cancellationToken)
    {
        await using var process = CodexAppServerProcess.Start(_options);
        var client = new CodexProtocolClient(process, _options.MaximumMessageChars);
        var session = await InitializeAsync(client, cancellationToken).ConfigureAwait(false);

        var firstAccount = await ReadAccountAsync(client, cancellationToken).ConfigureAwait(false);
        EnsureChatGptSubscription(firstAccount);

        var limits = await ReadLimitsAsync(
            client,
            firstAccount.PlanType,
            excludeResetCreditDetails,
            cancellationToken).ConfigureAwait(false);

        await CheckIdentityAsync(client, firstAccount, cancellationToken).ConfigureAwait(false);
        return new CodexRawObservation(session, firstAccount, limits, _timeProvider.GetUtcNow());
    }

    private static async Task<CodexSessionInfo> InitializeAsync(
        CodexProtocolClient client,
        CancellationToken cancellationToken)
    {
        var initialize = new JsonObject
        {
            ["clientInfo"] = new JsonObject
            {
                ["name"] = "BaboJUPulse",
                ["version"] = "0.1.0",
            },
        };
        var result = await client.RequestAsync("initialize", initialize, cancellationToken).ConfigureAwait(false);
        var session = CodexResponseMapper.ReadInitialization(result);
        if (!string.Equals(session.PlatformOs, "windows", StringComparison.OrdinalIgnoreCase))
        {
            throw new CodexProtocolException(
                QuotaFailureKind.Unsupported,
                "The Codex app-server is not running on Windows.");
        }

        await client.SendNotificationAsync("initialized", cancellationToken).ConfigureAwait(false);
        return session;
    }

    private static async Task<CodexMappedLimits> ReadLimitsAsync(
        CodexProtocolClient client,
        string? accountPlan,
        bool excludeResetCreditDetails,
        CancellationToken cancellationToken)
    {
        var parameters = excludeResetCreditDetails
            ? new JsonObject { ["excludeResetCreditDetails"] = true }
            : null;
        var result = await client
            .RequestAsync("account/rateLimits/read", parameters, cancellationToken)
            .ConfigureAwait(false);
        var limits = CodexResponseMapper.ReadRateLimits(result, accountPlan);
        if (string.IsNullOrWhiteSpace(limits.AccountId))
        {
            throw new CodexProtocolException(
                QuotaFailureKind.AccountMismatch,
                "The Codex rate-limit response had no subscription identity.");
        }

        return limits;
    }

    private static async Task CheckIdentityAsync(
        CodexProtocolClient client,
        CodexAccountInfo first,
        CancellationToken cancellationToken)
    {
        var second = await ReadAccountAsync(client, cancellationToken).ConfigureAwait(false);
        EnsureChatGptSubscription(second);
        if (!string.Equals(first.UserId, second.UserId, StringComparison.Ordinal) ||
            !string.Equals(first.AccountType, second.AccountType, StringComparison.Ordinal) ||
            !string.Equals(first.WorkspaceName, second.WorkspaceName, StringComparison.Ordinal) ||
            client.AccountChanged)
        {
            throw new CodexProtocolException(
                QuotaFailureKind.AccountMismatch,
                "The active Codex identity changed during the quota read.");
        }
    }

    private static async Task<CodexAccountInfo> ReadAccountAsync(
        CodexProtocolClient client,
        CancellationToken cancellationToken)
    {
        var parameters = new JsonObject { ["refreshToken"] = false };
        var result = await client.RequestAsync("account/read", parameters, cancellationToken).ConfigureAwait(false);
        return CodexResponseMapper.ReadAccount(result);
    }

    private static void EnsureChatGptSubscription(CodexAccountInfo account)
    {
        if (!account.HasAccount)
        {
            throw new CodexProtocolException(
                QuotaFailureKind.AuthRequired,
                "No Codex account is signed in.");
        }

        if (!string.Equals(account.AccountType, "chatgpt", StringComparison.Ordinal))
        {
            throw new CodexProtocolException(
                QuotaFailureKind.Unsupported,
                "The Codex login is not a ChatGPT subscription.");
        }

        if (string.IsNullOrWhiteSpace(account.UserId))
        {
            throw new CodexProtocolException(
                QuotaFailureKind.AccountMismatch,
                "The Codex account had no user identity.");
        }
    }
}
