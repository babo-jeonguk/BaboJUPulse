using BaboJUPulse.Core.Presentation.Settings;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsCloseWorkflowTests
{
    [Fact]
    public void CleanOrdinaryDismissalAllowsCloseWithoutPrompt()
    {
        var harness = new Harness();

        Assert.False(harness.Workflow.RequestWindowDismiss(isDirty: false, isBusy: false));
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.True(harness.Workflow.CanBeginBusy);
        Assert.Equal(0, harness.PostedCount);
        Assert.Equal(0, harness.PromptQueuedCount);
        Assert.Equal(0, harness.ShowPromptCount);
        Assert.Equal(0, harness.CloseOwnerCount);
    }

    [Fact]
    public void DirtyDismissQueuesAsyncPromptAndVetoReturnsToIdle()
    {
        var harness = new Harness
        {
            ShowPromptResult = () => false,
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Equal(SettingsCloseState.PromptQueued, harness.Workflow.State);
        Assert.False(harness.Workflow.CanBeginBusy);
        Assert.Equal(1, harness.PromptQueuedCount);
        Assert.Equal(1, harness.PostedCount);
        Assert.Equal(0, harness.ShowPromptCount);

        harness.RunNext();

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.True(harness.Workflow.CanBeginBusy);
        Assert.Equal(1, harness.ShowPromptCount);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.False(harness.LastPromptEndedConsent);
        Assert.Equal(0, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
    }

    [Fact]
    public void PromptConsentClosesOnceAndConsumesPermission()
    {
        var harness = new Harness();
        var firstConsume = false;
        var secondConsume = true;
        harness.CloseOwnerAction = () =>
        {
            firstConsume = harness.Workflow.ConsumeAuthorizedClose();
            secondConsume = harness.Workflow.ConsumeAuthorizedClose();
            harness.Workflow.MarkClosed();
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();

        Assert.True(firstConsume);
        Assert.False(secondConsume);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.True(harness.LastPromptEndedConsent);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
        Assert.Equal(["queued", "post", "prompt", "ended", "close-owner"], harness.Events);
    }

    [Fact]
    public void RepeatAfterNoAsksAgainAndCanConsent()
    {
        var harness = new Harness
        {
            ShowPromptResult = () => false,
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(2, harness.ShowPromptCount);
        Assert.Equal(2, harness.PromptEndedCount);
        Assert.Equal(0, harness.CloseOwnerCount);

        harness.ShowPromptResult = () => true;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();

        Assert.Equal(3, harness.ShowPromptCount);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.False(harness.Workflow.CanBeginBusy);
    }

    [Fact]
    public void DuplicateDismissWhileQueuedOrOpenIsBlockedWithoutSecondPrompt()
    {
        var harness = new Harness();
        harness.ShowPromptResult = () =>
        {
            Assert.Equal(SettingsCloseState.PromptOpen, harness.Workflow.State);
            Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
            Assert.Equal(SettingsCloseState.PromptOpen, harness.Workflow.State);
            Assert.Equal(0, harness.PostedCount);
            Assert.Equal(1, harness.PromptQueuedCount);
            Assert.Equal(1, harness.ShowPromptCount);
            return false;
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Equal(1, harness.PostedCount);
        Assert.Equal(1, harness.PromptQueuedCount);
        harness.RunNext();

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(1, harness.ShowPromptCount);
        Assert.Equal(1, harness.PromptQueuedCount);
    }

    [Fact]
    public void PostFailureOrThrowAbandonsQueueAndAllowsRetry()
    {
        var harness = new Harness
        {
            PostResult = false,
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(1, harness.PromptQueuedCount);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.False(harness.LastPromptEndedConsent);
        Assert.Equal(0, harness.ShowPromptCount);
        Assert.Equal(0, harness.CloseOwnerCount);

        harness.PostResult = true;
        harness.ThrowOnPost = true;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(2, harness.PromptEndedCount);
        Assert.Equal(0, harness.CloseOwnerCount);

        harness.ThrowOnPost = false;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Equal(SettingsCloseState.PromptQueued, harness.Workflow.State);
        harness.RunNext();
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(1, harness.CloseOwnerCount);
    }

    [Fact]
    public void RecheckFailureAbandonsQueuedPromptWithoutShowing()
    {
        var harness = new Harness();
        harness.CanShowPrompt = () => false;

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(0, harness.ShowPromptCount);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.False(harness.LastPromptEndedConsent);
        Assert.Equal(0, harness.CloseOwnerCount);

        harness.CanShowPrompt = () => true;
        harness.ShowPromptResult = () => false;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(1, harness.ShowPromptCount);
        Assert.Equal(2, harness.PromptEndedCount);
    }

    [Fact]
    public void PromptExceptionLeavesNoPermissionAndAllowsRetry()
    {
        var harness = new Harness
        {
            ShowPromptResult = () => throw new InvalidOperationException("prompt failed"),
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.False(harness.LastPromptEndedConsent);
        Assert.Equal(0, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());

        harness.ShowPromptResult = () => true;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(1, harness.CloseOwnerCount);
    }

    [Fact]
    public void ShutdownBeforeQueuedPromptShowsInvalidatesGenerationAndClosesOnce()
    {
        var harness = new Harness();

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.Workflow.BeginShutdown();

        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.True(harness.Workflow.IsStoppingOrClosed);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(0, harness.DismissCount);
        Assert.Equal(0, harness.ShowPromptCount);

        harness.RunNext();
        Assert.Equal(0, harness.ShowPromptCount);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(0, harness.PromptEndedCount);

        harness.Workflow.BeginShutdown();
        Assert.Equal(1, harness.CloseOwnerCount);
        harness.Workflow.MarkClosed();
        Assert.False(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.Workflow.BeginShutdown();
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShutdownDuringOpenPromptDismissesWithoutConsentAndClosesAfterUnwind(bool promptConsent)
    {
        var harness = new Harness();
        harness.ShowPromptResult = () =>
        {
            harness.Events.Add("show-start");
            harness.Workflow.BeginShutdown();
            harness.Events.Add("show-end");
            return promptConsent;
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();

        Assert.Equal(
            ["queued", "post", "prompt", "show-start", "dismiss", "show-end", "close-owner"],
            harness.Events);
        Assert.Equal(1, harness.DismissCount);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(0, harness.PromptEndedCount);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
    }

    [Fact]
    public void ShutdownAfterPromptVetoClosesOnceAndIsIdempotent()
    {
        var harness = new Harness
        {
            ShowPromptResult = () => false,
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(1, harness.PromptEndedCount);

        harness.Workflow.BeginShutdown();
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(0, harness.DismissCount);

        harness.Workflow.BeginShutdown();
        harness.Workflow.MarkClosed();
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false) is false);
        Assert.Equal(1, harness.CloseOwnerCount);
    }

    [Fact]
    public void ShutdownDuringConsentCallbackClosesOnceAfterPrompt()
    {
        var harness = new Harness();
        harness.PromptEndedAction = consent =>
        {
            if (consent)
            {
                harness.Workflow.BeginShutdown();
                harness.Workflow.BeginShutdown();
            }
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();

        Assert.Equal(1, harness.PromptEndedCount);
        Assert.True(harness.LastPromptEndedConsent);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(0, harness.DismissCount);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
    }

    [Fact]
    public void PromptQueuedHookExceptionAbandonsQueueRestoresIdleAndAllowsRetry()
    {
        var harness = new Harness();
        harness.PromptQueuedAction = () => throw new InvalidOperationException("queued hook failed");

        Assert.Throws<InvalidOperationException>(() =>
            harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.True(harness.Workflow.CanBeginBusy);
        Assert.Equal(1, harness.PromptQueuedCount);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.False(harness.LastPromptEndedConsent);
        Assert.Equal(0, harness.PostedCount);
        Assert.Equal(0, harness.ShowPromptCount);
        Assert.Equal(0, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());

        harness.PromptQueuedAction = null;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(1, harness.CloseOwnerCount);
    }

    [Fact]
    public void UnexpectedPostExceptionAbandonsQueueAndAllowsRetry()
    {
        var harness = new Harness
        {
            UnexpectedPostException = new ArgumentException("unexpected post failure"),
        };

        Assert.Throws<ArgumentException>(() =>
            harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.False(harness.LastPromptEndedConsent);
        Assert.Equal(0, harness.PostedCount);
        Assert.Equal(0, harness.ShowPromptCount);
        Assert.Equal(0, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());

        harness.UnexpectedPostException = null;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(1, harness.CloseOwnerCount);
    }

    [Fact]
    public void CanShowPromptExceptionAbandonsQueuedPromptAndAllowsRetry()
    {
        var harness = new Harness
        {
            CanShowPrompt = () => throw new InvalidOperationException("recheck failed"),
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Throws<InvalidOperationException>(harness.RunNext);

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(0, harness.ShowPromptCount);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.False(harness.LastPromptEndedConsent);
        Assert.Equal(0, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());

        harness.CanShowPrompt = () => true;
        harness.ShowPromptResult = () => false;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(1, harness.ShowPromptCount);
        Assert.Equal(2, harness.PromptEndedCount);
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
    }

    [Fact]
    public void UnexpectedPromptExceptionCleansPromptStateAndAllowsRetry()
    {
        var harness = new Harness
        {
            ShowPromptResult = () => throw new ArgumentException("prompt crashed"),
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Throws<ArgumentException>(harness.RunNext);

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.True(harness.Workflow.CanBeginBusy);
        Assert.Equal(1, harness.ShowPromptCount);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.False(harness.LastPromptEndedConsent);
        Assert.Equal(0, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());

        harness.ShowPromptResult = () => true;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(1, harness.CloseOwnerCount);
    }

    [Fact]
    public void UnexpectedPromptExceptionDuringShutdownClosesOwnerAndRethrows()
    {
        var harness = new Harness();
        harness.ShowPromptResult = () =>
        {
            harness.Workflow.BeginShutdown();
            throw new ArgumentException("prompt crashed after stop");
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Throws<ArgumentException>(harness.RunNext);

        Assert.Equal(1, harness.DismissCount);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(0, harness.PromptEndedCount);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
    }

    [Fact]
    public void PromptEndedConsentHookExceptionStillClosesOnceAndResetsPermission()
    {
        var harness = new Harness();
        harness.PromptEndedAction = _ => throw new InvalidOperationException("ended hook failed");

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Throws<InvalidOperationException>(harness.RunNext);

        Assert.Equal(1, harness.PromptEndedCount);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
    }

    [Fact]
    public void PromptEndedVetoHookExceptionLeavesIdleAndAllowsRetry()
    {
        var harness = new Harness
        {
            ShowPromptResult = () => false,
            PromptEndedAction = _ => throw new InvalidOperationException("ended hook failed"),
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.Throws<InvalidOperationException>(harness.RunNext);

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(1, harness.PromptEndedCount);
        Assert.Equal(0, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());

        harness.PromptEndedAction = null;
        harness.ShowPromptResult = () => true;
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(1, harness.CloseOwnerCount);
    }

    [Fact]
    public void ShutdownReentryDuringOwnerCloseCallbackDoesNotCloseTwice()
    {
        var harness = new Harness();
        harness.CloseOwnerAction = () =>
        {
            harness.Workflow.BeginShutdown();
            harness.Workflow.BeginShutdown();
            Assert.Equal(1, harness.CloseOwnerCount);
            harness.Workflow.MarkClosed();
        };

        harness.Workflow.BeginShutdown();

        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShutdownCloseFailureOrVetoAllowsLaterRetry(bool throwClose)
    {
        var harness = new Harness();
        harness.CloseOwnerAction = () =>
        {
            if (throwClose)
            {
                throw new InvalidOperationException("owner close failed");
            }
        };

        harness.Workflow.BeginShutdown();

        Assert.Equal(SettingsCloseState.Stopping, harness.Workflow.State);
        Assert.True(harness.Workflow.IsStoppingOrClosed);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());

        harness.CloseOwnerAction = null;
        harness.Workflow.BeginShutdown();

        Assert.Equal(2, harness.CloseOwnerCount);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());

        harness.Workflow.BeginShutdown();
        Assert.Equal(2, harness.CloseOwnerCount);
    }

    [Fact]
    public void ExplicitCancelClosesDirtyWithoutPromptAndConsumesPermission()
    {
        var harness = new Harness();
        var firstConsume = false;
        var secondConsume = true;
        harness.CloseOwnerAction = () =>
        {
            firstConsume = harness.Workflow.ConsumeAuthorizedClose();
            secondConsume = harness.Workflow.ConsumeAuthorizedClose();
            harness.Workflow.MarkClosed();
        };

        harness.Workflow.RequestExplicitCancel(isDirty: true, isBusy: false);

        Assert.True(firstConsume);
        Assert.False(secondConsume);
        Assert.Equal(1, harness.CloseOwnerCount);
        Assert.Equal(0, harness.PromptQueuedCount);
        Assert.Equal(0, harness.PostedCount);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
    }

    [Fact]
    public void ExplicitCancelResetsPermissionOrClosesInFinally()
    {
        var harness = new Harness();
        var firstConsume = false;
        harness.CloseOwnerAction = () =>
        {
            firstConsume = harness.Workflow.ConsumeAuthorizedClose();
        };

        harness.Workflow.RequestExplicitCancel(isDirty: true, isBusy: false);

        Assert.True(firstConsume);
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
        Assert.Equal(1, harness.CloseOwnerCount);

        harness.CloseOwnerAction = () => throw new InvalidOperationException("close failed");
        harness.Workflow.RequestExplicitCancel(isDirty: true, isBusy: false);
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.False(harness.Workflow.ConsumeAuthorizedClose());
        Assert.Equal(2, harness.CloseOwnerCount);

        harness.CloseOwnerAction = null;
        harness.Workflow.RequestExplicitCancel(isDirty: true, isBusy: false);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
        Assert.Equal(3, harness.CloseOwnerCount);
    }

    [Fact]
    public void ExplicitCancelBlocksWhileBusyOrConfirming()
    {
        var harness = new Harness();
        harness.Workflow.RequestExplicitCancel(isDirty: true, isBusy: true);
        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(0, harness.CloseOwnerCount);

        harness.ShowPromptResult = () =>
        {
            harness.Workflow.RequestExplicitCancel(isDirty: true, isBusy: false);
            Assert.Equal(SettingsCloseState.PromptOpen, harness.Workflow.State);
            Assert.Equal(0, harness.CloseOwnerCount);
            return false;
        };
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.Workflow.RequestExplicitCancel(isDirty: true, isBusy: false);
        Assert.Equal(SettingsCloseState.PromptQueued, harness.Workflow.State);
        Assert.Equal(0, harness.CloseOwnerCount);
        harness.RunNext();

        Assert.Equal(SettingsCloseState.Idle, harness.Workflow.State);
        Assert.Equal(0, harness.CloseOwnerCount);
    }

    [Fact]
    public void CanBeginBusyIsLimitedToIdleAcrossPromptAndTerminalStates()
    {
        var harness = new Harness();
        Assert.True(harness.Workflow.CanBeginBusy);
        harness.ShowPromptResult = () =>
        {
            Assert.False(harness.Workflow.CanBeginBusy);
            Assert.Equal(SettingsCloseState.PromptOpen, harness.Workflow.State);
            return false;
        };

        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        Assert.False(harness.Workflow.CanBeginBusy);
        harness.RunNext();
        Assert.True(harness.Workflow.CanBeginBusy);

        harness.ShowPromptResult = () => true;
        harness.CloseOwnerAction = () =>
        {
            Assert.False(harness.Workflow.CanBeginBusy);
            harness.Workflow.MarkClosed();
        };
        Assert.True(harness.Workflow.RequestWindowDismiss(isDirty: true, isBusy: false));
        harness.RunNext();
        Assert.False(harness.Workflow.CanBeginBusy);
        Assert.Equal(SettingsCloseState.Closed, harness.Workflow.State);
    }

    private sealed class Harness
    {
        private readonly Queue<Action> _posted = new();

        internal Harness()
        {
            SettingsCloseWorkflow? workflow = null;
            workflow = new SettingsCloseWorkflow(
                action =>
                {
                    Events.Add("post");
                    if (UnexpectedPostException is { } unexpected)
                    {
                        throw unexpected;
                    }

                    if (ThrowOnPost)
                    {
                        throw new InvalidOperationException("post failed");
                    }

                    if (!PostResult)
                    {
                        return false;
                    }

                    _posted.Enqueue(action);
                    return true;
                },
                () => CanShowPrompt(),
                () =>
                {
                    Events.Add("prompt");
                    ShowPromptCount++;
                    return ShowPromptResult();
                },
                () =>
                {
                    Events.Add("dismiss");
                    DismissCount++;
                },
                () =>
                {
                    Events.Add("close-owner");
                    CloseOwnerCount++;
                    if (CloseOwnerAction is { } action)
                    {
                        action();
                    }
                    else
                    {
                        workflow?.MarkClosed();
                    }
                },
                () =>
                {
                    Events.Add("queued");
                    PromptQueuedCount++;
                    PromptQueuedAction?.Invoke();
                },
                consent =>
                {
                    Events.Add("ended");
                    PromptEndedCount++;
                    LastPromptEndedConsent = consent;
                    PromptEndedAction?.Invoke(consent);
                });
            Workflow = workflow;
        }

        internal SettingsCloseWorkflow Workflow { get; }

        internal List<string> Events { get; } = [];

        internal int PostedCount => _posted.Count;

        internal int PromptQueuedCount { get; private set; }

        internal int ShowPromptCount { get; private set; }

        internal int DismissCount { get; private set; }

        internal int CloseOwnerCount { get; private set; }

        internal int PromptEndedCount { get; private set; }

        internal bool? LastPromptEndedConsent { get; private set; }

        internal bool PostResult { get; set; } = true;

        internal bool ThrowOnPost { get; set; }

        internal Exception? UnexpectedPostException { get; set; }

        internal Action? PromptQueuedAction { get; set; }

        internal Func<bool> CanShowPrompt { get; set; } = () => true;

        internal Func<bool?> ShowPromptResult { get; set; } = () => true;

        internal Action? CloseOwnerAction { get; set; }

        internal Action<bool>? PromptEndedAction { get; set; }

        internal void RunNext()
        {
            Assert.True(_posted.Count > 0, "No prompt callback was posted.");
            _posted.Dequeue().Invoke();
        }
    }
}
