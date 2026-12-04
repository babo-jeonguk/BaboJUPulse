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
public sealed class CodexProviderComposition :
    IQuotaProviderComposition,
    IProviderEnrollmentContextValidator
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

    /// <summary>
    /// Rejects a second Codex Account that resolves to the same effective home. The
    /// executable is deliberately ignored: it is neither an identity nor a way to bypass
    /// duplicate-home detection. An unreadable existing context fails closed.
    /// </summary>
    public QuotaReadFailure? ValidateEnrollmentContext(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId) =>
        ValidateEnrollmentContext(request, existingAccounts, rebindAccountId, userProfile: null);

    internal static QuotaReadFailure? ValidateEnrollmentContext(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId,
        string? userProfile)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(existingAccounts);

        if (!TryCreateOptions(request.ProviderSettings, out var options) ||
            options is null)
        {
            return HasUsableExecutablePath(request.ProviderSettings) &&
                HasUnavailableExplicitHome(request.ProviderSettings)
                ? UnavailableContext()
                : UnsupportedContext();
        }

        if (!CodexHomeIdentity.TryGetEffectiveHome(
            options.CodexHome,
            userProfile,
            out var requestedHome,
            out _))
        {
            return UnavailableContext();
        }

        var requiresExplicitHome = options.CodexHome is null && rebindAccountId is null;
        foreach (var existing in existingAccounts)
        {
            if (rebindAccountId is { } excluded && existing.AccountId == excluded.Value)
            {
                continue;
            }

            if (!string.Equals(existing.ProviderId, CodexProviderId.Value, StringComparison.Ordinal))
            {
                continue;
            }

            if (requiresExplicitHome)
            {
                return new QuotaReadFailure(QuotaFailureKind.ContextRequired);
            }

            if (!TryCreateOptions(existing.ProviderSettings, out var existingOptions) ||
                existingOptions is null)
            {
                return HasUsableExecutablePath(existing.ProviderSettings) &&
                    HasUnavailableExplicitHome(existing.ProviderSettings)
                    ? UnavailableContext()
                    : UnsupportedContext();
            }

            if (!CodexHomeIdentity.TryGetEffectiveHome(
                existingOptions.CodexHome,
                userProfile,
                out var existingHome,
                out _))
            {
                return UnavailableContext();
            }

            if (CodexHomeIdentity.AreSame(requestedHome, existingHome))
            {
                return new QuotaReadFailure(QuotaFailureKind.DuplicateContext);
            }
        }

        return null;
    }

    private static bool HasUsableExecutablePath(IReadOnlyDictionary<string, string> settings)
    {
        if (!settings.TryGetValue(ExecutablePathKey, out var executable) ||
            string.IsNullOrWhiteSpace(executable))
        {
            return false;
        }

        try
        {
            return Path.IsPathFullyQualified(executable) &&
                File.Exists(Path.GetFullPath(executable));
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private static bool HasUnavailableExplicitHome(IReadOnlyDictionary<string, string> settings)
    {
        if (!settings.TryGetValue(CodexHomeKey, out var home) ||
            string.IsNullOrWhiteSpace(home))
        {
            return false;
        }

        try
        {
            return !Path.IsPathFullyQualified(home) ||
                !Directory.Exists(Path.GetFullPath(home));
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (NotSupportedException)
        {
            return true;
        }
    }

    private static QuotaReadFailure UnsupportedContext() =>
        new(QuotaFailureKind.Unsupported);

    private static QuotaReadFailure UnavailableContext() =>
        new(QuotaFailureKind.ContextUnavailable);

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
