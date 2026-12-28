using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

namespace BaboJUPulse.Core.Tests;

public sealed class ProcessorGroupCoverageTests
{
    [Theory]
    [InlineData(1, 8, true)]
    [InlineData(1, 64, true)]
    [InlineData(1, 65, false)]
    [InlineData(2, 8, false)]
    [InlineData(2, 128, false)]
    [InlineData(0, 0, false)]
    public void OnlyOneGroupOfAtMostSixtyFourProcessorsIsSystemWide(
        ushort groupCount,
        uint processorCount,
        bool expected)
    {
        Assert.Equal(expected, ProcessorGroupCoverage.IsSystemWideCpuTimeSupported(groupCount, processorCount));
    }
}
