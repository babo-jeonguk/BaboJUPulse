using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class DisplayPreferencesSettingsAdmissionTests
{
    [Fact]
    public void ConcurrentSettingsRequestsCannotOverlap()
    {
        var admission = new DisplayPreferencesSettingsAdmission();

        Assert.True(admission.TryBegin());
        Assert.False(admission.TryBegin());

        admission.End();
        Assert.True(admission.TryBegin());
        admission.End();
    }
}
