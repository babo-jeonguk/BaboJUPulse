using System.Net;
using System.Net.Http.Headers;
using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Core.Tests;

internal static class OpenCodeGoTestSupport
{
    internal static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal const string ValidUsageJson = """
        {
          "usage": {
            "rolling": { "status": "ok", "percent": 30, "resetsAt": "2026-11-21T15:00:00.000Z" },
            "weekly": { "status": "rate-limited", "percent": 100, "resetsAt": "2026-11-23T00:00:00.000Z" },
            "monthly": { "status": "ok", "percent": 50, "resetsAt": "2026-12-01T00:00:00.000Z" }
          }
        }
        """;

    internal static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            OpenCodeGoProvider.ProviderId,
            "OpenCode Go account",
            QuotaAuthorizationKind.UserSuppliedKey);

    internal static AccountEnrollmentRequest CreateRequest() =>
        new(
            "OpenCode Go shared",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal));

    internal static byte[] Key(string value)
    {
        var padded = value.Length >= QuotaBindingFingerprint.MinimumKeyBytes
            ? value
            : value.PadRight(QuotaBindingFingerprint.MinimumKeyBytes, 'x');
        return Encoding.UTF8.GetBytes(padded);
    }

    internal static OpenCodeGoProviderOptions Options(
        TimeSpan? operationTimeout = null,
        int? maximumResponseBytes = null) =>
        new(
            operationTimeout ?? TimeSpan.FromSeconds(5),
            connectTimeout: TimeSpan.FromSeconds(1),
            maximumResponseBytes);

    internal static async Task<HmacQuotaBindingVerifier> CreateVerifierAsync(
        byte[] key,
        string enrollmentJson = ValidUsageJson)
    {
        var enrollment = await EnrollAsync(key, enrollmentJson);
        return CreateVerifier(key, enrollment.BindingMaterial);
    }

    internal static async Task<QuotaReadResult> ReadAsync(
        byte[] key,
        HttpMessageHandler handler,
        OpenCodeGoProviderOptions? options = null) =>
        await ReadAsync(key, handler, options, CancellationToken.None);

    internal static async Task<QuotaReadResult> ReadAsync(
        byte[] key,
        HttpMessageHandler handler,
        OpenCodeGoProviderOptions? options,
        CancellationToken cancellationToken)
    {
        using var verifier = await CreateVerifierAsync(key);
        using var provider = CreateReadProvider(key, verifier, handler, options);
        return await provider.ReadQuotaAsync(CreateAccount(), cancellationToken);
    }

    internal static OpenCodeGoProvider CreateReadProvider(
        byte[] key,
        IQuotaBindingVerifier verifier,
        HttpMessageHandler handler,
        OpenCodeGoProviderOptions? options = null) =>
        new(
            options ?? Options(),
            TimeProvider.System,
            verifier,
            key,
            handler);

    internal static async Task<QuotaEnrollment> EnrollAsync(byte[] key, string json)
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.JsonResponse(json)));
        using var provider = CreateEnrollmentProvider(key, handler);
        var result = await provider.EnrollAsync(CancellationToken.None);
        return result.Enrollment ??
            throw new InvalidOperationException("The test enrollment failed.");
    }

    private static OpenCodeGoProvider CreateEnrollmentProvider(
        byte[] key,
        HttpMessageHandler handler) =>
        new(
            Options(),
            TimeProvider.System,
            bindingVerifier: null,
            key,
            handler);

    private static HmacQuotaBindingVerifier CreateVerifier(
        byte[] key,
        QuotaBindingMaterial material) =>
        new(key, QuotaBindingFingerprint.Create(key, material));
}
