namespace BaboJUPulse.Core.SharedDomain.Accounts;

internal static class AccountCleanupTargets
{
    internal static List<string> Add(IReadOnlyList<string>? existing, string target)
    {
        var targets = existing is null
            ? new List<string>()
            : new List<string>(existing);
        if (!targets.Contains(target, StringComparer.Ordinal))
        {
            targets.Add(target);
        }

        return targets;
    }

    internal static List<string>? Remove(IReadOnlyList<string>? existing, string target)
    {
        if (existing is null)
        {
            return null;
        }

        var targets = new List<string>(existing);
        targets.RemoveAll(candidate => string.Equals(candidate, target, StringComparison.Ordinal));
        return targets.Count == 0 ? null : targets;
    }
}
