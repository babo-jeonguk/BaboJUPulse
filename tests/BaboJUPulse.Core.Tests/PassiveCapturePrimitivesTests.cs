using System.Text;
using BaboJUPulse.Core.Quotas.PassiveCapture;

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
