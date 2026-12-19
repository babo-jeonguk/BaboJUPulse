namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// Rechecks the approved executable against the exact canonical path and digest recorded
/// at enrollment. The digest detects a changed binary; it is not a release catalog or
/// identity. Any replacement, ambiguity, or metadata failure fails closed and requires a
/// renewed approval through explicit remove-and-reenroll.
/// </summary>
internal sealed class AntigravityManualExecutableGate
{
    private readonly string _executablePath;
    private readonly string _sha256;
    private readonly IAntigravityCliExecutableProbe _probe;

    internal AntigravityManualExecutableGate(
        string executablePath,
        string sha256,
        IAntigravityCliExecutableProbe probe)
    {
        _executablePath = executablePath;
        _sha256 = sha256;
        _probe = probe;
    }

    internal AntigravityCliExecutableCheck? InspectApproved()
    {
        if (AntigravityManualCliConfiguration.IsRejectedExtension(_executablePath))
        {
            return null;
        }

        var check = _probe.Inspect(_executablePath);
        if (!check.IsAccepted ||
            check.CanonicalPath is not { } canonicalPath ||
            !string.Equals(canonicalPath, _executablePath, StringComparison.OrdinalIgnoreCase) ||
            check.Sha256 is not { } sha256 ||
            !string.Equals(sha256, _sha256, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return check;
    }
}
