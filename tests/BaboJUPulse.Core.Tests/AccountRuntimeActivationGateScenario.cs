using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal enum ActivationGateCase
{
    CompletedWithinGrace,
    NonCooperativeTimeout,
    Canceled,
}

internal sealed record ActivationGateExecution(
    QuotaActivationOutcome? Activation,
    Exception? Cancellation,
    int SecondCallsBeforeRelease,
    bool StopTimedOut);

internal sealed record ActivationGateResult(
    QuotaActivationOutcome? Activation,
    Exception? Cancellation,
    int FirstCalls,
    int SecondCalls,
    int SecondCallsBeforeRelease,
    int MaxConcurrent,
    bool FirstInFlightWhenSecondStarted,
    bool FirstStillInFlight,
    QuotaRefreshStatus? LastStatus,
    QuotaRefreshStatus? CurrentStatus,
    bool StopTimedOut,
    bool RuntimeEnabled);

internal static class AccountRuntimeActivationGateScenario
{
    internal static async Task<ActivationGateResult> RunAsync(ActivationGateCase scenario)
    {
        using var fixture = await ActivationGateFixture.CreateAsync();
        var execution = await fixture.ExecuteAsync(scenario);
        return fixture.CreateResult(execution);
    }
}

internal sealed class ActivationGateFixture : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly AccountRuntime _runtime;
    private readonly RecordingComposition _composition;
    private readonly List<QuotaRefreshStatus> _statuses;
    private readonly ManualTimeProvider _time;
    private readonly AccountConfiguration _configuration;
    private readonly byte[] _key = new byte[32];

    private ActivationGateFixture(
        AccountRuntime runtime,
        RecordingComposition composition,
        List<QuotaRefreshStatus> statuses,
        ManualTimeProvider time,
        QuotaAccount account)
    {
        _runtime = runtime;
        _composition = composition;
        _statuses = statuses;
        _time = time;
        _configuration = ProviderAgnosticActivationData.CreateConfiguration(account, _key);
    }

    internal BlockingProvider FirstProvider => _composition.Providers[0];

    internal static async Task<ActivationGateFixture> CreateAsync()
    {
        var account = CreateAccount();
        var composition = new RecordingComposition(account.ProviderId, account.AccountId);
        var statuses = new List<QuotaRefreshStatus>();
        var time = new ManualTimeProvider(Start);
        var runtime = CreateRuntime(composition, statuses, time);
        var fixture = new ActivationGateFixture(runtime, composition, statuses, time, account);
        var activation = await runtime.ActivateAsync(
            fixture._configuration,
            fixture._key,
            CancellationToken.None);
        Assert.Equal(QuotaActivationOutcome.Activated, activation);
        await fixture.FirstProvider.FirstCall.WaitAsync(TimeSpan.FromSeconds(5));
        return fixture;
    }

    private static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            "same account",
            QuotaAuthorizationKind.DelegatedProviderLogin);

    private static AccountRuntime CreateRuntime(
        RecordingComposition composition,
        List<QuotaRefreshStatus> statuses,
        ManualTimeProvider time) =>
        AccountRuntimeFactory.Create(
            time,
            CreatePolicy(),
            composition,
            (state, _) => Record(statuses, state));

    internal async Task<ActivationGateExecution> ExecuteAsync(ActivationGateCase scenario)
    {
        using var cancellation = new CancellationTokenSource();
        var replacement = _runtime.ActivateAsync(_configuration, _key, cancellation.Token);

        await WaitForPendingTimerAsync(TimeSpan.FromSeconds(2));
        _time.Advance(TimeSpan.FromSeconds(2));
        var stopTimedOut = await WaitForActivationGraceTimerAsync(replacement);

        return scenario switch
        {
            ActivationGateCase.CompletedWithinGrace => await CompleteAsync(replacement, stopTimedOut),
            ActivationGateCase.NonCooperativeTimeout => await DeferAsync(replacement, stopTimedOut),
            ActivationGateCase.Canceled => await CancelAsync(replacement, cancellation, stopTimedOut),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
    }

    internal ActivationGateResult CreateResult(ActivationGateExecution execution)
    {
        QuotaRefreshStatus? lastStatus;
        lock (_statuses)
        {
            lastStatus = _statuses.Count == 0 ? null : _statuses[^1];
        }

        return new ActivationGateResult(
            execution.Activation,
            execution.Cancellation,
            FirstProvider.Calls,
            _composition.Providers.Count > 1 ? _composition.Providers[1].Calls : 0,
            execution.SecondCallsBeforeRelease,
            _composition.MaxConcurrent,
            _composition.FirstInFlightWhenSecondStarted,
            FirstProvider.IsInFlight,
            lastStatus,
            _runtime.GetCurrentState()?.Status,
            execution.StopTimedOut,
            _runtime.IsEnabled);
    }

    public void Dispose()
    {
        foreach (var provider in _composition.Providers)
        {
            provider.Release();
        }

        _runtime.Dispose();
    }

    private async Task<ActivationGateExecution> CompleteAsync(
        Task<QuotaActivationOutcome> replacement,
        bool stopTimedOut)
    {
        var secondCallsBeforeRelease = _composition.Providers[1].Calls;
        FirstProvider.Release();
        var activation = await replacement.WaitAsync(TimeSpan.FromSeconds(10));
        await _composition.Providers[1].FirstCall.WaitAsync(TimeSpan.FromSeconds(5));
        return new ActivationGateExecution(activation, null, secondCallsBeforeRelease, stopTimedOut);
    }

    private async Task<ActivationGateExecution> DeferAsync(
        Task<QuotaActivationOutcome> replacement,
        bool stopTimedOut)
    {
        _time.Advance(TimeSpan.FromSeconds(1));
        var activation = await replacement.WaitAsync(TimeSpan.FromSeconds(10));
        return new ActivationGateExecution(activation, null, 0, stopTimedOut);
    }

    private static async Task<ActivationGateExecution> CancelAsync(
        Task<QuotaActivationOutcome> replacement,
        CancellationTokenSource cancellation,
        bool stopTimedOut)
    {
        await cancellation.CancelAsync();
        try
        {
            _ = await replacement.WaitAsync(TimeSpan.FromSeconds(10));
            return new ActivationGateExecution(null, null, 0, stopTimedOut);
        }
        catch (OperationCanceledException exception)
        {
            return new ActivationGateExecution(null, exception, 0, stopTimedOut);
        }
    }

    private async Task WaitForPendingTimerAsync(TimeSpan dueIn)
    {
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            if (_time.HasPendingTimer(dueIn))
            {
                return;
            }

            await Task.Delay(1);
        }

        throw new TimeoutException("The expected activation timer did not become observable.");
    }

    private async Task<bool> WaitForActivationGraceTimerAsync(Task replacement)
    {
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            if (_time.HasPendingTimer(TimeSpan.FromSeconds(1)))
            {
                return true;
            }

            if (replacement.IsCompleted)
            {
                return false;
            }

            await Task.Delay(1);
        }

        throw new TimeoutException("The activation grace timer did not become observable.");
    }

    private static void Record(List<QuotaRefreshStatus> statuses, QuotaAccountState? state)
    {
        if (state is null)
        {
            return;
        }

        lock (statuses)
        {
            statuses.Add(state.Status);
        }
    }

    private static QuotaRefreshPolicy CreatePolicy() =>
        new(
            interval: TimeSpan.FromMinutes(10),
            staleAfter: TimeSpan.FromMinutes(30),
            minimumManualRefreshAge: TimeSpan.FromMinutes(2),
            readTimeout: TimeSpan.FromMilliseconds(100),
            cleanupGrace: TimeSpan.FromMilliseconds(100),
            activationCompletionGrace: TimeSpan.FromSeconds(1));
}

internal sealed class RecordingComposition : IQuotaProviderComposition
{
    private readonly List<BlockingProvider> _providers = [];
    private readonly QuotaAccountId _accountId;
    private int _concurrent;
    private int _maxConcurrent;
    private bool _firstInFlightWhenSecondStarted;

    internal RecordingComposition(ProviderId providerId, QuotaAccountId accountId)
    {
        ProviderId = providerId;
        _accountId = accountId;
    }

    public ProviderId ProviderId { get; }

    internal IReadOnlyList<BlockingProvider> Providers
    {
        get
        {
            lock (_providers)
            {
                return [.. _providers];
            }
        }
    }

    internal int MaxConcurrent => Volatile.Read(ref _maxConcurrent);

    internal bool FirstInFlightWhenSecondStarted =>
        Volatile.Read(ref _firstInFlightWhenSecondStarted);

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        _ = configuration;
        _ = bindingVerifier;
        var provider = new BlockingProvider(this, ProviderId, _accountId);
        lock (_providers)
        {
            _providers.Add(provider);
        }

        return provider;
    }

    internal void ReadStarted(BlockingProvider provider)
    {
        var current = Interlocked.Increment(ref _concurrent);
        UpdateMax(current);
        lock (_providers)
        {
            if (_providers.Count > 1 &&
                ReferenceEquals(provider, _providers[1]) &&
                _providers[0].IsInFlight)
            {
                Volatile.Write(ref _firstInFlightWhenSecondStarted, true);
            }
        }
    }

    internal void ReadFinished() => Interlocked.Decrement(ref _concurrent);

    private void UpdateMax(int current)
    {
        var observed = Volatile.Read(ref _maxConcurrent);
        while (current > observed)
        {
            var previous = Interlocked.CompareExchange(ref _maxConcurrent, current, observed);
            if (previous == observed)
            {
                return;
            }

            observed = previous;
        }
    }
}

internal sealed class BlockingProvider : IQuotaProvider
{
    private readonly RecordingComposition _composition;
    private readonly QuotaAccountId _accountId;
    private readonly TaskCompletionSource _firstCall =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _calls;
    private int _inFlight;

    internal BlockingProvider(
        RecordingComposition composition,
        ProviderId providerId,
        QuotaAccountId accountId)
    {
        _composition = composition;
        _accountId = accountId;
        ProviderId = providerId;
    }

    public ProviderId ProviderId { get; }

    internal int Calls => Volatile.Read(ref _calls);

    internal bool IsInFlight => Volatile.Read(ref _inFlight) == 1;

    internal Task FirstCall => _firstCall.Task;

    internal void Release() => _release.TrySetResult();

    public async Task<QuotaReadResult> ReadQuotaAsync(
        QuotaAccount account,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        _ = Interlocked.Increment(ref _calls);
        Volatile.Write(ref _inFlight, 1);
        _composition.ReadStarted(this);
        _firstCall.TrySetResult();
        try
        {
            await _release.Task.ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _inFlight, 0);
            _composition.ReadFinished();
        }

        var observation = new QuotaObservation(
            account,
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            [],
            null,
            "Fake plan");
        _ = _accountId;
        return QuotaReadResult.Success(observation);
    }
}
