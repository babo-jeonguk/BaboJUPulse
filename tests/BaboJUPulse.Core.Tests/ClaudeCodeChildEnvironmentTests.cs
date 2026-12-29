using BaboJUPulse.Core.Providers.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeChildEnvironmentTests : IDisposable
{
    private readonly DirectoryInfo _profile = Directory.CreateTempSubdirectory("babojupulse-profile-");

    public void Dispose() => _profile.Delete(recursive: true);

    [Fact]
    public void TheDefaultFolderIsNotNamedToClaudeCode()
    {
        var folder = _profile.CreateSubdirectory(".claude").FullName;

        var environment = Apply(folder);

        Assert.False(environment.ContainsKey("CLAUDE_CONFIG_DIR"));
        Assert.Equal(_profile.FullName, environment["HOME"]);
    }

    [Fact]
    public void AnotherFolderReplacesTheInheritedOne()
    {
        _profile.CreateSubdirectory(".claude");
        var folder = _profile.CreateSubdirectory("work").FullName;

        var environment = Apply(folder);

        Assert.Equal(folder, environment["CLAUDE_CONFIG_DIR"]);
        Assert.Equal("inherited-home", environment["HOME"]);
    }

    [Fact]
    public void AFolderNamedClaudeElsewhereIsNotTheDefault()
    {
        _profile.CreateSubdirectory(".claude");
        var folder = _profile.CreateSubdirectory("other").CreateSubdirectory(".claude").FullName;

        Assert.Equal(folder, Apply(folder)["CLAUDE_CONFIG_DIR"]);
    }

    [Fact]
    public void AnotherSignInAndStartupWorkAreRemovedForEveryFolder()
    {
        var expected = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["PATH"] = "fixture-path",
            ["HOME"] = _profile.FullName,
            ["ENABLE_CLAUDEAI_MCP_SERVERS"] = "false",
            ["CLAUDE_CODE_AUTO_CONNECT_IDE"] = "0",
            ["CLAUDE_CODE_IDE_SKIP_AUTO_INSTALL"] = "1",
            ["DISABLE_AUTOUPDATER"] = "1",
        };

        Assert.Equal(expected, Apply(_profile.CreateSubdirectory(".claude").FullName));
    }

    private Dictionary<string, string?> Apply(string folder)
    {
        var environment = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["PATH"] = "fixture-path",
            ["HOME"] = "inherited-home",
            ["CLAUDE_CONFIG_DIR"] = "inherited-folder",
            ["CLAUDE_CODE_AUTO_CONNECT_IDE"] = "1",
            ["FORCE_CODE_TERMINAL"] = "1",
            ["NODE_OPTIONS"] = "--inspect",
            ["DEBUG"] = "1",
            ["CLAUDECODE"] = "1",
            ["ANTHROPIC_API_KEY"] = "fixture",
            ["ANTHROPIC_AUTH_TOKEN"] = "fixture",
            ["ANTHROPIC_PROFILE"] = "fixture",
            ["ANTHROPIC_BASE_URL"] = "fixture",
            ["ANTHROPIC_CUSTOM_HEADERS"] = "fixture",
            ["ANTHROPIC_MODEL"] = "fixture",
            ["ANTHROPIC_DEFAULT_OPUS_MODEL"] = "fixture",
            ["ANTHROPIC_DEFAULT_SONNET_MODEL"] = "fixture",
            ["ANTHROPIC_DEFAULT_HAIKU_MODEL"] = "fixture",
            ["ANTHROPIC_SMALL_FAST_MODEL"] = "fixture",
            ["CLAUDE_CODE_OAUTH_TOKEN"] = "fixture",
            ["CLAUDE_CODE_OAUTH_TOKEN_FILE_DESCRIPTOR"] = "fixture",
            ["CLAUDE_CODE_USE_BEDROCK"] = "1",
            ["CLAUDE_CODE_USE_VERTEX"] = "1",
            ["CLAUDE_CODE_USE_FOUNDRY"] = "1",
        };
        ClaudeCodeChildEnvironment.Apply(environment, folder, _profile.FullName);
        return environment;
    }
}
