using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeForwarderArgumentTests
{
    [Fact]
    public void DedicatedCaptureAndContextArgumentsSelectTheGeneration()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();

        Assert.True(ClaudeCodeStatusLineForwarder.TryReadCaptureArguments(
            ["--capture", generation.ToString("D"), "--context", context.ToString("D")],
            out var parsedGeneration,
            out var parsedContext));

        Assert.Equal(generation, parsedGeneration);
        Assert.Equal(context, parsedContext);
    }

    [Theory]
    [InlineData("--capture", "not-a-guid", "--context", "00000000-0000-0000-0000-000000000000")]
    [InlineData("--capture", "00000000-0000-0000-0000-000000000000")]
    [InlineData("--capture", "00000000-0000-0000-0000-000000000000", "--context", "00000000-0000-0000-0000-000000000000", "extra", "value")]
    [InlineData("--capture", "00000000-0000-0000-0000-000000000000", "--capture", "00000000-0000-0000-0000-000000000000")]
    public void InvalidArgumentsAreRejected(params string[] arguments)
    {
        Assert.False(ClaudeCodeStatusLineForwarder.TryReadCaptureArguments(
            arguments,
            out _,
            out _));
    }
}
