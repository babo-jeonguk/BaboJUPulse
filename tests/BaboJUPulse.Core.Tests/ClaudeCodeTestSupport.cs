using System.Security.Cryptography;
using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

internal sealed class ClaudeCodeProviderTestContext : IDisposable
{
    private readonly string _fingerprint;
    private readonly IReadOnlyDictionary<string, string> _settings;
    private readonly HmacQuotaBindingVerifier _verifier;
    private readonly List<HmacQuotaBindingVerifier> _additionalVerifiers = [];

    internal ClaudeCodeProviderTestContext(
        string root,
        ManualTimeProvider time,
        ClaudeCodeProviderComposition composition,
        ClaudeCodeCaptureStore store,
        IReadOnlyDictionary<string, string> settings,
        Guid generation,
        Guid contextMarker,
        byte[] key,
        string fingerprint)
    {
        Root = root;
        Time = time;
        Composition = composition;
        Store = store;
        Generation = generation;
        ContextMarker = contextMarker;
        _settings = settings;
        _fingerprint = fingerprint;
        _verifier = new HmacQuotaBindingVerifier(key, fingerprint);
    }

    internal string Root { get; }

    internal ManualTimeProvider Time { get; }

    internal ClaudeCodeProviderComposition Composition { get; }

    internal ClaudeCodeCaptureStore Store { get; }

    internal Guid Generation { get; }

    internal Guid ContextMarker { get; }

    internal AccountConfiguration Configuration =>
        new()
        {
            AccountId = Guid.NewGuid(),
            ProviderId = ClaudeCodeQuotaProvider.ClaudeCodeProviderId.Value,
            Alias = "Claude Code",
            Enabled = true,
            ProviderSettings = new Dictionary<string, string>(_settings, StringComparer.Ordinal),
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = _fingerprint,
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
        };

    internal IQuotaProvider CreateProvider() =>
        Composition.CreateProvider(Configuration, _verifier);

    internal IQuotaProvider CreateProvider(byte[] key)
    {
        var verifier = new HmacQuotaBindingVerifier(key, _fingerprint);
        _additionalVerifiers.Add(verifier);
        return Composition.CreateProvider(Configuration, verifier);
    }

    internal Task WriteAsync(string json)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return ClaudeCodeStatusLineForwarder.RunAsync(
            input,
            Generation,
            ContextMarker,
            Store,
            CancellationToken.None);
    }

    internal void WriteRawSnapshot(string json)
    {
        var paths = ClaudeCodeCapturePaths.Create(Root, Generation);
        File.WriteAllText(paths.SnapshotPath, json);
    }

    internal void CopySnapshotFrom(ClaudeCodeProviderTestContext other)
    {
        var source = ClaudeCodeCapturePaths.Create(other.Root, other.Generation);
        var destination = ClaudeCodeCapturePaths.Create(Root, Generation);
        File.Copy(source.SnapshotPath, destination.SnapshotPath, overwrite: true);
    }

    public void Dispose()
    {
        _verifier.Dispose();
        foreach (var verifier in _additionalVerifiers)
        {
            verifier.Dispose();
        }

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

internal static class ClaudeCodeProviderTestFactory
{
    internal static async Task<ClaudeCodeProviderTestContext> CreateAsync(DateTimeOffset start)
    {
        var root = CreateRoot();
        var time = new ManualTimeProvider(start);
        var composition = new ClaudeCodeProviderComposition(time, root);
        var configDirectory = Path.Combine(root, "claude-config");
        Directory.CreateDirectory(configDirectory);
        var enrollment = await EnrollAsync(composition, configDirectory);
        Assert.True(await composition.CreateLocalStateAsync(
            enrollment.ProviderSettings,
            CancellationToken.None));
        var (generation, contextMarker) = ReadIdentifiers(enrollment.ProviderSettings);
        var key = RandomNumberGenerator.GetBytes(32);
        return new ClaudeCodeProviderTestContext(
            root,
            time,
            composition,
            new ClaudeCodeCaptureStore(root, time),
            enrollment.ProviderSettings,
            generation,
            contextMarker,
            key,
            QuotaBindingFingerprint.Create(key, enrollment.BindingMaterial));
    }

    private static string CreateRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseClaudeProviderTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static async Task<QuotaEnrollment> EnrollAsync(
        ClaudeCodeProviderComposition composition,
        string configDirectory)
    {
        var request = new AccountEnrollmentRequest(
            "Claude Code",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ClaudeCodeProviderComposition.ConfigDirectoryKey] = configDirectory,
            });
        var result = await composition.EnrollAsync(request, CancellationToken.None);
        return result.Enrollment ??
            throw new InvalidOperationException("The Claude Code test enrollment failed.");
    }

    private static (Guid Generation, Guid ContextMarker) ReadIdentifiers(
        IReadOnlyDictionary<string, string> settings) =>
        (Guid.ParseExact(settings[ClaudeCodeProviderComposition.CaptureGenerationKey], "D"),
         Guid.ParseExact(settings[ClaudeCodeProviderComposition.CaptureContextKey], "D"));
}
