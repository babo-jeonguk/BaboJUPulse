using System.IO;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Locates the Claude Code status line helper that ships beside the app. Claude Code runs
/// it; the app only names its path.
/// </summary>
internal static class BundledClaudeHelper
{
    internal static string? FindPath()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "helpers",
            "claude-code",
            ClaudeCodeHelperCommand.HelperFileName);
        return File.Exists(path) ? path : null;
    }
}
