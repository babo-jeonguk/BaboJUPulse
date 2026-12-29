using System.Security.Cryptography;
using System.Text;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class AntigravityProviderTestContext : IDisposable
{
    private readonly HmacQuotaBindingVerifier _verifier;
    private readonly QuotaAccount _account;
    private HmacQuotaBindingVerifier? _wrongBindingVerifier;

    internal AntigravityProviderTestContext(
        string root,
        ManualTimeProvider time,
        AntigravityCaptureStore store,
        Guid generation,
        Guid contextMarker,
        string identityMarker,
        HmacQuotaBindingVerifier verifier)
    {
        Root = root;
        Time = time;
        Store = store;
        Generation = generation;
        ContextMarker = contextMarker;
        IdentityMarker = identityMarker;
        _verifier = verifier;
        _account = new QuotaAccount(
            QuotaAccountId.New(),
            AntigravityQuotaProvider.AntigravityProviderId,
            "Antigravity",
            QuotaAuthorizationKind.LocalCapture);
    }

    internal string Root { get; }

    internal ManualTimeProvider Time { get; }

    internal AntigravityCaptureStore Store { get; }

    internal Guid Generation { get; }

    internal Guid ContextMarker { get; }

    internal string IdentityMarker { get; }

    internal QuotaAccount Account => _account;

    internal IQuotaProvider CreateProvider() =>
        new AntigravityQuotaProvider(Store, Generation, ContextMarker, IdentityMarker, _verifier);

    internal IQuotaProvider CreateProviderWithWrongBinding()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        _wrongBindingVerifier = new HmacQuotaBindingVerifier(
            key,
            QuotaBindingFingerprint.Create(key, QuotaBindingMaterial.FromStableParts("wrong")));
        return new AntigravityQuotaProvider(
            Store,
            Generation,
            ContextMarker,
            IdentityMarker,
            _wrongBindingVerifier);
    }

    internal Task WriteAsync(string json)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return AntigravityStatusLineForwarder.RunAsync(
            input,
            Generation,
            ContextMarker,
            Store,
            CancellationToken.None);
    }

    public void Dispose()
    {
        _verifier.Dispose();
        _wrongBindingVerifier?.Dispose();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal static class AntigravityProviderTestFactory
{
    internal static Task<AntigravityProviderTestContext> CreateAsync(DateTimeOffset start)
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseAntigravityProviderTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var time = new ManualTimeProvider(start);
        var store = new AntigravityCaptureStore(root, time);
        var generation = Guid.NewGuid();
        var contextMarker = Guid.NewGuid();
        var salt = AntigravityIdentityMarker.CreateSalt();
        var identityMarker = AntigravityIdentityMarker.Create(
            generation,
            contextMarker,
            salt,
            "developer@example.com");
        Assert.True(store.CreateEnrollment(
            generation,
            contextMarker,
            salt,
            identityMarker));
        var key = RandomNumberGenerator.GetBytes(32);
        var material = QuotaBindingMaterial.FromStableParts(
            "antigravity.local-capture",
            generation.ToString("D"),
            contextMarker.ToString("D"));
        var verifier = new HmacQuotaBindingVerifier(
            key,
            QuotaBindingFingerprint.Create(key, material));
        return Task.FromResult(new AntigravityProviderTestContext(
            root,
            time,
            store,
            generation,
            contextMarker,
            identityMarker,
            verifier));
    }
}
