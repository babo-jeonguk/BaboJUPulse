using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>Shows the Settings window and its startup confirmation.</summary>
public interface ISettingsWindowHost
{
    /// <summary>
    /// Creates a window for the draft and offers it to <paramref name="mayShow"/>. If it is
    /// accepted, shows it and returns when it has closed. Otherwise it is never shown.
    /// </summary>
    void Show(SettingsDraft draft, SettingsWindowActions actions, Func<ISettingsWindow, bool> mayShow);

    /// <summary>Asks for the startup change while no Settings window is open.</summary>
    bool ConfirmStartupChange(StartupConfirmationRequest request);

    /// <summary>
    /// Runs the action on the thread that owns the windows: at once if the caller is on it,
    /// otherwise later. Does nothing if that thread is shutting down.
    /// </summary>
    void RunOnWindowThread(Action action);
}

/// <summary>One open Settings window. Call it on the thread that owns the window.</summary>
public interface ISettingsWindow
{
    /// <summary>Brings the open discard prompt to the front, or the window if there is none.</summary>
    void Focus();

    /// <summary>Freezes the window for an Apply. Returns false if it cannot be frozen now.</summary>
    bool TryBeginBusy();

    /// <summary>Ends an Apply and announces its result, if there is one.</summary>
    void EndBusy(string? announcement);

    /// <summary>Asks for the startup change on top of this window.</summary>
    bool ConfirmStartupChange(StartupConfirmationRequest request);

    /// <summary>Closes the window without asking about staged changes.</summary>
    void CloseForShutdown();
}

/// <summary>What a Settings window can ask for while it is open.</summary>
/// <param name="PreviewAccountOrder">Shows the staged account order in the popup.</param>
/// <param name="ApplyAsync">Applies the staged changes. The window stays open.</param>
/// <param name="IsStopping">Whether Settings is shutting down now.</param>
public sealed record SettingsWindowActions(
    Action<IReadOnlyList<Guid>> PreviewAccountOrder,
    Func<Task> ApplyAsync,
    Func<bool> IsStopping);
