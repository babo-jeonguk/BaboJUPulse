using BaboJUPulse.Core.Presentation.SharedUi.SharedVisuals;

namespace BaboJUPulse.Core.Tests;

public sealed class UsageColorScaleTests
{
    [Theory]
    [InlineData(0d, PresentationTone.Normal)]
    [InlineData(54.9d, PresentationTone.Normal)]
    [InlineData(55.0d, PresentationTone.Caution)]
    [InlineData(84.9d, PresentationTone.Caution)]
    [InlineData(85.0d, PresentationTone.Critical)]
    [InlineData(100d, PresentationTone.Critical)]
    public void ThresholdsMapToSharedTones(double percent, PresentationTone expected)
    {
        Assert.Equal(expected, UsageColorScale.GetTone(percent));
    }
}
