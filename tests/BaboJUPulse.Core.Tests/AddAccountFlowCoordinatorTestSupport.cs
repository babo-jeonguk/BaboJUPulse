using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

internal sealed class InvocationScenario : IDisposable
{
    private static readonly ProviderId Codex = new("codex");
    private static readonly ProviderId Claude = new("claude-code");
    private static readonly ProviderId OpenCode = new("opencode-go");
    private static readonly ProviderId Antigravity = new("antigravity");

    private readonly FakeInvocationHost _host = new();
    private readonly AddAccountFlowCoordinator _invocation;
    private readonly List<TaskCompletionSource<AddAccountAvailability>> _heldAvailability = [];
    private readonly CancellationTokenSource _lifetime = new();
    private TaskCompletionSource<AddAccountSubmissionResult>? _heldSubmission;
    private TaskCompletionSource<AddAccountSubmissionResult>? _lastHeldSubmission;
    private AddAccountSubmissionResult? _heldPrepared;
    private Task<AddAccountSubmissionOutcome?>? _pendingConfirm;
    private string _expectedClaudeSetupCommand = string.Empty;

    internal InvocationScenario()
    {
        _invocation = new AddAccountFlowCoordinator(_host);
    }

    internal AddAccountFlowPhase Phase => _invocation.State.Phase;

    internal string? SelectedProvider => _invocation.State.SelectedProviderId?.Value;

    internal long Epoch => _invocation.State.EditorEpoch;

    internal string? Feedback => _invocation.State.Feedback;

    internal string? AvailabilityStatus => _invocation.State.Availability.StatusMessage;

    internal bool AvailabilityIsReadOnly => _invocation.State.Availability.IsReadOnlyCollection;

    internal int OptionCount => _invocation.State.Availability.Options.Count;

    internal int AvailabilityRequestCount => _host.AvailabilityRequestCount;

    internal int SubmitCount => _host.Submitted.Count;

    internal int AppliedStateCount => _host.States.Count;

    internal IReadOnlyList<AddAccountFlowState> AppliedStates => _host.States;

    internal QuotaAccountId? CommittedAccountId => _invocation.State.CommittedAccountId;

    internal QuotaAccountId? ExpectedAccountId { get; private set; }

    internal bool ClaudeSetupAvailable => _invocation.State.ClaudeSetup?.IsAvailable == true;

    internal string ClaudeSetupCommand => _invocation.State.ClaudeSetup?.Command ?? string.Empty;

    internal string ClaudeSetupUnavailableMessage =>
        _invocation.State.ClaudeSetup?.UnavailableMessage ?? string.Empty;

    internal bool LastCommitCarriesExpectedClaudeSetup =>
        _invocation.State.ClaudeSetup is { IsAvailable: true } setup &&
        string.Equals(
            setup.Command,
            _expectedClaudeSetupCommand,
            StringComparison.Ordinal);

    internal string[] SelectedDisplayNames
    {
        get
        {
            var names = new string[_invocation.State.Availability.Options.Count];
            for (var index = 0; index < names.Length; index++)
            {
                names[index] = _invocation.State.Availability.Options[index].Presentation.DisplayName;
            }

            return names;
        }
    }

    internal string[] OptionProviderIds
    {
        get
        {
            var ids = new string[_invocation.State.Availability.Options.Count];
            for (var index = 0; index < ids.Length; index++)
            {
                ids[index] = _invocation.State.Availability.Options[index].ProviderId.Value;
            }

            return ids;
        }
    }

    internal InvocationScenario EnqueueAvailabilityThatCancels()
    {
        _host.EnqueueAvailability(async _ =>
        {
            await _lifetime.CancelAsync().ConfigureAwait(false);
            return InvocationFixtures.BuildAvailability(
                true,
                true,
                true,
                true,
                string.Empty,
                string.Empty,
                null,
                null,
                false,
                false);
        });
        return this;
    }

    internal InvocationScenario EnqueueAvailability(
        bool codex = true,
        bool claude = true,
        bool openCode = true,
        bool antigravity = true,
        string codexReason = "",
        string reason = "",
        string? antigravityReason = null,
        string? status = null,
        bool isReadOnly = false,
        bool antigravityOnly = false)
    {
        _host.EnqueueAvailability(InvocationFixtures.BuildAvailability(
            codex,
            claude,
            openCode,
            antigravity,
            codexReason,
            reason,
            antigravityReason,
            status,
            isReadOnly,
            antigravityOnly));
        return this;
    }

    internal int HoldAvailability()
    {
        var gate = new TaskCompletionSource<AddAccountAvailability>();
        _heldAvailability.Add(gate);
        _host.EnqueueAvailability(_ => gate.Task);
        return _heldAvailability.Count - 1;
    }

    internal void CompleteHeldAvailability(
        int index,
        bool codex = true,
        bool claude = true,
        bool openCode = true,
        bool antigravity = true,
        string codexReason = "",
        string reason = "",
        string? antigravityReason = null,
        string? status = null,
        bool isReadOnly = false)
    {
        _heldAvailability[index].SetResult(InvocationFixtures.BuildAvailability(
            codex,
            claude,
            openCode,
            antigravity,
            codexReason,
            reason,
            antigravityReason,
            status,
            isReadOnly,
            antigravityOnly: false));
    }

    internal InvocationScenario EnqueueCommit()
    {
        ExpectedAccountId = QuotaAccountId.New();
        _host.EnqueueSubmission(AddAccountSubmissionResult.Committed(ExpectedAccountId.Value));
        return this;
    }

    internal InvocationScenario EnqueueFailed(string? message = null)
    {
        _host.EnqueueSubmission(AddAccountSubmissionResult.Failed(message));
        return this;
    }

    internal InvocationScenario EnqueueCleanupIncomplete(string? message = null)
    {
        _host.EnqueueSubmission(AddAccountSubmissionResult.CleanupIncomplete(message));
        return this;
    }

    internal InvocationScenario EnqueueCancelled()
    {
        _host.EnqueueSubmission(AddAccountSubmissionResult.Cancelled());
        return this;
    }

    internal InvocationScenario EnqueueClaudeCommitWithSetup()
    {
        ExpectedAccountId = QuotaAccountId.New();
        var result = InvocationFixtures.CreateClaudeCommitResult(ExpectedAccountId.Value);
        _expectedClaudeSetupCommand = result.ClaudeCodeSetup?.Command ?? string.Empty;
        _host.EnqueueSubmission(result);
        return this;
    }

    internal InvocationScenario EnqueueClaudeCommitWithoutSetup()
    {
        ExpectedAccountId = QuotaAccountId.New();
        _host.EnqueueSubmission(AddAccountSubmissionResult.Committed(ExpectedAccountId.Value));
        return this;
    }

    internal int HoldSubmission()
    {
        _heldSubmission = new TaskCompletionSource<AddAccountSubmissionResult>();
        _lastHeldSubmission = _heldSubmission;
        _host.EnqueueSubmission(_ => _heldSubmission.Task);
        return 0;
    }

    internal void HoldClaudeCommitWithSetup()
    {
        ExpectedAccountId = QuotaAccountId.New();
        var result = InvocationFixtures.CreateClaudeCommitResult(ExpectedAccountId.Value);
        _expectedClaudeSetupCommand = result.ClaudeCodeSetup?.Command ?? string.Empty;
        _heldPrepared = result;
        HoldSubmission();
    }

    internal void CompletePreparedSubmission()
    {
        if (_heldPrepared is not { } result)
        {
            throw new InvalidOperationException("No prepared held submission exists.");
        }

        _heldPrepared = null;
        CompleteHeldSubmission(result);
    }

    internal void CompleteHeldSubmissionWithCommit()
    {
        ExpectedAccountId = QuotaAccountId.New();
        CompleteHeldSubmission(AddAccountSubmissionResult.Committed(ExpectedAccountId.Value));
    }

    internal void CompleteHeldSubmission(AddAccountSubmissionResult result)
    {
        if (_lastHeldSubmission is not { } held)
        {
            throw new InvalidOperationException("No held submission exists.");
        }

        held.SetResult(result);
    }

    public void Dispose()
    {
        _lifetime.Dispose();
        GC.SuppressFinalize(this);
    }

    internal async Task InitializeAsync(CancellationToken cancellationToken = default) =>
        _ = await _invocation.InitializeAsync(cancellationToken).ConfigureAwait(true);

    internal async Task RefreshAsync(CancellationToken cancellationToken = default) =>
        _ = await _invocation.RefreshAvailabilityAsync(cancellationToken).ConfigureAwait(true);

    internal async Task<AddAccountSubmissionOutcome?> ConfirmAsync(
        long? editorEpoch = null,
        CancellationToken cancellationToken = default) =>
        await _invocation
            .ConfirmAsync(editorEpoch ?? Epoch, cancellationToken)
            .ConfigureAwait(true);

    internal async Task<AddAccountSubmissionOutcome?> ConfirmWithLifetimeAsync(long? editorEpoch = null) =>
        await _invocation
            .ConfirmAsync(editorEpoch ?? Epoch, _lifetime.Token)
            .ConfigureAwait(true);

    internal void StartConfirm(long? editorEpoch = null) =>
        _pendingConfirm = _invocation.ConfirmAsync(editorEpoch ?? Epoch, CancellationToken.None);

    internal void StartConfirmWithLifetime(long? editorEpoch = null) =>
        _pendingConfirm = _invocation.ConfirmAsync(editorEpoch ?? Epoch, _lifetime.Token);

    internal async Task<AddAccountSubmissionOutcome?> AwaitConfirmAsync()
    {
        if (_pendingConfirm is not { } pending)
        {
            throw new InvalidOperationException("No pending confirmation exists.");
        }

        _pendingConfirm = null;
        return await pending.ConfigureAwait(true);
    }

    internal Task CancelLifetimeAsync() => _lifetime.CancelAsync();

    internal bool SelectCodex() => _invocation.Select(Codex);

    internal bool SelectClaude() => _invocation.Select(Claude);

    internal bool SelectOpenCode() => _invocation.Select(OpenCode);

    internal bool SelectAntigravity() => _invocation.Select(Antigravity);

    internal bool SelectUnknown() => _invocation.Select(new ProviderId("unknown"));

    internal bool Dismiss() => _invocation.Dismiss();

    internal bool CanSelect(string providerId) =>
        _invocation.State.Availability.FindOption(new ProviderId(providerId))?.CanSelect == true;

    internal string Reason(string providerId) =>
        _invocation.State.Availability.FindOption(new ProviderId(providerId))?.Reason ?? string.Empty;

    internal bool HasAppliedPhase(AddAccountFlowPhase phase)
    {
        for (var index = 0; index < _host.States.Count; index++)
        {
            if (_host.States[index].Phase == phase)
            {
                return true;
            }
        }

        return false;
    }

    internal bool HasAppliedFeedback(AddAccountFlowPhase phase, string feedback)
    {
        for (var index = 0; index < _host.States.Count; index++)
        {
            var state = _host.States[index];
            if (state.Phase == phase && state.Feedback == feedback)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class FakeInvocationHost : IAddAccountFlowHost
    {
        private readonly Queue<Func<CancellationToken, Task<AddAccountAvailability>>> _availability = new();
        private readonly Queue<Func<AddAccountSubmissionConfirmation, CancellationToken, Task<AddAccountSubmissionResult>>> _submissions = new();

        internal List<AddAccountFlowState> States { get; } = [];

        internal List<AddAccountSubmissionConfirmation> Submitted { get; } = [];

        internal int AvailabilityRequestCount { get; private set; }

        internal void EnqueueAvailability(AddAccountAvailability availability) =>
            _availability.Enqueue(_ => Task.FromResult(availability));

        internal void EnqueueAvailability(
            Func<CancellationToken, Task<AddAccountAvailability>> handler) =>
            _availability.Enqueue(handler);

        internal void EnqueueSubmission(AddAccountSubmissionResult result) =>
            _submissions.Enqueue((_, _) => Task.FromResult(result));

        internal void EnqueueSubmission(
            Func<CancellationToken, Task<AddAccountSubmissionResult>> handler) =>
            _submissions.Enqueue((_, cancellationToken) => handler(cancellationToken));

        public Task<AddAccountAvailability> GetAvailabilityAsync(CancellationToken cancellationToken)
        {
            AvailabilityRequestCount++;
            if (!_availability.TryDequeue(out var handler))
            {
                throw new InvalidOperationException("No queued availability result.");
            }

            return handler(cancellationToken);
        }

        public Task<AddAccountSubmissionResult> SubmitAsync(
            AddAccountSubmissionConfirmation confirmation,
            CancellationToken cancellationToken)
        {
            Submitted.Add(confirmation);
            if (!_submissions.TryDequeue(out var handler))
            {
                throw new InvalidOperationException("No queued submission result.");
            }

            return handler(confirmation, cancellationToken);
        }

        public void ApplyState(AddAccountFlowState state) => States.Add(state);
    }

    internal static class InvocationFixtures
    {
        private static readonly ProviderId Codex = new("codex");
        private static readonly ProviderId Claude = new("claude-code");
        private static readonly ProviderId OpenCode = new("opencode-go");
        private static readonly ProviderId Antigravity = new("antigravity");

        internal static AddAccountAvailability BuildAvailability(
            bool codex,
            bool claude,
            bool openCode,
            bool antigravity,
            string codexReason,
            string reason,
            string? antigravityReason,
            string? status,
            bool isReadOnly,
            bool antigravityOnly)
        {
            var codexEnabled = codex && !antigravityOnly;
            var claudeEnabled = claude && !antigravityOnly;
            var openCodeEnabled = openCode && !antigravityOnly;
            var options = new AddAccountProviderOption[]
            {
            CreateOption(
                Codex,
                "Codex",
                codexEnabled,
                codexEnabled
                    ? string.Empty
                    : codexReason.Length > 0
                        ? codexReason
                        : reason),
            CreateOption(Claude, "Claude Code", claudeEnabled, claudeEnabled ? string.Empty : reason),
            CreateOption(OpenCode, "OpenCode Go", openCodeEnabled, openCodeEnabled ? string.Empty : reason),
            CreateOption(
                Antigravity,
                "Antigravity",
                antigravity,
                antigravity ? string.Empty : antigravityReason ?? reason),
            };
            return new AddAccountAvailability(Array.AsReadOnly(options), status, isReadOnly);
        }

        internal static AddAccountSubmissionResult CreateClaudeCommitResult(QuotaAccountId accountId)
        {
            var configuration = new AccountConfiguration
            {
                AccountId = accountId.Value,
                ProviderId = "claude-code",
                Alias = "Synthetic Claude Code",
                Enabled = true,
                BindingKeyId = Guid.NewGuid(),
                BindingFingerprint = "synthetic-fingerprint",
                AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
                ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [ClaudeCodeProviderComposition.CaptureGenerationKey] = "11111111-1111-4111-8111-111111111111",
                    [ClaudeCodeProviderComposition.CaptureContextKey] = "22222222-2222-4222-8222-222222222222",
                    [ClaudeCodeProviderComposition.ConfigDirectoryKey] = @"C:\Synthetic\ClaudeConfig",
                },
            };
            var setup = ClaudeCodeSetupPresentation.Create(
                configuration,
                accountId,
                @"C:\App\BaboJUPulse.ClaudeCode.StatusLine.exe");
            return AddAccountSubmissionResult.Committed(accountId, setup);
        }

        private static AddAccountProviderOption CreateOption(
            ProviderId providerId,
            string displayName,
            bool canSelect,
            string reason) =>
            new(providerId, EnrollmentPresentation.Describe(providerId, displayName, "detail"), canSelect, reason);
    }
}
