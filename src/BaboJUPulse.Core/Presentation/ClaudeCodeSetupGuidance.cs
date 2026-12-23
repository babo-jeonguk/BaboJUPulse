namespace BaboJUPulse.Core.Presentation;

public enum ClaudeCodeSetupNextAction
{
    None,
    UseWindows,
    ChooseLayout,
    OpenFile,
    Copy,
    PasteInSettings,
    PasteInScript,
}

public enum ClaudeCodeSetupStage
{
    Waiting,
    Connected,
    UseWindows,
    ChooseLayout,
    OpenFile,
    Copy,
    OpenCopiedFile,
    PasteInSettings,
    PasteInScript,
}

/// <summary>
/// One guidance row for the current stage: the next action and the three step badges.
/// The single primary button follows from equality against <see cref="NextAction"/>.
/// </summary>
public readonly record struct ClaudeCodeSetupGuidance(
    ClaudeCodeSetupNextAction NextAction,
    ClaudeCodeSetupStepState Copy,
    ClaudeCodeSetupStepState Paste,
    ClaudeCodeSetupStepState Use)
{
    internal static ClaudeCodeSetupGuidance For(ClaudeCodeSetupStage stage) =>
        stage switch
        {
            ClaudeCodeSetupStage.Connected => new(
                ClaudeCodeSetupNextAction.None,
                ClaudeCodeSetupStepState.Done,
                ClaudeCodeSetupStepState.Done,
                ClaudeCodeSetupStepState.Done),
            ClaudeCodeSetupStage.UseWindows => new(
                ClaudeCodeSetupNextAction.UseWindows,
                ClaudeCodeSetupStepState.Done,
                ClaudeCodeSetupStepState.Done,
                ClaudeCodeSetupStepState.Current),
            ClaudeCodeSetupStage.ChooseLayout => new(
                ClaudeCodeSetupNextAction.ChooseLayout,
                ClaudeCodeSetupStepState.Current,
                ClaudeCodeSetupStepState.Pending,
                ClaudeCodeSetupStepState.Pending),
            ClaudeCodeSetupStage.OpenFile => new(
                ClaudeCodeSetupNextAction.OpenFile,
                ClaudeCodeSetupStepState.Pending,
                ClaudeCodeSetupStepState.Current,
                ClaudeCodeSetupStepState.Pending),
            ClaudeCodeSetupStage.Copy => new(
                ClaudeCodeSetupNextAction.Copy,
                ClaudeCodeSetupStepState.Current,
                ClaudeCodeSetupStepState.Pending,
                ClaudeCodeSetupStepState.Pending),
            ClaudeCodeSetupStage.OpenCopiedFile => new(
                ClaudeCodeSetupNextAction.OpenFile,
                ClaudeCodeSetupStepState.Done,
                ClaudeCodeSetupStepState.Current,
                ClaudeCodeSetupStepState.Pending),
            ClaudeCodeSetupStage.PasteInSettings => new(
                ClaudeCodeSetupNextAction.PasteInSettings,
                ClaudeCodeSetupStepState.Done,
                ClaudeCodeSetupStepState.Current,
                ClaudeCodeSetupStepState.Current),
            ClaudeCodeSetupStage.PasteInScript => new(
                ClaudeCodeSetupNextAction.PasteInScript,
                ClaudeCodeSetupStepState.Done,
                ClaudeCodeSetupStepState.Current,
                ClaudeCodeSetupStepState.Current),
            _ => new(
                ClaudeCodeSetupNextAction.None,
                ClaudeCodeSetupStepState.Pending,
                ClaudeCodeSetupStepState.Pending,
                ClaudeCodeSetupStepState.Pending),
        };
}
