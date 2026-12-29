using System.Text;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public sealed class PassiveCapturePrimitivesTests
{
    [Fact]
    public void DuplicatePropertiesAreRejectedAtAnyDepth()
    {
        Assert.True(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"a":1,"b":{"c":2}}""")));
        Assert.False(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"a":1,"a":2}""")));
        Assert.False(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"a":{"b":1,"b":2}}""")));
        Assert.False(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"a":1,}""")));
    }

    [Fact]
    public void StrictJsonRejectsInvalidRawUtf8Everywhere()
    {
        byte[][] cases =
        [
            [.. Encoding.UTF8.GetBytes("{\"a\":\""), 0xFF, .. Encoding.UTF8.GetBytes("\"}")],
            [.. Encoding.UTF8.GetBytes("{"), 0xFF, .. Encoding.UTF8.GetBytes(":1}")],
            [.. Encoding.UTF8.GetBytes("{\"a\":{\"nested\":\""), 0xE2, 0x82, .. Encoding.UTF8.GetBytes("\"}}")],
            [.. Encoding.UTF8.GetBytes("{\"a\":{\"nested\":\""), 0xC3, 0x28, .. Encoding.UTF8.GetBytes("\"}}")],
        ];

        foreach (var bytes in cases)
        {
            Assert.False(StrictJson.HasNoDuplicateProperties(bytes));
        }
    }

    [Fact]
    public void StrictJsonRejectsMalformedEscapedUnicodeAndKeepsValidUnicode()
    {
        Assert.False(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"a":"\uD800"}""")));
        Assert.False(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"\uD800":1}""")));
        Assert.False(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"a":"\uDC00"}""")));
        Assert.True(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"a":"\uD83D\uDE00"}""")));
        Assert.True(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"버킷":"값"}""")));
    }

    [Fact]
    public void StrictJsonStillRejectsBomAndDuplicateProperties()
    {
        Assert.False(StrictJson.HasNoDuplicateProperties(
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""{"a":1}""")]));
        Assert.False(StrictJson.HasNoDuplicateProperties(
            Encoding.UTF8.GetBytes("""{"a":1,"a":2}""")));
    }

    [Fact]
    public void ProviderLayoutsKeepSeparateDefaultDirectoriesAndCoordinationNames()
    {
        var claudeRoot = PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.ClaudeCode);
        var antigravityRoot = PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.Antigravity);

        Assert.NotEqual(claudeRoot, antigravityRoot);
        Assert.EndsWith(Path.Combine("BaboJUPulse", "claude-code"), claudeRoot, StringComparison.Ordinal);
        Assert.EndsWith(Path.Combine("BaboJUPulse", "antigravity"), antigravityRoot, StringComparison.Ordinal);
        Assert.NotEqual(
            PassiveCaptureLayout.ClaudeCode.MutexNamePrefix,
            PassiveCaptureLayout.Antigravity.MutexNamePrefix);
    }
}
