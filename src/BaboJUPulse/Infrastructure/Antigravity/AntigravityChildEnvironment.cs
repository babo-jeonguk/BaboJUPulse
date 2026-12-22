using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace BaboJUPulse.Infrastructure.Antigravity;

/// <summary>
/// Builds the child-only environment block for the manual Antigravity CLI without changing
/// the parent process environment. The CLI self-update is turned off for this child only.
/// </summary>
internal static class AntigravityChildEnvironment
{
    internal const string DisableAutoUpdateVariable = "AGY_CLI_DISABLE_AUTO_UPDATE";

    internal static bool TryBuildCurrentEnvironmentBlock(
        [NotNullWhen(true)] out char[]? environmentBlock) =>
        TryBuild(Environment.GetEnvironmentVariables(), out environmentBlock);

    internal static bool TryBuild(
        IDictionary environment,
        [NotNullWhen(true)] out char[]? environmentBlock)
    {
        ArgumentNullException.ThrowIfNull(environment);
        environmentBlock = null;
        var entries = new List<(string Name, string Value)>();
        foreach (DictionaryEntry entry in environment)
        {
            if (entry.Key is not string name || entry.Value is not string value)
            {
                return false;
            }

            if (name.Length == 0 ||
                name.Contains('=') ||
                name.Contains('\0') ||
                value.Contains('\0'))
            {
                return false;
            }

            if (string.Equals(name, DisableAutoUpdateVariable, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            entries.Add((name, value));
        }

        entries.Add((DisableAutoUpdateVariable, "true"));
        entries.Sort(static (left, right) =>
            StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
        var length = 1;
        foreach (var (name, value) in entries)
        {
            length += name.Length + value.Length + 2;
        }

        var block = new char[length];
        var position = 0;
        foreach (var (name, value) in entries)
        {
            name.CopyTo(0, block, position, name.Length);
            position += name.Length;
            block[position++] = '=';
            value.CopyTo(0, block, position, value.Length);
            position += value.Length;
            block[position++] = '\0';
        }

        environmentBlock = block;
        return true;
    }
}
