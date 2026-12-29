namespace BaboJUPulse.Core.Providers.Antigravity;

internal sealed class AntigravityManualExecutableGate
{
    private readonly string _executablePath;
    private readonly IAntigravityCliExecutableProbe _probe;

    internal AntigravityManualExecutableGate(
        string executablePath,
        IAntigravityCliExecutableProbe probe)
    {
        _executablePath = executablePath;
        _probe = probe;
    }

    internal AntigravityCliExecutableCheck? InspectApproved()
    {
        if (!AntigravityManualCliConfiguration.IsExpectedExecutableName(_executablePath))
        {
            return null;
        }

        var check = _probe.Inspect(_executablePath);
        if (!check.IsAccepted ||
            check.CanonicalPath is not { } canonicalPath ||
            !string.Equals(canonicalPath, _executablePath, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return check;
    }
}
