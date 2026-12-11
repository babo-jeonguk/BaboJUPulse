namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// Rechecks the selected executable against the exact canonical path, digest, and
/// supported release version resolved from the pinned digest. It performs no execution and
/// fails closed on any replacement, ambiguity, or metadata failure.
/// </summary>
internal sealed class AntigravityManualExecutableGate
{
    private readonly string _executablePath;
    private readonly string _sha256;
    private readonly string _version;
    private readonly IAntigravityCliExecutableProbe _probe;

    internal AntigravityManualExecutableGate(
        string executablePath,
        string sha256,
        string version,
        IAntigravityCliExecutableProbe probe)
    {
        _executablePath = executablePath;
        _sha256 = sha256;
        _version = version;
        _probe = probe;
    }

    internal bool IsAccepted()
    {
        if (AntigravityManualCliConfiguration.IsRejectedExtension(_executablePath))
        {
            return false;
        }

        var check = _probe.Inspect(_executablePath);
        return check.IsAccepted &&
            check.CanonicalPath is { } canonicalPath &&
            string.Equals(canonicalPath, _executablePath, StringComparison.OrdinalIgnoreCase) &&
            check.Sha256 is { } sha256 &&
            string.Equals(sha256, _sha256, StringComparison.OrdinalIgnoreCase) &&
            check.ReleaseVersion is { } version &&
            string.Equals(version, _version, StringComparison.Ordinal);
    }
}
