using System.Globalization;
using System.Security.Cryptography;
using BaboJUPulse.Codex.TestChild;
using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal static class CodexTestSupport
{
    internal static readonly ProviderId Codex = CodexQuotaProvider.CodexProviderId;

    static CodexTestSupport()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_ROOT")))
        {
            return;
        }

        var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);
        if (runtimeDirectory is null)
        {
            return;
        }

        Environment.SetEnvironmentVariable(
            "DOTNET_ROOT",
            Path.GetFullPath(Path.Combine(runtimeDirectory, "..", "..", "..")));
    }

    internal static async Task<QuotaEnrollmentResult> EnrollAsync(TempCodexHome home)
    {
        var provider = new CodexQuotaProvider(CreateOptions(home), TimeProvider.System);
        return await provider.EnrollAsync(CancellationToken.None);
    }

    internal static async Task<QuotaEnrollment> RequireEnrollmentAsync(TempCodexHome home)
    {
        var result = await EnrollAsync(home);
        return result.Enrollment ?? throw new InvalidOperationException(
            string.Create(CultureInfo.InvariantCulture, $"Enrollment failed: {result.Failure?.Kind}."));
    }

    internal static Task<QuotaReadResult> ReadAsync(TempCodexHome home, QuotaEnrollment enrollment) =>
        ReadAsync(home, enrollment, CancellationToken.None);

    internal static async Task<QuotaReadResult> ReadAsync(
        TempCodexHome home,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken)
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var fingerprint = QuotaBindingFingerprint.Create(key, enrollment.BindingMaterial);
        using var verifier = new HmacQuotaBindingVerifier(key, fingerprint);
        var provider = new CodexQuotaProvider(CreateOptions(home), TimeProvider.System, verifier);
        var account = new QuotaAccount(
            QuotaAccountId.New(),
            Codex,
            "Codex account",
            QuotaAuthorizationKind.DelegatedProviderLogin);
        return await provider.ReadQuotaAsync(account, cancellationToken);
    }

    internal static AccountEnrollmentRequest CreateRequest(TempCodexHome home, bool consentGranted) =>
        new(
            "Codex account",
            consentGranted,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CodexProviderComposition.ExecutablePathKey] = ChildExecutablePath(),
                [CodexProviderComposition.CodexHomeKey] = home.Path,
            });

    internal static CodexProviderOptions CreateOptions(
        TempCodexHome home,
        TimeSpan? operationTimeout = null) =>
        new(
            ChildExecutablePath(),
            home.Path,
            operationTimeout ?? TimeSpan.FromSeconds(10),
            maximumMessageChars: 4096,
            shutdownGrace: TimeSpan.FromSeconds(1));

    private static string ChildExecutablePath()
    {
        var assemblyPath = typeof(TestChildMarker).Assembly.Location;
        var directory = Path.GetDirectoryName(assemblyPath) ??
            throw new InvalidOperationException("The test child directory is unavailable.");
        var fileName = OperatingSystem.IsWindows()
            ? "BaboJUPulse.Codex.TestChild.exe"
            : "BaboJUPulse.Codex.TestChild";
        return Path.Combine(directory, fileName);
    }

}
