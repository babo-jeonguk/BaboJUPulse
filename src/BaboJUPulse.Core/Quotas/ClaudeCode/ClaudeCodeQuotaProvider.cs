namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Deep Claude Code adapter behind the shared quota port. It verifies the local capture
/// generation and context marker, maps only the two documented subscription windows,
/// and labels the value time as a local content receipt rather than a backend sample.
/// </summary>
public sealed class ClaudeCodeQuotaProvider : IQuotaProvider
{
    private const string BindingDomain = "claude-code.local-capture";

    private readonly ClaudeCodeCaptureStore _store;
    private readonly Guid _generation;
    private readonly Guid _contextMarker;
    private readonly IQuotaBindingVerifier? _bindingVerifier;

    internal ClaudeCodeQuotaProvider(
        ClaudeCodeCaptureStore store,
        Guid generation,
        Guid contextMarker,
        IQuotaBindingVerifier? bindingVerifier)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _generation = generation;
        _contextMarker = contextMarker;
        _bindingVerifier = bindingVerifier;
    }

    public static ProviderId ClaudeCodeProviderId { get; } = new("claude-code");

    public ProviderId ProviderId => ClaudeCodeProviderId;

    public Task<QuotaReadResult> ReadQuotaAsync(
        QuotaAccount account,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        cancellationToken.ThrowIfCancellationRequested();

        if (ValidateAccount(account) is { } invalid)
        {
            return Task.FromResult(invalid);
        }

        var read = _store.Read(_generation, _contextMarker);
        if (read.Failure is { } failure)
        {
            return Task.FromResult(Failure(failure));
        }

        if (read.Snapshot is not { } snapshot)
        {
            return Task.FromResult(Failure(QuotaFailureKind.NotAvailable));
        }

        return Task.FromResult(HasValidBinding(snapshot)
            ? QuotaReadResult.Success(CreateObservation(account, snapshot))
            : Failure(QuotaFailureKind.AccountMismatch));
    }

    private QuotaReadResult? ValidateAccount(QuotaAccount account)
    {
        if (account.ProviderId != ProviderId ||
            account.AuthorizationKind != QuotaAuthorizationKind.LocalCapture)
        {
            return Failure(QuotaFailureKind.Unsupported);
        }

        return _bindingVerifier is null
            ? Failure(QuotaFailureKind.AccountMismatch)
            : null;
    }

    private bool HasValidBinding(ClaudeCodeCaptureSnapshot snapshot)
    {
        if (_bindingVerifier is null)
        {
            return false;
        }

        var material = QuotaBindingMaterial.FromStableParts(
            BindingDomain,
            snapshot.Generation.ToString("D"),
            snapshot.ContextMarker.ToString("D"));
        return _bindingVerifier.Matches(material);
    }

    private static QuotaObservation CreateObservation(
        QuotaAccount account,
        ClaudeCodeCaptureSnapshot snapshot) =>
        QuotaObservation.WithLocalContentReceipt(
            account,
            new QuotaSource("Claude Code status line", snapshot.CliVersion, QuotaDeliveryMode.Passive),
            snapshot.ContentReceivedAt,
            snapshot.LastReceivedAt,
            MapWindows(snapshot));

    private static QuotaReadResult Failure(QuotaFailureKind kind) =>
        QuotaReadResult.Failed(new QuotaReadFailure(kind));

    private static List<QuotaWindow> MapWindows(ClaudeCodeCaptureSnapshot snapshot)
    {
        var windows = new List<QuotaWindow>(2);
        AddWindow(
            windows,
            snapshot.FiveHour,
            "claude-code:five_hour",
            "5-hour",
            TimeSpan.FromHours(5));
        AddWindow(
            windows,
            snapshot.SevenDay,
            "claude-code:seven_day",
            "Weekly",
            TimeSpan.FromDays(7));
        return windows;
    }

    private static void AddWindow(
        List<QuotaWindow> windows,
        ClaudeCodeWindowSnapshot? snapshot,
        string key,
        string label,
        TimeSpan duration)
    {
        if (snapshot is null)
        {
            return;
        }

        windows.Add(new QuotaWindow(
            key,
            label,
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            snapshot.UsedPercentage,
            unit: null,
            TryMapReset(snapshot.ResetsAtEpochSeconds),
            duration));
    }

    private static DateTimeOffset? TryMapReset(long? resetsAtEpochSeconds)
    {
        if (resetsAtEpochSeconds is not { } seconds)
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
