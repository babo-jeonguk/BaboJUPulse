using System.Diagnostics.CodeAnalysis;

namespace BaboJUPulse.Tray.AccountComposition.Antigravity;

/// <summary>
/// Builds the child-only environment block for the manual Antigravity CLI without changing
/// the parent process environment. The CLI self-update is turned off for this child only.
/// </summary>
internal static class AntigravityChildEnvironment
{
    internal const string DisableAutoUpdateVariable = "AGY_CLI_DISABLE_AUTO_UPDATE";

    internal static bool TryBuildCurrentEnvironmentBlock(
        [NotNullWhen(true)] out char[]? environmentBlock)
    {
        environmentBlock = null;
        if (!AntigravityNativeMethods.TryReadCurrentEnvironmentBlock(out var sourceBlock))
        {
            return false;
        }

        return TryBuild(sourceBlock, out environmentBlock);
    }

    internal static bool TryBuild(
        ReadOnlySpan<char> sourceBlock,
        [NotNullWhen(true)] out char[]? environmentBlock)
    {
        environmentBlock = null;
        if (sourceBlock.Length < 2 ||
            sourceBlock[^1] != '\0' ||
            sourceBlock[^2] != '\0')
        {
            return false;
        }

        var entries = new List<(string Name, string Value)>();
        if (sourceBlock.Length > 2)
        {
            var position = 0;
            var sawTerminator = false;
            while (position < sourceBlock.Length)
            {
                var terminator = sourceBlock[position..].IndexOf('\0');
                if (terminator < 0)
                {
                    return false;
                }

                if (terminator == 0)
                {
                    if (position != sourceBlock.Length - 1)
                    {
                        return false;
                    }

                    sawTerminator = true;
                    position++;
                    break;
                }

                var segment = sourceBlock.Slice(position, terminator);
                var separatorAfterFirst = segment.Length > 1 ? segment[1..].IndexOf('=') : -1;
                if (separatorAfterFirst < 0)
                {
                    return false;
                }

                var separator = separatorAfterFirst + 1;

                var name = segment[..separator].ToString();
                var value = segment[(separator + 1)..].ToString();
                if (!string.Equals(name, DisableAutoUpdateVariable, StringComparison.OrdinalIgnoreCase))
                {
                    entries.Add((name, value));
                }

                position += terminator + 1;
            }

            if (!sawTerminator || position != sourceBlock.Length)
            {
                return false;
            }
        }

        var insertIndex = 0;
        while (insertIndex < entries.Count &&
               StringComparer.OrdinalIgnoreCase.Compare(
                   entries[insertIndex].Name,
                   DisableAutoUpdateVariable) < 0)
        {
            insertIndex++;
        }

        entries.Insert(insertIndex, (DisableAutoUpdateVariable, "true"));
        var length = 1;
        foreach (var (name, value) in entries)
        {
            length += name.Length + value.Length + 2;
        }

        var block = new char[length];
        var output = 0;
        foreach (var (name, value) in entries)
        {
            name.CopyTo(0, block, output, name.Length);
            output += name.Length;
            block[output++] = '=';
            value.CopyTo(0, block, output, value.Length);
            output += value.Length;
            block[output++] = '\0';
        }

        environmentBlock = block;
        return true;
    }
}
