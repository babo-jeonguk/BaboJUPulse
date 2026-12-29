using System.Threading.Channels;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// Shows fake Settings windows. Like a modal window, a shown window keeps its opening call
/// waiting until it closes, so open it from <see cref="Task.Run(Action)"/>.
/// </summary>
internal sealed class FakeSettingsWindowHost : ISettingsWindowHost
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly Channel<FakeSettingsWindow> _shown = Channel.CreateUnbounded<FakeSettingsWindow>();

    /// <summary>Runs after a window exists and before it is offered.</summary>
    internal Action? BeforeOffer { get; set; }

    /// <summary>Runs before each action on the window thread, on the calling thread.</summary>
    internal Action? BeforeWindowThread { get; set; }

    internal int Offered { get; private set; }

    internal int Shown { get; private set; }

    internal SynchronizationContext? ShowContext { get; private set; }

    internal List<StartupConfirmationRequest> ConfirmationsWithoutWindow { get; } = [];

    public void Show(
        SettingsDraft draft,
        SettingsWindowActions actions,
        Func<ISettingsWindow, bool> mayShow)
    {
        using var window = new FakeSettingsWindow(draft, actions);
        Offered++;
        ShowContext = SynchronizationContext.Current;
        BeforeOffer?.Invoke();
        if (!mayShow(window))
        {
            return;
        }

        Shown++;
        Assert.True(_shown.Writer.TryWrite(window));
        window.WaitUntilClosed(Timeout);
    }

    public bool ConfirmStartupChange(StartupConfirmationRequest request)
    {
        ConfirmationsWithoutWindow.Add(request);
        return true;
    }

    public void RunOnWindowThread(Action action)
    {
        BeforeWindowThread?.Invoke();
        action();
    }

    internal async Task<FakeSettingsWindow> NextShownAsync() =>
        await _shown.Reader.ReadAsync().AsTask().WaitAsync(Timeout);
}

internal sealed class FakeSettingsWindow(SettingsDraft draft, SettingsWindowActions actions)
    : ISettingsWindow, IDisposable
{
    private readonly ManualResetEventSlim _closed = new(initialState: false);

    internal SettingsDraft Draft { get; } = draft;

    internal SettingsWindowActions Actions { get; } = actions;

    /// <summary>Every call that the window received, in order.</summary>
    internal List<string> Calls { get; } = [];

    internal bool RefuseBusy { get; set; }

    internal Action? OnFocus { get; set; }

    internal Action? OnBeginBusy { get; set; }

    internal Func<StartupConfirmationRequest, bool> OnConfirm { get; set; } = static _ => true;

    internal Action? OnCloseForShutdown { get; set; }

    public void Focus()
    {
        Calls.Add("focus");
        OnFocus?.Invoke();
    }

    public bool TryBeginBusy()
    {
        Calls.Add("begin busy");
        OnBeginBusy?.Invoke();
        return !RefuseBusy;
    }

    public void EndBusy(string? announcement) => Calls.Add($"end busy: {announcement}");

    public bool ConfirmStartupChange(StartupConfirmationRequest request)
    {
        Calls.Add($"confirm {request}");
        return OnConfirm(request);
    }

    public void CloseForShutdown()
    {
        Calls.Add("close for shutdown");
        OnCloseForShutdown?.Invoke();
        Close();
    }

    /// <summary>Closes the window as the user does.</summary>
    internal void Close() => _closed.Set();

    /// <summary>Requests Apply as the button does.</summary>
    internal Task ApplyAsync() => Actions.ApplyAsync().WaitAsync(SettingsTestContext.Timeout);

    internal void WaitUntilClosed(TimeSpan timeout) =>
        Assert.True(_closed.Wait(timeout), "The window was not closed.");

    public void Dispose() => _closed.Dispose();
}
