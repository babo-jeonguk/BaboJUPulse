using System.Collections.ObjectModel;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Core.Quotas.Codex;

/// <summary>
/// Codex-specific composition. It owns Codex settings, enrollment validation, adapter
/// construction, and the consent gate; shared account code sees only the provider
/// composition contract.
/// </summary>
public sealed class CodexProviderComposition : IQuotaProviderComposition
{
    public const string ExecutablePathKey = "executablePath";
    public const string CodexHomeKey = "codexHome";

    private static readonly ProviderId CodexProviderId = new("codex");

    private readonly TimeProvider _timeProvider;

    public CodexProviderComposition(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public ProviderId ProviderId => CodexProviderId;

    public async Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.ConsentGranted ||
            !TryCreateOptions(request.ProviderSettings, out var options) ||
            options is null)
        {
            return FailedEnrollment();
        }

        var result = await ReadEnrollmentAsync(options, cancellationToken).ConfigureAwait(false);
        if (result.Enrollment is not { } enrollment)
        {
            return result;
        }

        return QuotaEnrollmentResult.Success(WithSettings(enrollment, options));
    }

    private async Task<QuotaEnrollmentResult> ReadEnrollmentAsync(
        CodexProviderOptions options,
        CancellationToken cancellationToken)
    {
        var provider = new CodexQuotaProvider(options, _timeProvider);
        return await provider.EnrollAsync(cancellationToken).ConfigureAwait(false);
    }

    private static QuotaEnrollment WithSettings(QuotaEnrollment enrollment, CodexProviderOptions options) =>
        new(
            enrollment.ProviderId,
            enrollment.AuthorizationKind,
            enrollment.Source,
            enrollment.BindingMaterial,
            enrollment.PlanLabel,
            CreateSettings(options));

    private static QuotaEnrollmentResult FailedEnrollment() =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(QuotaFailureKind.Unsupported));

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(bindingVerifier);

        if (!string.Equals(configuration.ProviderId, CodexProviderId.Value, StringComparison.Ordinal) ||
            !TryCreateOptions(configuration.ProviderSettings, out var options) ||
            options is null)
        {
            throw new ArgumentException("The saved Codex configuration is invalid.", nameof(configuration));
        }

        return new CodexQuotaProvider(options, _timeProvider, bindingVerifier);
    }

    private static bool TryCreateOptions(
        IReadOnlyDictionary<string, string> settings,
        out CodexProviderOptions? options)
    {
        settings.TryGetValue(ExecutablePathKey, out var executablePath);
        settings.TryGetValue(CodexHomeKey, out var codexHome);
        try
        {
            options = new CodexProviderOptions(executablePath ?? string.Empty, codexHome);
            return true;
        }
        catch (ArgumentException)
        {
            options = null;
            return false;
        }
    }

    private static ReadOnlyDictionary<string, string> CreateSettings(CodexProviderOptions options)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ExecutablePathKey] = options.ExecutablePath,
        };

        if (options.CodexHome is { } codexHome)
        {
            settings[CodexHomeKey] = codexHome;
        }

        return new ReadOnlyDictionary<string, string>(settings);
    }
}
