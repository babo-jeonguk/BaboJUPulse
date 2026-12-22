using System.Collections;
using BaboJUPulse.Infrastructure.Antigravity;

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
        var environment = new Hashtable
        {
            ["agy_cli_disable_auto_update"] = "false",
            ["Agy_Cli_Disable_Auto_Update"] = "1",
            ["PATH"] = "C:\\tools",
        };

        var block = Build(environment);

        var entries = Entries(block);
        Assert.Equal(2, entries.Length);
        var autoUpdate = Assert.Single(
            entries,
            entry => string.Equals(
                entry.Name,
                DisableVariable,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal(DisableVariable, autoUpdate.Name);
        Assert.Equal("true", autoUpdate.Value);
    }

    [Fact]
    public void PreservesEqualsSignsEmptyValuesAndNonAscii()
    {
        var environment = new Hashtable
        {
            ["WITH_EQUALS"] = "left=right",
            ["EMPTY"] = string.Empty,
            [SentinelName] = SentinelValue,
        };

        var entries = Entries(Build(environment));

        Assert.Contains(entries, entry => entry.Name == "WITH_EQUALS" && entry.Value == "left=right");
        Assert.Contains(entries, entry => entry.Name == "EMPTY" && entry.Value == string.Empty);
        Assert.Contains(entries, entry => entry.Name == SentinelName && entry.Value == SentinelValue);
    }

    [Fact]
    public void SortsEntriesByNameIgnoringCase()
    {
        var environment = new Hashtable
        {
            ["B"] = "upper",
            ["a"] = "lower",
            [DisableVariable] = "false",
            ["Z"] = "last",
        };

        var entries = Entries(Build(environment));

        Assert.Equal(
            new[] { "a", DisableVariable, "B", "Z" },
            entries.Select(entry => entry.Name).ToArray());
    }

    [Fact]
    public void TerminatesEachEntryAndTheBlock()
    {
        var block = Build(new Hashtable { ["A"] = "1" });

        Assert.Equal("A=1\0AGY_CLI_DISABLE_AUTO_UPDATE=true\0\0", new string(block));
    }

    [Theory]
    [InlineData("", "value")]
    [InlineData("bad=name", "value")]
    [InlineData("bad\0name", "value")]
    [InlineData("name", "bad\0value")]
    public void RejectsAnInvalidEntry(string name, string value)
    {
        var environment = new Hashtable { [name] = value };

        Assert.False(AntigravityChildEnvironment.TryBuild(environment, out var block));
        Assert.Null(block);
    }

    [Fact]
    public void BuildsCurrentProcessEnvironmentWithoutChangingTheParent()
    {
        var previousAutoUpdate = Environment.GetEnvironmentVariable(DisableVariable);
        var previousSentinel = Environment.GetEnvironmentVariable(SentinelName);
        try
        {
            Environment.SetEnvironmentVariable(DisableVariable, "false");
            Environment.SetEnvironmentVariable(SentinelName, SentinelValue);

            Assert.True(
                AntigravityChildEnvironment.TryBuildCurrentEnvironmentBlock(out var block));
            Assert.NotNull(block);

            var entries = Entries(block);
            var autoUpdate = Assert.Single(
                entries,
                entry => string.Equals(
                    entry.Name,
                    DisableVariable,
                    StringComparison.OrdinalIgnoreCase));
            Assert.Equal("true", autoUpdate.Value);
            Assert.Contains(entries, entry => entry.Name == SentinelName && entry.Value == SentinelValue);
            Assert.Equal("false", Environment.GetEnvironmentVariable(DisableVariable));
            Assert.Equal(SentinelValue, Environment.GetEnvironmentVariable(SentinelName));
        }
        finally
        {
            Environment.SetEnvironmentVariable(DisableVariable, previousAutoUpdate);
            Environment.SetEnvironmentVariable(SentinelName, previousSentinel);
        }
    }

    private static char[] Build(IDictionary environment)
    {
        Assert.True(AntigravityChildEnvironment.TryBuild(environment, out var block));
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
                var separator = segment.IndexOf('=');
                Assert.True(separator > 0);
                return (segment[..separator], segment[(separator + 1)..]);
            })
            .ToArray();
    }
}
