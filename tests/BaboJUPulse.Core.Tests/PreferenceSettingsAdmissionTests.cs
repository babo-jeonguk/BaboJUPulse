using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class PreferenceSettingsAdmissionTests
{
    [Fact]
    public void ConcurrentSettingsRequestsCannotOverlap()
    {
        var admission = new PreferenceSettingsAdmission();

        Assert.True(admission.TryBegin());
        Assert.False(admission.TryBegin());

        admission.End();
        Assert.True(admission.TryBegin());
        admission.End();
    }
}
