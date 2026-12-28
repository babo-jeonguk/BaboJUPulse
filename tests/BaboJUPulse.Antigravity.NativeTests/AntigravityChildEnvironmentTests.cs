using BaboJUPulse.Tray.AccountComposition.Antigravity;

namespace BaboJUPulse.Antigravity.NativeTests;

[Collection(WindowsNativeFixture.Name)]
public sealed class AntigravityChildEnvironmentTests
{
    private const string DisableVariable = "AGY_CLI_DISABLE_AUTO_UPDATE";
    private const string SentinelName = "BJU_ANTIGRAVITY_FAKE_SENTINEL_Ü";
    private const string SentinelValue = "sentinel=값";

    [Fact]
    public void AddsExactlyOneDisabledAutoUpdateAndDropsEveryCaseVariant()
    {
        const string source =
            "agy_cli_disable_auto_update=false\0" +
            "Agy_Cli_Disable_Auto_Update=1\0" +
            "PATH=C:\\tools\0\0";

        var entries = Entries(Build(source));

        Assert.Equal(2, entries.Length);
        var autoUpdate = Assert.Single(
            entries,
            entry => string.Equals(
                entry.Name,
                DisableVariable,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal(DisableVariable, autoUpdate.Name);
        Assert.Equal("true", autoUpdate.Value);
        Assert.Contains(entries, entry => entry.Name == "PATH" && entry.Value == "C:\\tools");
    }

    [Fact]
    public void PreservesLeadingEqualsEmptyValuesEqualsValuesAndNonAsciiInOrder()
    {
        var source =
            "=C:=C:\\work\0" +
            "WITH_EQUALS=left=right\0" +
            "EMPTY=\0" +
            SentinelName + "=" + SentinelValue + "\0" +
            "=Z:=Z:\\other\0\0";

        var entries = Entries(Build(source));

        Assert.Equal(
            new[] { "=C:", DisableVariable, "WITH_EQUALS", "EMPTY", SentinelName, "=Z:" },
            entries.Select(entry => entry.Name).ToArray());
        Assert.Contains(entries, entry => entry.Name == "=C:" && entry.Value == "C:\\work");
        Assert.Contains(entries, entry => entry.Name == "WITH_EQUALS" && entry.Value == "left=right");
        Assert.Contains(entries, entry => entry.Name == "EMPTY" && entry.Value == string.Empty);
        Assert.Contains(entries, entry => entry.Name == SentinelName && entry.Value == SentinelValue);
        Assert.Contains(entries, entry => entry.Name == "=Z:" && entry.Value == "Z:\\other");
    }

    [Fact]
    public void InsertsTheOptionAtItsSortedPositionWithoutReorderingOtherEntries()
    {
        const string source = "=C:=C:\\work\0A=first\0Z=last\0\0";

        var entries = Entries(Build(source));

        Assert.Equal(
            new[] { "=C:", "A", DisableVariable, "Z" },
            entries.Select(entry => entry.Name).ToArray());
    }

    [Fact]
    public void TerminatesEachEntryAndTheBlock()
    {
        var block = Build("A=1\0\0");

        Assert.Equal("A=1\0AGY_CLI_DISABLE_AUTO_UPDATE=true\0\0", new string(block));
    }

    [Fact]
    public void AcceptsAValidEmptyBlockAndAddsOnlyTheOption()
    {
        var block = Build("\0\0");

        Assert.Equal("AGY_CLI_DISABLE_AUTO_UPDATE=true\0\0", new string(block));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0")]
    [InlineData("A=1")]
    [InlineData("A=1\0")]
    [InlineData("A=1\0\0\0")]
    [InlineData("A=1\0\0junk\0\0")]
    [InlineData("BAD\0\0")]
    [InlineData("=C:\0\0")]
    public void RejectsMalformedBlock(string source)
    {
        Assert.False(AntigravityChildEnvironment.TryBuild(source, out var block));
        Assert.Null(block);
    }

    [Fact]
    public void DoesNotMutateTheSourceBlock()
    {
        var source = "A=1\0\0".ToCharArray();
        var copy = source.ToArray();

        var block = Build(source);

        Assert.Equal(copy, source);
        Assert.NotSame(source, block);
    }

    private static char[] Build(string source)
    {
        Assert.True(AntigravityChildEnvironment.TryBuild(source, out var block));
        Assert.NotNull(block);
        return block;
    }

    private static char[] Build(char[] source)
    {
        Assert.True(AntigravityChildEnvironment.TryBuild(source, out var block));
        Assert.NotNull(block);
        return block;
    }

    private static (string Name, string Value)[] Entries(char[] block)
    {
        Assert.True(block.Length >= 2);
        Assert.Equal('\0', block[^1]);
        Assert.Equal('\0', block[^2]);
        var content = new string(block, 0, block.Length - 2);
        return content
            .Split('\0')
            .Select(segment =>
            {
                var separator = segment.IndexOf('=', 1);
                Assert.True(separator > 0);
                return (segment[..separator], segment[(separator + 1)..]);
            })
            .ToArray();
    }
}
