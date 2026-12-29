using System.Collections.Concurrent;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Presentation.Enrollment.Discovery;

namespace BaboJUPulse.Core.Tests;

public sealed class EnrollmentDiscoveryFieldTests
{
    private const string First = @"C:\First\codex.exe";
    private const string Second = @"C:\Second\codex.exe";
    private const string Manual = @"D:\Manual\codex.exe";

    [Fact]
    public async Task UniqueCandidatePrefillsOnlyAnUntouchedFieldAndReportsTargetChange()
    {
        var editor = new EditorRecorder(Source(First));

        await editor.Field.ActivateAsync();
        await editor.Field.ActivateAsync();

        editor.AssertRendered(new Shown(First, [], ClearsConsent: true));
        Assert.Equal(1, editor.Inspections(First));
    }

    [Theory]
    [InlineData(Manual)]
    [InlineData(" ")]
    public async Task AnInitialTargetIsNeverLookedUp(string initialText)
    {
        var editor = new EditorRecorder(Source(First), initialText);

        await editor.Field.ActivateAsync();

        editor.AssertRendered();
        Assert.Empty(editor.Source.Inspections);
    }

    [Fact]
    public async Task ADisabledLookupStillReportsTargetChanges()
    {
        var shown = new List<EnrollmentDiscoveryChange>();
        var field = new EnrollmentDiscoveryField(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source: null,
            shown.Add);

        await field.ActivateAsync();
        Assert.Empty(shown);

        field.Edit(Manual);
        Assert.True(Assert.Single(shown).InvalidateConsent);
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("browse")]
    [InlineData("edit and clear")]
    [InlineData("browse the same text")]
    public async Task LateUniqueResultNeverOverwritesAnExplicitTarget(string change)
    {
        var editor = new EditorRecorder(Source(First));
        var late = await editor.CompleteLookupWithoutPublishingAsync();

        switch (change)
        {
            case "browse":
                editor.Field.Browse(Manual);
                break;
            case "browse the same text":
                editor.Field.Browse(string.Empty);
                break;
            default:
                editor.Field.Edit(Manual);
                break;
        }

        if (change == "edit and clear")
        {
            editor.Field.Edit(string.Empty);
        }

        var shown = editor.Shown.Count;
        await late.PublishAsync();
        await editor.Field.ActivateAsync();

        Assert.Equal(shown, editor.Shown.Count);
        Assert.Equal(1, editor.Inspections(First));
    }

    [Fact]
    public async Task EveryEffectiveEditInvalidatesConsentAndTheSameTextDoesNothing()
    {
        var editor = new EditorRecorder(Source(First));

        editor.Field.Edit(null);
        editor.Field.Edit(string.Empty);
        editor.AssertRendered();
        await editor.Field.ActivateAsync();

        editor.Field.Edit(First);
        editor.Field.Browse(First);
        editor.Field.Edit(Manual);
        editor.Field.Edit(Manual.ToUpperInvariant());
        editor.Field.Edit(null);

        editor.AssertRendered(
            new Shown(First, [], ClearsConsent: true),
            new Shown(Manual, [], ClearsConsent: true),
            new Shown(Manual.ToUpperInvariant(), [], ClearsConsent: true),
            new Shown(string.Empty, [], ClearsConsent: true));
    }

    [Fact]
    public async Task MultipleCandidatesRemainAnExplicitChoiceAndApplyOnlyAListedCandidate()
    {
        var editor = new EditorRecorder(Source(First, Second));

        await editor.Field.ActivateAsync();
        editor.AssertRendered(new Shown(string.Empty, [First, Second], ClearsConsent: false));

        editor.Field.Choose(null);
        editor.Field.Choose(@"C:\Elsewhere\codex.exe");
        editor.Field.Choose(Second.ToUpperInvariant());
        Assert.Single(editor.Shown);

        editor.Field.Choose(Second);
        editor.Field.Choose(First);
        editor.AssertRendered(
            new Shown(string.Empty, [First, Second], ClearsConsent: false),
            new Shown(Second, [], ClearsConsent: true));
    }

    [Theory]
    [InlineData(Manual, true)]
    [InlineData("", false)]
    public async Task AnExplicitTargetHidesTheChoices(string path, bool clearsConsent)
    {
        var editor = new EditorRecorder(Source(First, Second));
        await editor.Field.ActivateAsync();

        editor.Field.Browse(path);

        editor.AssertRendered(
            new Shown(string.Empty, [First, Second], ClearsConsent: false),
            new Shown(path, [], clearsConsent));
    }

    [Fact]
    public async Task CancellationRejectsALateResultAndAllowsAFreshRunOnReturn()
    {
        var editor = new EditorRecorder(Source(First));
        var late = await editor.CompleteLookupWithoutPublishingAsync();

        editor.Field.Cancel();
        await late.PublishAsync();
        editor.AssertRendered();

        await editor.Field.ActivateAsync();
        editor.AssertRendered(new Shown(First, [], ClearsConsent: true));
    }

    [Fact]
    public async Task ReactivationReplacesTheOutstandingRunWithoutLosingControlOfTheNewOne()
    {
        var source = new HeldDiscoverySource(Source(First));
        var editor = new EditorRecorder(source);
        var first = editor.Field.ActivateAsync();
        var second = editor.Field.ActivateAsync();
        var (firstHold, secondHold) = (source.Holds[0], source.Holds[1]);
        Assert.True(firstHold.Token.IsCancellationRequested);

        // The replaced run ends while the newer one is outstanding, so its cleanup must leave
        // the newer run under the field's control.
        firstHold.Release();
        await first;
        Assert.False(secondHold.Token.IsCancellationRequested);
        editor.Field.Cancel();
        Assert.True(secondHold.Token.IsCancellationRequested);

        secondHold.Release();
        await second;
        editor.AssertRendered();
    }

    [Fact]
    public async Task ACanceledRunKeepsItsTokenUsableUntilItUnwinds()
    {
        var source = new HeldDiscoverySource(Source(First));
        var editor = new EditorRecorder(source);
        var run = editor.Field.ActivateAsync();
        var hold = source.Holds[0];

        editor.Field.Cancel();
        Assert.True(hold.Token.WaitHandle.WaitOne(TimeSpan.Zero));

        hold.Release();
        await run;
        Assert.Throws<ObjectDisposedException>(() => hold.Token.WaitHandle);
    }

    [Fact]
    public async Task ACompleteEmptyResultSettlesTheFieldAndLeavesManualEntry()
    {
        var editor = new EditorRecorder(Source());

        await editor.Field.ActivateAsync();
        var inspections = editor.Source.Inspections.Count;
        await editor.Field.ActivateAsync();

        Assert.Equal(inspections, editor.Source.Inspections.Count);
        editor.AssertRendered();
        editor.Field.Edit(Manual);
        editor.AssertRendered(new Shown(Manual, [], ClearsConsent: true));
    }

    [Fact]
    public async Task AnIncompleteResultIsNeverPrefilledAndTheNextActivationLooksAgain()
    {
        var source = Source(First);
        source.SetEnvironment("PATH", @"C:\First;C:\Second");
        source.ThrowOn(@"C:\Second", new IOException("Injected metadata failure."));
        var editor = new EditorRecorder(source);

        await editor.Field.ActivateAsync();
        editor.AssertRendered();

        source.SetEnvironment("PATH", @"C:\First");
        await editor.Field.ActivateAsync();
        editor.AssertRendered(new Shown(First, [], ClearsConsent: true));
    }

    [Fact]
    public async Task AnExpectedSourceFailureCanRetryOnTheNextActivation()
    {
        var source = new HeldDiscoverySource(Source(First))
        {
            EnvironmentFailure = new InvalidOperationException("Injected environment failure."),
        };
        var editor = new EditorRecorder(source);
        await editor.Field.ActivateAsync();
        editor.AssertRendered();

        source.EnvironmentFailure = null;
        var retry = editor.Field.ActivateAsync();
        source.Holds[0].Release();
        await retry;

        editor.AssertRendered(new Shown(First, [], ClearsConsent: true));
    }

    [Fact]
    public async Task AnUnrequestedCancellationNeedsAnExplicitCancelBeforeARetry()
    {
        var source = new HeldDiscoverySource(Source(First))
        {
            EnvironmentFailure = new OperationCanceledException("Injected cancellation."),
        };
        var editor = new EditorRecorder(source);
        await editor.Field.ActivateAsync();
        source.EnvironmentFailure = null;

        await editor.Field.ActivateAsync();
        Assert.Empty(source.Holds);

        editor.Field.Cancel();
        var retry = editor.Field.ActivateAsync();
        source.Holds[0].Release();
        await retry;
        editor.AssertRendered(new Shown(First, [], ClearsConsent: true));
    }

    [Fact]
    public async Task AnUnexpectedFailureFaultsTheRunWithoutPublishing()
    {
        var failure = new TimeoutException("Injected unexpected failure.");
        var editor = new EditorRecorder(new HeldDiscoverySource(Source(First)) { EnvironmentFailure = failure });

        var thrown = await Assert.ThrowsAsync<TimeoutException>(editor.Field.ActivateAsync);

        Assert.Same(failure, thrown);
        editor.AssertRendered();
        editor.Field.Edit(Manual);
        editor.AssertRendered(new Shown(Manual, [], ClearsConsent: true));
    }

    [Fact]
    public async Task ADetachedEditorNeverRendersAgain()
    {
        var editor = new EditorRecorder(Source(First, Second), codexHome: string.Empty);
        var late = await editor.CompleteLookupWithoutPublishingAsync();

        editor.Field.Detach();
        editor.Field.Detach();
        await late.PublishAsync();
        await editor.Field.ActivateAsync();
        editor.Field.Edit(Manual);
        editor.Field.Browse(Manual);
        editor.Field.Choose(First);
        editor.Field.EditCodexHome(@"C:\Home");
        editor.Field.Cancel();

        editor.AssertRendered();
        Assert.Equal(1, editor.Inspections(First));
    }

    [Fact]
    public async Task AddCodexHomeChangesOnlyInvalidateConsent()
    {
        var editor = new EditorRecorder(Source(First, Second), codexHome: @"C:\Home");

        editor.Field.EditCodexHome(@"C:\Home");
        editor.AssertRendered();
        editor.Field.EditCodexHome(null);
        editor.Field.EditCodexHome(string.Empty);
        await editor.Field.ActivateAsync();
        editor.Field.EditCodexHome(@"C:\Other");

        editor.AssertRendered(
            new Shown(string.Empty, [], ClearsConsent: true),
            new Shown(string.Empty, [First, Second], ClearsConsent: false),
            new Shown(string.Empty, [First, Second], ClearsConsent: true));
    }

    [Fact]
    public void AnEditorWithoutACodexHomeIgnoresHomeEdits()
    {
        var editor = new EditorRecorder(Source(First));

        editor.Field.EditCodexHome(@"C:\Home");

        editor.AssertRendered();
        Assert.Throws<ArgumentException>(() => new EnrollmentDiscoveryField(
            EnrollmentDiscoveryTarget.AntigravityExecutable,
            source: null,
            _ => { },
            initialCodexHome: string.Empty));
    }

    private static FakeDiscoverySource Source(params string[] executables)
    {
        var source = new FakeDiscoverySource { CurrentDirectory = @"C:\Work" };
        source.SetEnvironment("PATH", @"C:\First;C:\Second");
        foreach (var executable in executables)
        {
            source.AddDirectory(executable[..executable.LastIndexOf('\\')]);
            source.AddFile(executable);
        }

        return source;
    }

    private sealed record Shown(string Text, string[] Choices, bool ClearsConsent);

    private sealed class EditorRecorder
    {
        private readonly HeldDiscoverySource? _held;

        internal EditorRecorder(
            FakeDiscoverySource source,
            string? initialText = null,
            string? codexHome = null)
        {
            Source = source;
            Field = CreateField(source, initialText, codexHome);
        }

        internal EditorRecorder(HeldDiscoverySource source)
        {
            _held = source;
            Source = source.Inner;
            Field = CreateField(source, initialText: null, codexHome: null);
        }

        internal EnrollmentDiscoveryField Field { get; }

        internal FakeDiscoverySource Source { get; }

        internal List<EnrollmentDiscoveryChange> Shown { get; } = [];

        internal int Inspections(string path) => Source.InspectCount(path);

        internal void AssertRendered(params Shown[] expected)
        {
            Assert.Equal(expected.Length, Shown.Count);
            foreach (var (want, got) in expected.Zip(Shown))
            {
                Assert.Equal(want.Text, got.Text);
                Assert.Equal(want.Choices, got.Choices);
                Assert.Equal(want.ClearsConsent, got.InvalidateConsent);
            }
        }

        /// <summary>
        /// Lets the lookup succeed while its continuation still waits for the owner context,
        /// like a dispatcher that is busy with an edit or a teardown.
        /// </summary>
        internal async Task<LatePublication> CompleteLookupWithoutPublishingAsync()
        {
            Assert.Null(_held);
            var owner = new QueuedContext();
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Source.InspectionsHeldBy = held.Task;
            var run = owner.Invoke(Field.ActivateAsync);
            held.SetResult();
            await owner.WaitForPostAsync();
            return new LatePublication(owner, run);
        }

        private EnrollmentDiscoveryField CreateField(
            IEnrollmentDiscoverySource source,
            string? initialText,
            string? codexHome) =>
            new(
                EnrollmentDiscoveryTarget.CodexExecutable,
                source,
                change => Shown.Add(change),
                initialText,
                codexHome);
    }

    private sealed class LatePublication(QueuedContext owner, Task run)
    {
        internal async Task PublishAsync()
        {
            owner.RunPosted();
            await run.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }

    /// <summary>A serialized owner context whose posted work runs only when the test says so.</summary>
    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posted = new();
        private readonly TaskCompletionSource _arrived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void Post(SendOrPostCallback d, object? state)
        {
            _posted.Enqueue((d, state));
            _arrived.TrySetResult();
        }

        internal Task Invoke(Func<Task> start)
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try
            {
                return start();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }

        internal Task WaitForPostAsync() => _arrived.Task.WaitAsync(TimeSpan.FromSeconds(30));

        internal void RunPosted()
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try
            {
                while (_posted.TryDequeue(out var work))
                {
                    work.Callback(work.State);
                }
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }
    }

    /// <summary>
    /// Holds the first inspection of each run until the test releases it, and ignores
    /// cancellation like a slow metadata call.
    /// </summary>
    private sealed class HeldDiscoverySource(FakeDiscoverySource inner) : IEnrollmentDiscoverySource
    {
        internal FakeDiscoverySource Inner { get; } = inner;

        internal List<Hold> Holds { get; } = [];

        internal Exception? EnvironmentFailure { get; set; }

        public string? GetEnvironmentVariable(string name) =>
            EnvironmentFailure is { } failure ? throw failure : Inner.GetEnvironmentVariable(name);

        public string? GetCurrentDirectory() => Inner.GetCurrentDirectory();

        public async ValueTask<EnrollmentDiscoveryPathStatus> InspectAsync(
            string path,
            EnrollmentDiscoveryPathKind kind,
            CancellationToken cancellationToken)
        {
            if (Holds.All(hold => hold.Token != cancellationToken))
            {
                var hold = new Hold(cancellationToken);
                Holds.Add(hold);
                await hold.Released;
            }

            return await Inner.InspectAsync(path, kind, CancellationToken.None);
        }
    }

    private sealed class Hold(CancellationToken token)
    {
        private readonly TaskCompletionSource _released =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal CancellationToken Token { get; } = token;

        internal Task Released => _released.Task;

        internal void Release() => _released.TrySetResult();
    }
}
