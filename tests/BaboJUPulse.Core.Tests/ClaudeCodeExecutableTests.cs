using BaboJUPulse.Core.Providers.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeExecutableTests : IDisposable
{
    private const string NativeShim =
        "@ECHO off\r\nGOTO start\r\n:find_dp0\r\nSET dp0=%~dp0\r\nEXIT /b\r\n:start\r\nSETLOCAL\r\nCALL :find_dp0\r\n" +
        "\"%dp0%\\node_modules\\@anthropic-ai\\claude-code\\bin\\claude.exe\"   %*\r\n";

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("babojupulse-path-");

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public void TheFirstFolderOnPathWins()
    {
        var first = AddFile("first", "claude.exe");
        AddFile("second", "claude.exe");
        AddFile(Path.Combine("profile", ".local", "bin"), "claude.exe");

        Assert.Equal(first, Find("empty", "first", "second"));
    }

    [Fact]
    public void TheInstallerFolderIsUsedWhenPathMissesIt()
    {
        var installed = AddFile(Path.Combine("profile", ".local", "bin"), "claude.exe");

        Assert.Equal(installed, Find("empty"));
    }

    [Fact]
    public void AWinGetLinkIsUsedWhenPathMissesIt()
    {
        var link = AddFile(Path.Combine("local-app-data", "Microsoft", "WinGet", "Links"), "claude.exe");

        Assert.Equal(link, Find("empty"));
    }

    [Fact]
    public void AnNpmShimLeadsToItsNativeProgram()
    {
        AddFile("npm-prefix", "claude.cmd", NativeShim);
        var target = AddFile(
            Path.Combine("npm-prefix", "node_modules", "@anthropic-ai", "claude-code", "bin"),
            "claude.exe");

        Assert.Equal(target, Find("npm-prefix"));
    }

    [Theory]
    [InlineData("@node \"%~dp0\\node_modules\\@anthropic-ai\\claude-code\\cli.js\" %*")]
    [InlineData(NativeShim)]
    public void AShimWithoutANativeProgramIsNotStarted(string shim)
    {
        AddFile("npm-prefix", "claude.cmd", shim);
        AddFile("later", "claude.exe");

        Assert.Null(Find("npm-prefix", "later"));
    }

    private string AddFile(string folder, string name, string content = "")
    {
        var path = Path.Combine(_root.CreateSubdirectory(folder).FullName, name);
        File.WriteAllText(path, content);
        return path;
    }

    private string? Find(params string[] folders) =>
        ClaudeCodeExecutable.Find(name => name switch
        {
            "PATH" => string.Join(
                Path.PathSeparator,
                folders.Select(folder => Path.Combine(_root.FullName, folder)).Prepend("relative")),
            "USERPROFILE" => Path.Combine(_root.FullName, "profile"),
            "LOCALAPPDATA" => Path.Combine(_root.FullName, "local-app-data"),
            "APPDATA" => Path.Combine(_root.FullName, "app-data"),
            _ => null,
        });
}
