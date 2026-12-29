using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class StartupRegistrationOperationHostTests
{
    private const string CurrentExecutable = @"C:\Apps\BaboJUPulse\BaboJUPulse.exe";
    private const string CurrentCommand = "\"C:\\Apps\\BaboJUPulse\\BaboJUPulse.exe\"";
    private const string StaleCommand = "\"C:\\Old\\BaboJUPulse.exe\"";

    [Fact]
    public async Task AbsentDefaultIsReadWithoutWriting()
    {
        var store = new FakeStartupRegistrationStore();
        using var host = CreateHost(store);

        var state = await host.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStatus.Absent, state.Status);
        Assert.Equal(1, store.ReadCount);
        Assert.Equal(0, store.WriteCount);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task EnableWritesTheExactQuotedCommandAndVerifiesTheObservedState()
    {
        var store = new FakeStartupRegistrationStore();
        using var host = CreateHost(store);

        var result = await EnableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Registered, result.ObservedState.Status);
        Assert.Equal(CurrentCommand, store.Value);
        Assert.Equal(1, store.WriteCount);
        Assert.Equal(3, store.ReadCount);
    }

    [Fact]
    public async Task EnableIsIdempotentWhenTheExactRegistrationIsAlreadyPresent()
    {
        var store = new FakeStartupRegistrationStore { Value = CurrentCommand };
        using var host = CreateHost(store);

        var result = await EnableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.AlreadySatisfied, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Registered, result.ObservedState.Status);
        Assert.Equal(0, store.WriteCount);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task DisableDeletesOnlyTheMatchingRegistrationAndVerifiesAbsence()
    {
        var store = new FakeStartupRegistrationStore { Value = CurrentCommand };
        using var host = CreateHost(store);

        var result = await DisableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Absent, result.ObservedState.Status);
        Assert.Null(store.Value);
        Assert.Equal(1, store.DeleteCount);
    }

    [Fact]
    public async Task DisableIsIdempotentWhenTheRegistrationIsAlreadyAbsent()
    {
        var store = new FakeStartupRegistrationStore();
        using var host = CreateHost(store);

        var result = await DisableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.AlreadySatisfied, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Absent, result.ObservedState.Status);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task EnableRejectsAStaleEntryAndRepairReplacesItExplicitly()
    {
        var store = new FakeStartupRegistrationStore { Value = StaleCommand };
        using var host = CreateHost(store);

        var enable = await EnableAsync(host);
        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, enable.Outcome);
        Assert.Equal(StartupRegistrationStatus.Stale, enable.ObservedState.Status);
        Assert.Equal(0, store.WriteCount);

        var repair = await RepairAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Succeeded, repair.Outcome);
        Assert.Equal(StartupRegistrationStatus.Registered, repair.ObservedState.Status);
        Assert.Equal(CurrentCommand, store.Value);
        Assert.Equal(1, store.WriteCount);
    }

    [Fact]
    public async Task StaleEntriesCanBeRemovedExplicitlyAndRepeatedRemovalIsIdempotent()
    {
        var store = new FakeStartupRegistrationStore { Value = StaleCommand };
        using var host = CreateHost(store);

        var removed = await RemoveStaleAsync(host);
        var repeated = await RemoveStaleAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Succeeded, removed.Outcome);
        Assert.Equal(StartupRegistrationOperationOutcome.AlreadySatisfied, repeated.Outcome);
        Assert.Null(store.Value);
        Assert.Equal(1, store.DeleteCount);
    }

    [Fact]
    public async Task DisableDoesNotDeleteAStaleAppOwnedEntry()
    {
        var store = new FakeStartupRegistrationStore { Value = StaleCommand };
        using var host = CreateHost(store);

        var result = await DisableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Stale, result.ObservedState.Status);
        Assert.Equal(StaleCommand, store.Value);
        Assert.Equal(0, store.DeleteCount);
    }

    [Theory]
    [InlineData("\"C:\\Other\\Other.exe\"")]
    [InlineData("\"C:\\Other\\BaboJUPulse.exe\" --background")]
    [InlineData("\"C:\\Other\\BaboJUPulse.exe")]
    [InlineData("C:\\Other\\BaboJUPulse.exe")]
    [InlineData("\"\\\\?\\C:\\Other\\BaboJUPulse.exe\"")]
    [InlineData("\"C:\\CON\\BaboJUPulse.exe\"")]
    [InlineData("\"C:\\Other\\BaboJUPulse.exe:stream\"")]
    [InlineData("\"C:\\Other\\BaboJUPulse.exe.\"")]
    public async Task ForeignOrMalformedValuesArePreservedAndNeverMutated(string value)
    {
        var store = new FakeStartupRegistrationStore { Value = value };
        using var host = CreateHost(store);

        var read = await host.ReadAsync(CancellationToken.None);
        var enable = await EnableAsync(host);
        var disable = await DisableAsync(host);
        var repair = await RepairAsync(host);
        var remove = await RemoveStaleAsync(host);

        Assert.Equal(StartupRegistrationStatus.Conflicting, read.Status);
        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, enable.Outcome);
        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, disable.Outcome);
        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, repair.Outcome);
        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, remove.Outcome);
        Assert.Equal(value, store.Value);
        Assert.Equal(0, store.WriteCount);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task AnUnexpectedRegistryValueKindIsTreatedAsMalformedAndPreserved()
    {
        var store = new FakeStartupRegistrationStore
        {
            ForcedReadStatus = StartupRegistrationStoreReadStatus.Malformed,
            Value = CurrentCommand,
        };
        using var host = CreateHost(store);

        var read = await host.ReadAsync(CancellationToken.None);
        var enable = await EnableAsync(host);

        Assert.Equal(StartupRegistrationStatus.Conflicting, read.Status);
        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, enable.Outcome);
        Assert.Equal(CurrentCommand, store.Value);
        Assert.Equal(0, store.WriteCount);
    }

    [Fact]
    public async Task AChangedObservedStateIsRejectedBeforeMutation()
    {
        var store = new FakeStartupRegistrationStore();
        using var host = CreateHost(store);
        var expected = await host.ReadAsync(CancellationToken.None);

        store.Value = CurrentCommand;
        var result = await host.EnableAsync(expected, CancellationToken.None);

        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Registered, result.ObservedState.Status);
        Assert.Equal(0, store.WriteCount);
    }

    [Fact]
    public async Task AChangedStaleCommandIsRejectedBeforeRepairOrRemoval()
    {
        var store = new FakeStartupRegistrationStore { Value = StaleCommand };
        using var host = CreateHost(store);
        var expected = await host.ReadAsync(CancellationToken.None);
        const string changedStaleCommand = "\"C:\\Other\\BaboJUPulse.exe\"";
        store.Value = changedStaleCommand;

        var repair = await host.RepairAsync(expected, CancellationToken.None);
        var remove = await host.RemoveStaleAsync(expected, CancellationToken.None);

        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, repair.Outcome);
        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, remove.Outcome);
        Assert.Equal(StartupRegistrationStatus.Stale, repair.ObservedState.Status);
        Assert.Equal(changedStaleCommand, repair.ObservedState.ObservedCommand);
        Assert.Equal(changedStaleCommand, store.Value);
        Assert.Equal(0, store.WriteCount);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task AChangedValueKindIsRejectedBeforeRepairOrRemoval()
    {
        var store = new FakeStartupRegistrationStore { Value = StaleCommand };
        using var host = CreateHost(store);
        var expected = await host.ReadAsync(CancellationToken.None);
        store.ForcedReadStatus = StartupRegistrationStoreReadStatus.Malformed;

        var repair = await host.RepairAsync(expected, CancellationToken.None);
        var remove = await host.RemoveStaleAsync(expected, CancellationToken.None);

        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, repair.Outcome);
        Assert.Equal(StartupRegistrationOperationOutcome.Rejected, remove.Outcome);
        Assert.Equal(StartupRegistrationStatus.Conflicting, repair.ObservedState.Status);
        Assert.Equal(StaleCommand, store.Value);
        Assert.Equal(0, store.WriteCount);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task AccessDeniedReadIsUnavailableAndCannotMutate()
    {
        var store = new FakeStartupRegistrationStore
        {
            ReadFailure = StartupRegistrationFailure.AccessDenied,
        };
        using var host = CreateHost(store);

        var read = await host.ReadAsync(CancellationToken.None);
        var enable = await EnableAsync(host);

        Assert.Equal(StartupRegistrationStatus.Unavailable, read.Status);
        Assert.Equal(StartupRegistrationFailure.AccessDenied, read.Failure);
        Assert.Equal(StartupRegistrationOperationOutcome.Failed, enable.Outcome);
        Assert.Equal(0, store.WriteCount);
    }

    [Fact]
    public async Task WriteFailureReportsTheUnchangedObservedState()
    {
        var store = new FakeStartupRegistrationStore
        {
            WriteFailure = StartupRegistrationFailure.StorageFailure,
        };
        using var host = CreateHost(store);

        var result = await EnableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Failed, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Absent, result.ObservedState.Status);
        Assert.Null(store.Value);
        Assert.Equal(1, store.WriteCount);
    }

    [Fact]
    public async Task DeleteFailureReportsTheStillRegisteredObservedState()
    {
        var store = new FakeStartupRegistrationStore
        {
            Value = CurrentCommand,
            DeleteFailure = StartupRegistrationFailure.AccessDenied,
        };
        using var host = CreateHost(store);

        var result = await DisableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Failed, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Registered, result.ObservedState.Status);
        Assert.Equal(CurrentCommand, store.Value);
        Assert.Equal(1, store.DeleteCount);
    }

    [Fact]
    public async Task DurableMutationWithoutVerificationIsDistinctFromFailure()
    {
        var store = new FakeStartupRegistrationStore
        {
            FailReadsAfterMutation = true,
        };
        using var host = CreateHost(store);

        var result = await EnableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.VerificationFailed, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Unavailable, result.ObservedState.Status);
        Assert.Equal(CurrentCommand, store.Value);
        Assert.Equal(1, store.WriteCount);
    }

    [Fact]
    public async Task CancellationBeforeTheMutationDoesNotWrite()
    {
        var store = new FakeStartupRegistrationStore
        {
            BlockReads = true,
            ObserveCancellation = true,
        };
        using var host = CreateHost(store);
        using var cancellation = new CancellationTokenSource();
        var expected = new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent);

        var enable = host.EnableAsync(expected, cancellation.Token);
        await store.EnteredRead;
        await cancellation.CancelAsync();
        var result = await enable;

        Assert.Equal(StartupRegistrationOperationOutcome.Canceled, result.Outcome);
        Assert.Equal(0, store.WriteCount);
        Assert.Null(store.Value);
    }

    [Fact]
    public async Task CancellationObservedAfterADurableWriteReportsTheObservedRegisteredState()
    {
        var store = new FakeStartupRegistrationStore { CancelAfterWrite = true };
        using var host = CreateHost(store);

        var result = await EnableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Registered, result.ObservedState.Status);
        Assert.Equal(CurrentCommand, store.Value);
    }

    [Fact]
    public async Task CancellationObservedAfterADurableDeleteReportsTheObservedAbsentState()
    {
        var store = new FakeStartupRegistrationStore
        {
            Value = CurrentCommand,
            CancelAfterDelete = true,
        };
        using var host = CreateHost(store);

        var result = await DisableAsync(host);

        Assert.Equal(StartupRegistrationOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(StartupRegistrationStatus.Absent, result.ObservedState.Status);
        Assert.Null(store.Value);
        Assert.Equal(1, store.DeleteCount);
    }

    [Fact]
    public async Task ConcurrentMutationsAreSerializedAndTheSecondObservesTheNewState()
    {
        var store = new FakeStartupRegistrationStore
        {
            BlockWrites = true,
            ObserveCancellation = false,
        };
        using var host = CreateHost(store);

        var first = EnableAsync(host);
        await store.EnteredWrite;
        var second = EnableAsync(host);

        Assert.False(second.IsCompleted);
        store.ReleaseWrite();
        var results = await Task.WhenAll(first, second);

        Assert.Equal(1, store.MaximumActiveCalls);
        Assert.Equal(1, store.WriteCount);
        Assert.Contains(results, result => result.Outcome == StartupRegistrationOperationOutcome.Succeeded);
        Assert.Contains(results, result => result.Outcome == StartupRegistrationOperationOutcome.AlreadySatisfied);
    }

    [Fact]
    public async Task StopIsBoundedRejectsNewAdmissionAndCompletesAfterAdmittedWorkEnds()
    {
        var store = new FakeStartupRegistrationStore
        {
            BlockWrites = true,
            ObserveCancellation = false,
        };
        using var host = CreateHost(store);

        var enable = Task.Run(() => EnableAsync(host));
        await store.EnteredWrite;
        var timedOut = await host.StopAsync(TimeSpan.Zero);
        var completion = host.Completion;
        var completedWhileAdmittedWorkRuns = completion.IsCompleted;

        Assert.True(timedOut);
        Assert.False(completedWhileAdmittedWorkRuns);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.ReadAsync(CancellationToken.None));

        store.ReleaseWrite();
        var result = await enable;
        await completion;

        Assert.Equal(StartupRegistrationOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(CurrentCommand, store.Value);
    }

    [Fact]
    public async Task CompletionRetainsOwnershipUntilAdmittedWorkActuallyEnds()
    {
        var store = new FakeStartupRegistrationStore
        {
            BlockWrites = true,
            ObserveCancellation = false,
        };
        using var host = CreateHost(store);
        var owner = new StubOwner();
        var releaseOwner = ReleaseAfterAsync(host.Completion, owner);

        var enable = Task.Run(() => EnableAsync(host));
        await store.EnteredWrite;
        _ = await host.StopAsync(TimeSpan.Zero);

        Assert.False(owner.IsDisposed);
        store.ReleaseWrite();
        _ = await enable;
        await releaseOwner;

        Assert.True(owner.IsDisposed);
    }

    [Fact]
    public async Task DisposingWhileAnOperationIsPendingDoesNotFaultOrReuseDisposedResources()
    {
        var store = new FakeStartupRegistrationStore
        {
            BlockWrites = true,
            ObserveCancellation = false,
        };
        var host = CreateHost(store);
        var enable = Task.Run(() => EnableAsync(host));
        await store.EnteredWrite;

        host.Dispose();
        store.ReleaseWrite();

        var result = await enable;
        await host.Completion;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.ReadAsync(CancellationToken.None));

        Assert.Equal(StartupRegistrationOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(CurrentCommand, store.Value);
    }

    [Fact]
    public async Task AnUnusableCurrentExecutableRejectsWritesButStillReadsAbsence()
    {
        var store = new FakeStartupRegistrationStore();
        using var host = new StartupRegistrationOperationHost(
            store,
            StartupRegistrationCommand.Create(executablePath: null));

        var read = await host.ReadAsync(CancellationToken.None);
        var enable = await EnableAsync(host);

        Assert.Equal(StartupRegistrationStatus.Absent, read.Status);
        Assert.Equal(StartupRegistrationOperationOutcome.Failed, enable.Outcome);
        Assert.Equal(0, store.WriteCount);
    }

    [Theory]
    [InlineData(@"\\?\C:\Apps\BaboJUPulse.exe")]
    [InlineData(@"C:\CON\BaboJUPulse.exe")]
    [InlineData(@"C:\Apps\BaboJUPulse.exe:stream")]
    public async Task AnUnsupportedCurrentExecutableCannotBeRegistered(string currentExecutable)
    {
        var store = new FakeStartupRegistrationStore();
        using var host = new StartupRegistrationOperationHost(
            store,
            StartupRegistrationCommand.Create(currentExecutable));

        var expected = await host.ReadAsync(CancellationToken.None);
        var enable = await host.EnableAsync(expected, CancellationToken.None);

        Assert.Equal(StartupRegistrationStatus.Absent, expected.Status);
        Assert.Equal(StartupRegistrationOperationOutcome.Failed, enable.Outcome);
        Assert.Equal(0, store.WriteCount);
    }

    private static StartupRegistrationOperationHost CreateHost(FakeStartupRegistrationStore store) =>
        new(store, StartupRegistrationCommand.Create(CurrentExecutable));

    private static async Task<StartupRegistrationOperationResult> EnableAsync(
        StartupRegistrationOperationHost host)
    {
        var state = await host.ReadAsync(CancellationToken.None);
        return await host.EnableAsync(state, CancellationToken.None);
    }

    private static async Task<StartupRegistrationOperationResult> DisableAsync(
        StartupRegistrationOperationHost host)
    {
        var state = await host.ReadAsync(CancellationToken.None);
        return await host.DisableAsync(state, CancellationToken.None);
    }

    private static async Task<StartupRegistrationOperationResult> RepairAsync(
        StartupRegistrationOperationHost host)
    {
        var state = await host.ReadAsync(CancellationToken.None);
        return await host.RepairAsync(state, CancellationToken.None);
    }

    private static async Task<StartupRegistrationOperationResult> RemoveStaleAsync(
        StartupRegistrationOperationHost host)
    {
        var state = await host.ReadAsync(CancellationToken.None);
        return await host.RemoveStaleAsync(state, CancellationToken.None);
    }

    private static async Task ReleaseAfterAsync(Task completion, StubOwner owner)
    {
        await completion;
        owner.Dispose();
    }

    private sealed class StubOwner : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }
}
