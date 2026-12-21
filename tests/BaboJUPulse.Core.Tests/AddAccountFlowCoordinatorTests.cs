using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class AddAccountFlowCoordinatorTests
{
    [Fact]
    public async Task InitializesFirstEnabledChoiceAndSwitchesWithFreshMonotonicEpochs()
    {
        using var scenario = new InvocationScenario().EnqueueAvailability(
            antigravity: false,
            antigravityReason: "Already added");

        await scenario.InitializeAsync();

        Assert.Equal(AddAccountFlowPhase.Editing, scenario.Phase);
        Assert.Equal("codex", scenario.SelectedProvider);
        Assert.Equal(1, scenario.Epoch);
        Assert.Equal(4, scenario.OptionCount);
        Assert.Equal(AddAccountFlowPhase.Loading, scenario.AppliedStates[0].Phase);

        Assert.True(scenario.SelectClaude());
        Assert.Equal("claude-code", scenario.SelectedProvider);
        Assert.Equal(2, scenario.Epoch);

        var beforeSame = scenario.AppliedStateCount;
        Assert.True(scenario.SelectClaude());
        Assert.Equal(beforeSame, scenario.AppliedStateCount);
        Assert.Equal(2, scenario.Epoch);

        Assert.True(scenario.SelectCodex());
        Assert.Equal("codex", scenario.SelectedProvider);
        Assert.Equal(3, scenario.Epoch);
        Assert.Equal([1L, 2L, 3L], scenario.AppliedStates
            .Where(item => item.Phase == AddAccountFlowPhase.Editing)
            .Select(item => item.EditorEpoch)
            .Distinct()
            .ToArray());
        Assert.False(scenario.SelectAntigravity());
        Assert.False(scenario.SelectUnknown());
        Assert.Equal("codex", scenario.SelectedProvider);
        Assert.Equal(3, scenario.Epoch);
        Assert.Equal(0, scenario.SubmitCount);
    }

    [Fact]
    public async Task UnavailableOrReadOnlyCollectionShowsRecoveryWithoutEditorOrSubmission()
    {
        const string recovery = "The saved account collection needs recovery.";
        using var scenario = new InvocationScenario().EnqueueAvailability(
            codex: false,
            claude: false,
            openCode: false,
            antigravity: false,
            reason: AddAccountAvailabilityProjector.ReadOnlyCollectionReason,
            status: recovery,
            isReadOnly: true);

        await scenario.InitializeAsync();

        Assert.Equal(AddAccountFlowPhase.Unavailable, scenario.Phase);
        Assert.Null(scenario.SelectedProvider);
        Assert.True(scenario.AvailabilityIsReadOnly);
        Assert.Equal(recovery, scenario.Feedback);
        Assert.True(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(0, scenario.SubmitCount);
    }

    [Fact]
    public async Task ConfirmRechecksEligibilitySubmitsExactConfirmationOnceAndClosesOnCommit()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueCommit();
        await scenario.InitializeAsync();

        var outcome = await scenario.ConfirmAsync();

        Assert.Equal(AddAccountSubmissionOutcome.Committed, outcome);
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(scenario.ExpectedAccountId, scenario.CommittedAccountId);
        Assert.Equal(1, scenario.SubmitCount);
        Assert.Equal(2, scenario.AvailabilityRequestCount);
        Assert.True(scenario.HasAppliedPhase(AddAccountFlowPhase.Checking));
        Assert.True(scenario.HasAppliedPhase(AddAccountFlowPhase.Committing));
    }

    [Fact]
    public async Task StaleEpochAndDuplicateConfirmAreIgnoredWithoutSecondFetchOrSubmission()
    {
        using var scenario = new InvocationScenario().EnqueueAvailability();
        var pending = scenario.HoldAvailability();
        scenario.EnqueueCommit();
        await scenario.InitializeAsync();

        Assert.Null(await scenario.ConfirmAsync(99));
        Assert.Equal(0, scenario.SubmitCount);
        scenario.StartConfirm();
        Assert.Equal(AddAccountFlowPhase.Checking, scenario.Phase);
        Assert.False(scenario.SelectClaude());
        Assert.Null(await scenario.ConfirmAsync());
        Assert.Equal(2, scenario.AvailabilityRequestCount);

        scenario.CompleteHeldAvailability(pending);

        Assert.Equal(AddAccountSubmissionOutcome.Committed, await scenario.AwaitConfirmAsync());
        Assert.Equal(1, scenario.SubmitCount);
        Assert.Null(await scenario.ConfirmAsync());
        Assert.Equal(1, scenario.SubmitCount);
    }

    [Fact]
    public async Task SelectionLostDuringConfirmRefreshSelectsFallbackWithoutSubmittingAnyProvider()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability(
                codex: false,
                codexReason: AddAccountAvailabilityProjector.AccountLimitReason);
        await scenario.InitializeAsync();

        var outcome = await scenario.ConfirmAsync();

        Assert.Equal(AddAccountSubmissionOutcome.NoEligibleTarget, outcome);
        Assert.Equal(AddAccountFlowPhase.Editing, scenario.Phase);
        Assert.Equal("claude-code", scenario.SelectedProvider);
        Assert.Equal(2, scenario.Epoch);
        Assert.Contains("Codex", scenario.Feedback, StringComparison.Ordinal);
        Assert.Contains(
            AddAccountAvailabilityProjector.AccountLimitReason,
            scenario.Feedback,
            StringComparison.Ordinal);
        Assert.Equal(0, scenario.SubmitCount);
    }

    [Fact]
    public async Task BackgroundRefreshAppliesLatestRevisionAndAnnouncesLostSelection()
    {
        const string recovery = "The saved account collection needs recovery.";
        using var scenario = new InvocationScenario().EnqueueAvailability();
        var stale = scenario.HoldAvailability();
        var latest = scenario.HoldAvailability();
        await scenario.InitializeAsync();

        var first = scenario.RefreshAsync();
        var second = scenario.RefreshAsync();
        scenario.CompleteHeldAvailability(
            latest,
            codex: false,
            claude: false,
            openCode: false,
            antigravity: false,
            codexReason: AddAccountAvailabilityProjector.ReadOnlyCollectionReason,
            reason: AddAccountAvailabilityProjector.ReadOnlyCollectionReason,
            status: recovery,
            isReadOnly: true);
        await second;

        Assert.Equal(AddAccountFlowPhase.Unavailable, scenario.Phase);
        Assert.Null(scenario.SelectedProvider);
        Assert.Equal(2, scenario.Epoch);
        Assert.True(scenario.AvailabilityIsReadOnly);
        Assert.Equal(recovery, scenario.AvailabilityStatus);
        Assert.Contains(
            AddAccountAvailabilityProjector.ReadOnlyCollectionReason,
            scenario.Feedback,
            StringComparison.Ordinal);

        scenario.CompleteHeldAvailability(stale);
        await first;

        Assert.Equal(AddAccountFlowPhase.Unavailable, scenario.Phase);
        Assert.True(scenario.AvailabilityIsReadOnly);
        Assert.Equal(0, scenario.SubmitCount);
    }

    [Fact]
    public async Task BackgroundRefreshDoesNotEnableFromStaleResultWhenConfirmFetchesLatest()
    {
        using var scenario = new InvocationScenario().EnqueueAvailability();
        var background = scenario.HoldAvailability();
        scenario.EnqueueAvailability().EnqueueCommit();
        await scenario.InitializeAsync();

        var staleRefresh = scenario.RefreshAsync();
        var outcome = await scenario.ConfirmAsync();
        scenario.CompleteHeldAvailability(
            background,
            codex: false,
            claude: false,
            openCode: false,
            antigravity: false,
            status: "Stale stale result.",
            isReadOnly: true);
        await staleRefresh;

        Assert.Equal(AddAccountSubmissionOutcome.Committed, outcome);
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(scenario.ExpectedAccountId, scenario.CommittedAccountId);
        Assert.Equal(1, scenario.SubmitCount);
    }

    [Fact]
    public async Task RefreshEnablingPreviouslyDisabledChoiceDoesNotStealSelectionOrResetEpoch()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability(antigravity: false, antigravityReason: "Already added")
            .EnqueueAvailability(antigravity: true);
        await scenario.InitializeAsync();

        await scenario.RefreshAsync();

        Assert.Equal(AddAccountFlowPhase.Editing, scenario.Phase);
        Assert.Equal("codex", scenario.SelectedProvider);
        Assert.Equal(1, scenario.Epoch);
        Assert.True(scenario.CanSelect("antigravity"));
    }

    [Fact]
    public async Task ReturningFromUnavailableChoosesFreshEditorEpochForNewlyEnabledChoice()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability(
                codex: false,
                claude: false,
                openCode: false,
                antigravity: false,
                reason: AddAccountAvailabilityProjector.AccountLimitReason,
                status: "Limit reached.")
            .EnqueueAvailability(antigravity: true, antigravityOnly: true);

        await scenario.InitializeAsync();
        Assert.Equal(AddAccountFlowPhase.Unavailable, scenario.Phase);
        Assert.Equal(0, scenario.Epoch);

        await scenario.RefreshAsync();

        Assert.Equal(AddAccountFlowPhase.Editing, scenario.Phase);
        Assert.Equal("antigravity", scenario.SelectedProvider);
        Assert.Equal(1, scenario.Epoch);
        Assert.Null(scenario.Feedback);
    }

    [Fact]
    public async Task DismissWhileCheckingCancelsBeforeAdmissionWithoutSubmission()
    {
        using var scenario = new InvocationScenario().EnqueueAvailability();
        var pending = scenario.HoldAvailability();
        scenario.EnqueueCommit();
        await scenario.InitializeAsync();

        scenario.StartConfirm();
        Assert.Equal(AddAccountFlowPhase.Checking, scenario.Phase);
        Assert.True(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        scenario.CompleteHeldAvailability(pending);

        Assert.Equal(AddAccountSubmissionOutcome.Cancelled, await scenario.AwaitConfirmAsync());
        Assert.Equal(0, scenario.SubmitCount);
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
    }

    [Fact]
    public async Task SelectionRefreshAndDismissNeverSubmitBeforeExplicitConfirmation()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability();
        await scenario.InitializeAsync();
        Assert.True(scenario.SelectClaude());
        Assert.True(scenario.SelectCodex());
        await scenario.RefreshAsync();
        Assert.Equal(0, scenario.SubmitCount);
        Assert.True(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(0, scenario.SubmitCount);
        Assert.Null(await scenario.ConfirmAsync(1));
        Assert.Equal(0, scenario.SubmitCount);
    }

    [Fact]
    public async Task DismissWhileLoadingSuppressesLateRecoveryNotice()
    {
        using var scenario = new InvocationScenario();
        var pending = scenario.HoldAvailability();

        var initialization = scenario.InitializeAsync();
        Assert.True(scenario.Dismiss());
        scenario.CompleteHeldAvailability(
            pending,
            codex: false,
            claude: false,
            openCode: false,
            antigravity: false,
            status: "Late recovery message.",
            isReadOnly: true);
        await initialization;

        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Null(scenario.Feedback);
        Assert.False(scenario.HasAppliedPhase(AddAccountFlowPhase.Unavailable));
    }

    [Fact]
    public async Task CancelledSubmissionKeepsInvocationOpenOnlyAfterRefreshedAvailability()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueCancelled()
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueCommit();
        await scenario.InitializeAsync();

        var cancelled = await scenario.ConfirmAsync();

        Assert.Equal(AddAccountSubmissionOutcome.Cancelled, cancelled);
        Assert.Equal(AddAccountFlowPhase.Editing, scenario.Phase);
        Assert.Equal(1, scenario.Epoch);
        Assert.Contains("cancelled", scenario.Feedback, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, scenario.SubmitCount);

        var retried = await scenario.ConfirmAsync();

        Assert.Equal(AddAccountSubmissionOutcome.Committed, retried);
        Assert.Equal(2, scenario.SubmitCount);
    }

    [Fact]
    public async Task FailedSubmissionRefreshesAndRequiresExplicitRetryWithExactCapturedConfirmation()
    {
        const string failure = "The local configuration could not be updated.";
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueFailed(failure)
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueCommit();
        await scenario.InitializeAsync();

        var failed = await scenario.ConfirmAsync();

        Assert.Equal(AddAccountSubmissionOutcome.Failed, failed);
        Assert.Equal(AddAccountFlowPhase.Editing, scenario.Phase);
        Assert.Equal("codex", scenario.SelectedProvider);
        Assert.Equal(failure, scenario.Feedback);
        Assert.Equal(1, scenario.SubmitCount);

        var committed = await scenario.ConfirmAsync();

        Assert.Equal(AddAccountSubmissionOutcome.Committed, committed);
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(scenario.ExpectedAccountId, scenario.CommittedAccountId);
        Assert.Equal(2, scenario.SubmitCount);
    }

    [Fact]
    public async Task CleanupIncompleteReloadsStateBlocksRetryAndKeepsRecoveryGuidance()
    {
        const string cleanup = "The account operation did not clean up all local or protected state.";
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueCleanupIncomplete(cleanup)
            .EnqueueAvailability();
        await scenario.InitializeAsync();

        var outcome = await scenario.ConfirmAsync();

        Assert.Equal(AddAccountSubmissionOutcome.CleanupIncomplete, outcome);
        Assert.Equal(AddAccountFlowPhase.Unavailable, scenario.Phase);
        Assert.Null(scenario.SelectedProvider);
        Assert.Equal(2, scenario.Epoch);
        Assert.Contains(cleanup, scenario.Feedback, StringComparison.Ordinal);
        Assert.Null(await scenario.ConfirmAsync(1));
        Assert.Null(await scenario.ConfirmAsync(2));
        Assert.Equal(1, scenario.SubmitCount);
    }

    [Fact]
    public async Task DismissDuringFailureRequeryIsDeferredUntilFailureIsPresented()
    {
        const string failure = "Retryable failure.";
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueFailed(failure);
        var requery = scenario.HoldAvailability();
        await scenario.InitializeAsync();

        scenario.StartConfirm();
        Assert.Equal(AddAccountFlowPhase.Checking, scenario.Phase);
        Assert.False(scenario.Dismiss());
        scenario.CompleteHeldAvailability(requery);
        _ = await scenario.AwaitConfirmAsync();

        Assert.Equal(AddAccountFlowPhase.Editing, scenario.Phase);
        Assert.Equal(failure, scenario.Feedback);
        Assert.True(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
    }

    [Fact]
    public async Task DismissDuringCleanupRequeryIsDeferredUntilRecoveryGuidanceIsPresented()
    {
        const string cleanup = "Local protected cleanup is incomplete; retry removal before re-enrolling.";
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueCleanupIncomplete(cleanup);
        var requery = scenario.HoldAvailability();
        await scenario.InitializeAsync();

        scenario.StartConfirm();
        Assert.False(scenario.Dismiss());
        scenario.CompleteHeldAvailability(requery);
        _ = await scenario.AwaitConfirmAsync();

        Assert.Equal(AddAccountFlowPhase.Unavailable, scenario.Phase);
        Assert.Contains(cleanup, scenario.Feedback, StringComparison.Ordinal);
        Assert.True(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
    }

    [Fact]
    public async Task DismissDuringCommittingIsDeferredUntilResultWithoutSubmittingAgain()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability();
        scenario.HoldSubmission();
        await scenario.InitializeAsync();

        scenario.StartConfirm();
        Assert.Equal(AddAccountFlowPhase.Committing, scenario.Phase);
        Assert.False(scenario.SelectClaude());
        Assert.False(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Committing, scenario.Phase);
        Assert.Equal(1, scenario.SubmitCount);

        scenario.CompleteHeldSubmissionWithCommit();

        Assert.Equal(AddAccountSubmissionOutcome.Committed, await scenario.AwaitConfirmAsync());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(scenario.ExpectedAccountId, scenario.CommittedAccountId);
        Assert.True(scenario.Dismiss());
        Assert.Equal(1, scenario.SubmitCount);
    }

    [Fact]
    public async Task CommittedResultRemainsCommittedWhenLifetimeCancellationArrivesBeforeSettlement()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability();
        scenario.HoldSubmission();
        await scenario.InitializeAsync();

        scenario.StartConfirmWithLifetime();
        Assert.Equal(AddAccountFlowPhase.Committing, scenario.Phase);
        await scenario.CancelLifetimeAsync();
        Assert.False(scenario.Dismiss());
        scenario.CompleteHeldSubmissionWithCommit();

        Assert.Equal(AddAccountSubmissionOutcome.Committed, await scenario.AwaitConfirmAsync());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(scenario.ExpectedAccountId, scenario.CommittedAccountId);
    }

    [Fact]
    public async Task DismissDuringCommittingClaudeCommitStillPresentsSetupBeforeClosing()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability();
        scenario.HoldClaudeCommitWithSetup();
        await scenario.InitializeAsync();
        Assert.True(scenario.SelectClaude());
        scenario.StartConfirm();
        Assert.Equal(AddAccountFlowPhase.Committing, scenario.Phase);
        Assert.False(scenario.Dismiss());
        scenario.CompletePreparedSubmission();

        Assert.Equal(AddAccountSubmissionOutcome.Committed, await scenario.AwaitConfirmAsync());
        Assert.Equal(AddAccountFlowPhase.ClaudeSetup, scenario.Phase);
        Assert.True(scenario.ClaudeSetupAvailable);
        Assert.Equal(scenario.ExpectedAccountId, scenario.CommittedAccountId);
        Assert.True(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(1, scenario.SubmitCount);
    }

    [Fact]
    public async Task DismissDuringCommittingCleanupIncompleteStillPresentsRecoveryBeforeClosing()
    {
        const string cleanup = "Local cleanup remains incomplete; retry removal before re-enrolling.";
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability()
            .EnqueueAvailability();
        scenario.HoldSubmission();
        await scenario.InitializeAsync();
        scenario.StartConfirm();
        Assert.False(scenario.Dismiss());
        scenario.CompleteHeldSubmission(AddAccountSubmissionResult.CleanupIncomplete(cleanup));

        Assert.Equal(AddAccountSubmissionOutcome.CleanupIncomplete, await scenario.AwaitConfirmAsync());
        Assert.Equal(AddAccountFlowPhase.Unavailable, scenario.Phase);
        Assert.Contains(cleanup, scenario.Feedback, StringComparison.Ordinal);
        Assert.True(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(1, scenario.SubmitCount);
    }

    [Fact]
    public async Task ClaudeCodeCommitShowsSetupFromReturnedAccountIdAndClosingSetupDoesNotRepeatEnrollment()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability();
        scenario.EnqueueClaudeCommitWithSetup();
        await scenario.InitializeAsync();
        Assert.True(scenario.SelectClaude());

        var outcome = await scenario.ConfirmAsync(2);

        Assert.Equal(AddAccountSubmissionOutcome.Committed, outcome);
        Assert.Equal(AddAccountFlowPhase.ClaudeSetup, scenario.Phase);
        Assert.Equal(scenario.ExpectedAccountId, scenario.CommittedAccountId);
        Assert.True(scenario.ClaudeSetupAvailable);
        Assert.True(scenario.LastCommitCarriesExpectedClaudeSetup);
        Assert.Contains("--capture", scenario.ClaudeSetupTemplate, StringComparison.Ordinal);
        Assert.Null(scenario.SelectedProvider);
        Assert.Equal(3, scenario.Epoch);
        Assert.True(scenario.Dismiss());
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(1, scenario.SubmitCount);
    }

    [Fact]
    public async Task ClaudeCodeCommitWithoutSetupEntersTypedUnavailableSetup()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailability();
        scenario.EnqueueClaudeCommitWithoutSetup();
        await scenario.InitializeAsync();
        Assert.True(scenario.SelectClaude());

        await scenario.ConfirmAsync(2);

        Assert.Equal(AddAccountFlowPhase.ClaudeSetup, scenario.Phase);
        Assert.False(scenario.ClaudeSetupAvailable);
        Assert.Equal(
            ClaudeCodeSetupPresentation.UnavailableTemplateMessage,
            scenario.ClaudeSetupUnavailableMessage);
        Assert.Equal(string.Empty, scenario.ClaudeSetupTemplate);
    }

    [Theory]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, false, false, true, true)]
    public async Task OtherCommittedProvidersCloseWindowWithoutSetupScreen(
        bool codex,
        bool claude,
        bool openCode,
        bool antigravity,
        bool antigravityOnly)
    {
        var provider = openCode
            ? "opencode-go"
            : antigravity
                ? "antigravity"
                : "codex";
        using var scenario = new InvocationScenario()
            .EnqueueAvailability(
                codex: codex,
                claude: claude,
                openCode: openCode,
                antigravity: antigravity,
                antigravityOnly: antigravityOnly)
            .EnqueueAvailability(
                codex: codex,
                claude: claude,
                openCode: openCode,
                antigravity: antigravity,
                antigravityOnly: antigravityOnly)
            .EnqueueCommit();
        await scenario.InitializeAsync();
        Assert.Equal(provider, scenario.SelectedProvider);

        var outcome = await scenario.ConfirmAsync();

        Assert.Equal(AddAccountSubmissionOutcome.Committed, outcome);
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(scenario.ExpectedAccountId, scenario.CommittedAccountId);
        Assert.False(scenario.ClaudeSetupAvailable);
        Assert.Equal(1, scenario.SubmitCount);
    }

    [Fact]
    public async Task CancelledAvailabilityRequestClosesBeforeAdmissionWithoutWrite()
    {
        using var scenario = new InvocationScenario()
            .EnqueueAvailability()
            .EnqueueAvailabilityThatCancels()
            .EnqueueCommit();
        await scenario.InitializeAsync();

        var outcome = await scenario.ConfirmWithLifetimeAsync();

        Assert.Equal(AddAccountSubmissionOutcome.Cancelled, outcome);
        Assert.Equal(AddAccountFlowPhase.Closed, scenario.Phase);
        Assert.Equal(0, scenario.SubmitCount);
    }

    [Fact]
    public async Task DisplayNamesAndOptionOrderRemainStable()
    {
        using var scenario = new InvocationScenario().EnqueueAvailability(
            antigravity: false,
            antigravityReason: "Already added");
        await scenario.InitializeAsync();

        Assert.Equal(["Codex", "Claude Code", "OpenCode Go", "Antigravity"], scenario.SelectedDisplayNames);
        Assert.Equal(["codex", "claude-code", "opencode-go", "antigravity"], scenario.OptionProviderIds);
        Assert.False(scenario.CanSelect("antigravity"));
        Assert.Equal("Already added", scenario.Reason("antigravity"));
    }

    [Fact]
    public void ClaudeSetupUnavailableFactoryProducesNoTemplate()
    {
        Assert.False(ClaudeCodeSetupPresentation.Unavailable.IsAvailable);
        Assert.Equal(string.Empty, ClaudeCodeSetupPresentation.Unavailable.CommandTemplate);
        Assert.Equal(
            "Account added; setup command unavailable.",
            ClaudeCodeSetupPresentation.Unavailable.UnavailableMessage);
    }
}
