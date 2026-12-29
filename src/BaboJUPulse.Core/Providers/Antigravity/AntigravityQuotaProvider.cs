using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// Deep Antigravity adapter behind the shared quota port. It verifies the local capture
/// generation, context marker, and keyed email comparison marker, maps only documented
/// remaining fractions, and labels the value time as a local content receipt rather than
/// a backend sample. Bucket IDs are opaque and are never mapped to invented model groups
/// or durations.
/// </summary>
public sealed class AntigravityQuotaProvider : IQuotaProvider
{
    private const string BindingDomain = "antigravity.local-capture";

    private readonly AntigravityCaptureStore _store;
    private readonly Guid _generation;
    private readonly Guid _contextMarker;
    private readonly string _identityMarker;
    private readonly IQuotaBindingVerifier? _bindingVerifier;

    internal AntigravityQuotaProvider(
        AntigravityCaptureStore store,
        Guid generation,
        Guid contextMarker,
        string identityMarker,
        IQuotaBindingVerifier? bindingVerifier)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(identityMarker);
        _store = store;
        _generation = generation;
        _contextMarker = contextMarker;
        _identityMarker = identityMarker;
        _bindingVerifier = bindingVerifier;
    }

    public static ProviderId AntigravityProviderId { get; } = new("antigravity");

    public ProviderId ProviderId => AntigravityProviderId;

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

        var read = _store.Read(_generation, _contextMarker, _identityMarker);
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

    private bool HasValidBinding(AntigravityCaptureSnapshot snapshot)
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
        AntigravityCaptureSnapshot snapshot) =>
        QuotaObservation.WithLocalContentReceipt(
            account,
            new QuotaSource("Antigravity status line", snapshot.CliVersion, QuotaDeliveryMode.Passive),
            snapshot.ContentReceivedAt,
            snapshot.LastReceivedAt,
            MapWindows(snapshot),
            snapshot.PlanTier);

    private static QuotaReadResult Failure(QuotaFailureKind kind) =>
        QuotaReadResult.Failed(new QuotaReadFailure(kind));

    private static List<QuotaWindow> MapWindows(AntigravityCaptureSnapshot snapshot)
    {
        var windows = new List<QuotaWindow>(snapshot.Windows.Count);
        foreach (var window in snapshot.Windows)
        {
            windows.Add(new QuotaWindow(
                string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"antigravity:{window.BucketId}"),
                window.BucketId,
                QuotaWindowDirection.Remaining,
                QuotaWindowValueKind.Percent,
                window.RemainingFraction * QuotaWindow.MaximumPercent,
                unit: null,
                window.ResetsAt,
                duration: null));
        }

        return windows;
    }
}
