using System.IO;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// Turns the inherited environment into the one a usage read gets. Ported from TasteCode
/// (Apache-2.0) limits.ts and cli-runtime.ts, conduit (MIT) claude-sdk-env.ts,
/// codex-minibar (Apache-2.0) claude.rs, and CodexBar (MIT) ClaudeCLISession.swift; see
/// THIRD_PARTY_NOTICES.md.
/// </summary>
internal static class ClaudeCodeChildEnvironment
{
    internal const string ConfigDirectoryVariable = "CLAUDE_CONFIG_DIR";

    /// <summary>
    /// Variables that would replace the folder's own sign-in or route it elsewhere, and
    /// variables of another runtime that would load into the child.
    /// </summary>
    private static readonly string[] Removed =
    [
        "ANTHROPIC_API_KEY",
        "ANTHROPIC_AUTH_TOKEN",
        "ANTHROPIC_PROFILE",
        "ANTHROPIC_BASE_URL",
        "ANTHROPIC_CUSTOM_HEADERS",
        "ANTHROPIC_MODEL",
        "ANTHROPIC_DEFAULT_OPUS_MODEL",
        "ANTHROPIC_DEFAULT_SONNET_MODEL",
        "ANTHROPIC_DEFAULT_HAIKU_MODEL",
        "ANTHROPIC_SMALL_FAST_MODEL",
        "CLAUDE_CODE_OAUTH_TOKEN",
        "CLAUDE_CODE_OAUTH_TOKEN_FILE_DESCRIPTOR",
        "CLAUDE_CODE_USE_BEDROCK",
        "CLAUDE_CODE_USE_VERTEX",
        "CLAUDE_CODE_USE_FOUNDRY",
        "CLAUDECODE",
        "FORCE_CODE_TERMINAL",
        "NODE_OPTIONS",
        "DEBUG",
    ];

    internal static void Apply(
        IDictionary<string, string?> environment,
        string configDirectory,
        string userProfile)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);

        foreach (var name in Removed)
        {
            environment.Remove(name);
        }

        // claude.ai connectors are fetched outside the settings sources.
        environment["ENABLE_CLAUDEAI_MCP_SERVERS"] = "false";
        environment["CLAUDE_CODE_AUTO_CONNECT_IDE"] = "0";
        environment["CLAUDE_CODE_IDE_SKIP_AUTO_INSTALL"] = "1";
        environment["DISABLE_AUTOUPDATER"] = "1";

        // Naming the default folder explicitly makes Claude Code look for its sign-in
        // and global config in other places than an ordinary start does.
        if (IsDefaultDirectory(configDirectory, userProfile))
        {
            environment.Remove(ConfigDirectoryVariable);
            environment["HOME"] = userProfile;
        }
        else
        {
            environment[ConfigDirectoryVariable] = configDirectory;
        }
    }

    private static bool IsDefaultDirectory(string configDirectory, string userProfile) =>
        !string.IsNullOrWhiteSpace(userProfile) &&
        ClaudeCodeConfigDirectory.TryGetIdentity(configDirectory, out var selected, out _) &&
        ClaudeCodeConfigDirectory.TryGetIdentity(
            Path.Combine(userProfile, ".claude"),
            out var standard,
            out _) &&
        string.Equals(selected, standard, StringComparison.Ordinal);
}
