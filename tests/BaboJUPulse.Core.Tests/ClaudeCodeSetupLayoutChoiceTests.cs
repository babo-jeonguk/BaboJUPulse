using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupLayoutChoiceTests
{
    private const string Command =
        "C:/App/helpers/claude-code/BaboJUPulse.ClaudeCode.StatusLine.exe " +
        "--capture 11111111-1111-4111-8111-111111111111 " +
        "--context 22222222-2222-4222-8222-222222222222";

    [Fact]
    public void ChoosingALayoutUpdatesTheSessionGuideAndResetsCopyProgress()
    {
        var setup = ClaudeCodeSetupPresentation.Unavailable with
        {
            IsAvailable = true,
            Command = Command,
            SettingsPath = "settings.json",
        };
        var session = new ClaudeCodeSetupSession(setup);
        var chose = session.ChooseLayout(ClaudeCodeSetupLayout.EmptyFile);
        Assert.Equal(ClaudeCodeSetupLayout.EmptyFile, chose.LayoutChoice);
        _ = session.MarkCopied();
        Assert.True(session.Guide.IsCopied);

        var changed = session.ChooseLayout(ClaudeCodeSetupLayout.HasSettings);
        Assert.Equal(ClaudeCodeSetupLayout.HasSettings, changed.LayoutChoice);
        Assert.False(changed.IsCopied);
    }
}
