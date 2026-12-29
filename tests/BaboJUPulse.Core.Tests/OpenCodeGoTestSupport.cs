using System.Net;
using System.Net.Http.Headers;
using System.Text;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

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
            new StaticProviderSecretReader(key),
            handler);

    internal static async Task<QuotaEnrollment> EnrollAsync(byte[] key, string json)
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.JsonResponse(json)));
        using var provider = CreateEnrollmentProvider(handler);
        return await EnrollAsync(provider, key);
    }

    private static OpenCodeGoProvider CreateEnrollmentProvider(HttpMessageHandler handler) =>
        new(
            Options(),
            TimeProvider.System,
            bindingVerifier: null,
            EmptyProviderSecretReader.Instance,
            handler);

    private static async Task<QuotaEnrollment> EnrollAsync(
        OpenCodeGoProvider provider,
        byte[] key)
    {
        var result = await provider.EnrollAsync(key, CancellationToken.None);
        return result.Enrollment ??
            throw new InvalidOperationException("The test enrollment failed.");
    }

    private static HmacQuotaBindingVerifier CreateVerifier(
        byte[] key,
        QuotaBindingMaterial material) =>
        new(key, QuotaBindingFingerprint.Create(key, material));
}

internal sealed class StaticProviderSecretReader : IProviderSecretReader
{
    private readonly byte[] _value;

    internal StaticProviderSecretReader(ReadOnlySpan<byte> value) => _value = value.ToArray();

    public byte[]? Read() => _value.Length == 0 ? null : _value.ToArray();
}

internal sealed class RecordingProviderSecretReader : IProviderSecretReader
{
    private readonly byte[] _value;

    internal RecordingProviderSecretReader(ReadOnlySpan<byte> value) => _value = value.ToArray();

    internal byte[]? LastReturned { get; private set; }

    public byte[]? Read()
    {
        LastReturned = _value.ToArray();
        return LastReturned;
    }
}

internal sealed class MutableProviderSecretReader : IProviderSecretReader
{
    private byte[]? _value;

    internal MutableProviderSecretReader(ReadOnlySpan<byte> value) => Value = value;

    internal ReadOnlySpan<byte> Value
    {
        set => _value = value.IsEmpty ? null : value.ToArray();
    }

    public byte[]? Read() => _value?.ToArray();
}

internal sealed class EmptyProviderSecretReader : IProviderSecretReader
{
    internal static EmptyProviderSecretReader Instance { get; } = new();

    public byte[]? Read() => null;
}
