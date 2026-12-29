using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class FixedTestQuotaProvider : IQuotaProvider
{
    private readonly QuotaObservation _observation;
    private readonly TaskCompletionSource _firstCall =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _calls;

    internal FixedTestQuotaProvider(ProviderId providerId, QuotaObservation observation)
    {
        ProviderId = providerId;
        _observation = observation;
    }

    public ProviderId ProviderId { get; }

    internal int Calls => Volatile.Read(ref _calls);

    internal Task FirstCall => _firstCall.Task;

    public Task<QuotaReadResult> ReadQuotaAsync(QuotaAccount account, CancellationToken cancellationToken)
    {
        _ = account;
        _ = cancellationToken;
        _ = Interlocked.Increment(ref _calls);
        _firstCall.TrySetResult();
        return Task.FromResult(QuotaReadResult.Success(_observation));
    }
}

internal sealed class FakeQuotaProviderComposition : IQuotaProviderComposition
{
    private int _enrollCalls;

    internal Func<AccountConfiguration, IQuotaBindingVerifier, IQuotaProvider>? ProviderFactory { get; set; }

    internal int EnrollCalls => Volatile.Read(ref _enrollCalls);

    public ProviderId ProviderId { get; init; } = new("fake");

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        _ = Interlocked.Increment(ref _enrollCalls);
        var enrollment = new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts("fake", request.Alias),
            "Fake plan",
            request.ProviderSettings);
        return Task.FromResult(QuotaEnrollmentResult.Success(enrollment));
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier) =>
        ProviderFactory?.Invoke(configuration, bindingVerifier) ??
        throw new ArgumentException("The test composition has no provider factory.", nameof(configuration));
}

internal sealed class InMemoryAccountKeyStore : IAccountKeyStore
{
    private readonly Dictionary<string, byte[]> _entries = new(StringComparer.Ordinal);

    internal int Count => _entries.Count;

    public void Write(string target, ReadOnlySpan<byte> key) => _entries[target] = key.ToArray();

    public byte[]? Read(string target) =>
        _entries.TryGetValue(target, out var value) ? value.ToArray() : null;

    public bool Delete(string target)
    {
        _ = _entries.Remove(target);
        return true;
    }

    internal bool Contains(string target) => _entries.ContainsKey(target);
}

internal sealed class FaultingAccountKeyStore : IAccountKeyStore
{
    private readonly Dictionary<string, byte[]> _entries = new(StringComparer.Ordinal);
    private int? _failWriteOnCall;
    private int? _failDeleteOnCall;

    internal int Count => _entries.Count;

    internal int WriteCalls { get; private set; }

    internal int DeleteCalls { get; private set; }

    internal bool ReturnFalseOnDelete { get; set; }

    internal void FailWriteOnCall(int call) => _failWriteOnCall = call;

    internal void FailDeleteOnCall(int call) => _failDeleteOnCall = call;

    public void Write(string target, ReadOnlySpan<byte> key)
    {
        WriteCalls++;
        if (_failWriteOnCall == WriteCalls)
        {
            _failWriteOnCall = null;
            throw new IOException("Injected protected-entry write failure.");
        }

        _entries[target] = key.ToArray();
    }

    public byte[]? Read(string target) =>
        _entries.TryGetValue(target, out var value) ? value.ToArray() : null;

    public bool Delete(string target)
    {
        DeleteCalls++;
        if (_failDeleteOnCall == DeleteCalls)
        {
            _failDeleteOnCall = null;
            throw new IOException("Injected protected-entry delete failure.");
        }

        if (ReturnFalseOnDelete)
        {
            return false;
        }

        _ = _entries.Remove(target);
        return true;
    }

    internal bool Contains(string target) => _entries.ContainsKey(target);
}

internal sealed class RecordingAccountActivation : IAccountActivation
{
    internal bool Fail { get; set; }

    internal bool Defer { get; set; }

    internal bool Cancel { get; set; }

    internal Action? OnActivate { get; set; }

    internal int Calls { get; private set; }

    internal byte[]? LastKey { get; private set; }

    internal AccountConfiguration? LastConfiguration { get; private set; }

    internal CancellationToken LastCancellationToken { get; private set; }

    public Task<QuotaActivationOutcome> ActivateAsync(
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken)
    {
        Calls++;
        LastConfiguration = configuration;
        LastKey = key.ToArray();
        LastCancellationToken = cancellationToken;
        OnActivate?.Invoke();
        if (Cancel)
        {
            throw new OperationCanceledException("The test activation was canceled.");
        }

        if (Fail)
        {
            throw new ArgumentException("The test activation failed.");
        }

        return Task.FromResult(Defer
            ? QuotaActivationOutcome.Deferred
            : QuotaActivationOutcome.Activated);
    }
}
