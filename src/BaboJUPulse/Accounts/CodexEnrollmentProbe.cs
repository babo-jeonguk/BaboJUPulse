using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Accounts;

internal sealed record PreparedEnrollment(QuotaEnrollment Enrollment);

internal sealed record EnrollmentAttempt(PreparedEnrollment? Prepared, AccountOperationResult? Failure);

/// <summary>
/// Creates the Codex-specific enrollment read and returns only the shared enrollment
/// result or a provider-independent failure.
/// </summary>
internal static class CodexEnrollmentProbe
{
    internal static CodexProviderOptions? TryCreateOptions(string executablePath, string? codexHome)
    {
        try
        {
            return new CodexProviderOptions(executablePath, codexHome);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    internal static async Task<EnrollmentAttempt> TryPrepareAsync(
        string executablePath,
        string? codexHome,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var options = TryCreateOptions(executablePath, codexHome);
        if (options is null)
        {
            return new EnrollmentAttempt(
                null,
                AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported)));
        }

        return await PrepareAsync(options, timeProvider, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<EnrollmentAttempt> PrepareAsync(
        CodexProviderOptions options,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var provider = new CodexQuotaProvider(options, timeProvider);
        var result = await provider.EnrollAsync(cancellationToken).ConfigureAwait(false);
        if (result.Enrollment is not { } enrollment)
        {
            return new EnrollmentAttempt(
                null,
                AccountOperationResult.ProviderFailure(
                    result.Failure ?? new QuotaReadFailure(QuotaFailureKind.Malformed)));
        }

        return new EnrollmentAttempt(new PreparedEnrollment(enrollment), null);
    }
}
