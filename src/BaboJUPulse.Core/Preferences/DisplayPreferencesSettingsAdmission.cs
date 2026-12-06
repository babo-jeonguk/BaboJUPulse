namespace BaboJUPulse.Core.Preferences;

/// <summary>
/// Admits one settings session at a time so concurrent Settings requests cannot create
/// overlapping drafts or race a stale commit over the current applied preferences.
/// </summary>
public sealed class DisplayPreferencesSettingsAdmission
{
    private int _active;

    public bool TryBegin() => Interlocked.CompareExchange(ref _active, 1, 0) == 0;

    public void End() => Volatile.Write(ref _active, 0);
}
