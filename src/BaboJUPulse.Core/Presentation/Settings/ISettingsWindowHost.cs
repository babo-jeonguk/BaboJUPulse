namespace BaboJUPulse.Core.Presentation.Settings;

public interface ISettingsWindowHost
{
    /// <summary>
    /// Offers the new window to <paramref name="mayShow"/> first. Returns when the window has closed,
    /// or at once when it was refused.
    /// </summary>
    void Show(SettingsDraft draft, SettingsWindowActions actions, Func<ISettingsWindow, bool> mayShow);

    /// <summary>For a change while no Settings window is open.</summary>
    bool ConfirmStartupChange(StartupConfirmationRequest request);

    /// <summary>
    /// Runs at once when the caller is on the window thread, otherwise later. Does nothing when that
    /// thread is shutting down.
    /// </summary>
    void RunOnWindowThread(Action action);
}

/// <summary>Call it on the thread that owns the window.</summary>
public interface ISettingsWindow
{
    /// <summary>Brings the open discard prompt to the front, or the window if there is none.</summary>
    void Focus();

    /// <summary>Returns false if the window cannot be frozen now.</summary>
    bool TryBeginBusy();

    void EndBusy(string? announcement);

    bool ConfirmStartupChange(StartupConfirmationRequest request);

    /// <summary>Does not ask about staged changes.</summary>
    void CloseForShutdown();
}

/// <param name="PreviewAccountOrder">Shows the staged account order in the popup.</param>
/// <param name="ApplyAsync">The window stays open.</param>
public sealed record SettingsWindowActions(
    Action<IReadOnlyList<Guid>> PreviewAccountOrder,
    Func<Task> ApplyAsync,
    Func<bool> IsStopping);
