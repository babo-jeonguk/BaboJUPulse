using System.Text;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSettingsProbeTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("babojupulse-settings-");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void AMissingFileOrFolderHasNothingToKeep()
    {
        Assert.True(ClaudeCodeSettingsProbe.HasNothingToKeep(SettingsPath));
        Assert.True(ClaudeCodeSettingsProbe.HasNothingToKeep(
            Path.Combine(_directory.FullName, "missing", "settings.json")));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("{}", true)]
    [InlineData("{}\r\n", true)]
    [InlineData("\uFEFF{}", true)]
    [InlineData("{\"\":0}", false)]
    [InlineData("{\"x\":1}", false)]
    [InlineData("{\r\n\r\n}\r\n", false)]
    [InlineData("          ", false)]
    public void OnlyAFileTooShortForAnySettingMayBeReplaced(string content, bool expected)
    {
        File.WriteAllBytes(SettingsPath, Encoding.UTF8.GetBytes(content));

        Assert.Equal(expected, ClaudeCodeSettingsProbe.HasNothingToKeep(SettingsPath));
        Assert.Equal(content, Encoding.UTF8.GetString(File.ReadAllBytes(SettingsPath)));
    }

    [Fact]
    public void SomethingThatIsNotAReadableFileIsNeverReplaced()
    {
        Directory.CreateDirectory(SettingsPath);

        Assert.False(ClaudeCodeSettingsProbe.HasNothingToKeep(SettingsPath));
    }

    [Theory]
    [InlineData("{\"model\":\"synthetic\"}")]
    [InlineData("{}")]
    public void ALinkIsNeverReplacedBecauseItsLengthIsNotTheTargets(string content)
    {
        var target = Path.Combine(_directory.FullName, "target.json");
        File.WriteAllText(target, content);
        try
        {
            File.CreateSymbolicLink(SettingsPath, target);
        }
        catch (Exception exception) when (OperatingSystem.IsWindows() && exception is IOException or UnauthorizedAccessException)
        {
            // Windows allows links only with Developer Mode or elevation.
            return;
        }

        Assert.False(ClaudeCodeSettingsProbe.HasNothingToKeep(SettingsPath));
    }

    private string SettingsPath => Path.Combine(_directory.FullName, "settings.json");
}
