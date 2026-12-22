using System.Buffers;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Classifies the configured Claude Code status line command text without touching the
/// file system. Only the current helper invocation, another single helper invocation, or
/// another command are distinguished.
/// </summary>
public static class ClaudeCodeCommandMatcher
{
    private const string CaptureOption = "--capture";
    private const string ContextOption = "--context";
    private const string PowerShellPrefix = "powershell -NoProfile -Command \"& '";
    private const string PowerShellCommandPrefix = "powershell -NoProfile -Command \"";
    private const int GuidLength = 36;
    private const int OptionsLength = 9 + 1 + GuidLength + 1 + 9 + 1 + GuidLength;

    private static readonly char[] PathSeparators = ['/', '\\'];
    private static readonly SearchValues<char> DoubleQuotedShellUnsafe =
        SearchValues.Create("\"$`!\u201C\u201D\u201E\r\n");
    private static readonly SearchValues<char> SingleQuoteVariants =
        SearchValues.Create("'\u2018\u2019\u201A\u201B");

    private enum CommandForm
    {
        Plain,
        PowerShell,
    }

    private readonly record struct ParsedCommand(
        string Path,
        Guid Generation,
        Guid Context,
        CommandForm Form);

    public static ClaudeCodeSettingsState Match(string command, string expectedCommand)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(expectedCommand);

        if (string.Equals(command, expectedCommand, StringComparison.Ordinal))
        {
            return ClaudeCodeSettingsState.CurrentCommand;
        }

        if (TryParseAppCommand(command, out var saved) &&
            TryParseAppCommand(expectedCommand, out var expected) &&
            string.Equals(saved.Path, expected.Path, StringComparison.OrdinalIgnoreCase) &&
            saved.Generation == expected.Generation &&
            saved.Context == expected.Context)
        {
            return ClaudeCodeSettingsState.CurrentCommand;
        }

        return IsSingleHelperInvocation(command)
            ? ClaudeCodeSettingsState.OldCommand
            : ClaudeCodeSettingsState.OtherStatusLine;
    }

    private static bool TryParseAppCommand(string command, out ParsedCommand parsed)
    {
        if (TryParsePlainAppCommand(command, out parsed))
        {
            return true;
        }

        return TryParsePowerShellAppCommand(command, out parsed);
    }

    private static bool TryParsePlainAppCommand(string command, out ParsedCommand parsed)
    {
        parsed = default;
        const string captureMarker = " --capture ";
        const string contextMarker = " --context ";
        var captureIndex = command.IndexOf(captureMarker, StringComparison.Ordinal);
        if (captureIndex <= 0)
        {
            return false;
        }

        var remainderStart = captureIndex + captureMarker.Length;
        var contextIndex = command.IndexOf(contextMarker, remainderStart, StringComparison.Ordinal);
        if (contextIndex < 0)
        {
            return false;
        }

        var pathToken = command[..captureIndex];
        var generationToken = command[remainderStart..contextIndex];
        var contextToken = command[(contextIndex + contextMarker.Length)..];
        if (!TryParseCanonicalGuid(generationToken, out var generation) ||
            !TryParseCanonicalGuid(contextToken, out var context))
        {
            return false;
        }

        var path = pathToken;
        if (path.AsSpan().ContainsAny(DoubleQuotedShellUnsafe) ||
            !ClaudeCodeHelperCommand.IsSupportedPath(path) ||
            !ClaudeCodeHelperCommand.IsPlainPath(path))
        {
            return false;
        }

        parsed = new ParsedCommand(path, generation, context, CommandForm.Plain);
        return true;
    }

    private static bool TryParsePowerShellAppCommand(string command, out ParsedCommand parsed)
    {
        parsed = default;
        const string contextMarker = " --context ";
        const string captureLead = "' --capture ";
        if (!command.StartsWith(PowerShellPrefix, StringComparison.Ordinal) ||
            !command.EndsWith('"'))
        {
            return false;
        }

        var inner = command[PowerShellPrefix.Length..^1];
        var suffixLength = captureLead.Length + GuidLength + contextMarker.Length + GuidLength;
        if (inner.Length <= suffixLength)
        {
            return false;
        }

        var literalEnd = inner.Length - suffixLength;
        var suffix = inner[literalEnd..];
        if (!suffix.StartsWith(captureLead, StringComparison.Ordinal) ||
            !suffix.AsSpan(captureLead.Length + GuidLength).StartsWith(contextMarker))
        {
            return false;
        }

        var generationToken = suffix.Substring(captureLead.Length, GuidLength);
        var contextStart = captureLead.Length + GuidLength + contextMarker.Length;
        var contextToken = suffix.Substring(contextStart, GuidLength);
        if (!TryParseCanonicalGuid(generationToken, out var generation) ||
            !TryParseCanonicalGuid(contextToken, out var context) ||
            !ClaudeCodeHelperCommand.TryUnquotePath(inner[..literalEnd], out var decoded))
        {
            return false;
        }

        var path = FoldSeparators(decoded);
        if (!ClaudeCodeHelperCommand.IsSupportedPath(path) ||
            ClaudeCodeHelperCommand.IsPlainPath(path))
        {
            return false;
        }

        parsed = new ParsedCommand(path, generation, context, CommandForm.PowerShell);
        return true;
    }

    private static bool IsSingleHelperInvocation(string command) =>
        TryParseDirectInvocation(command) || TryParsePowerShellInvocation(command);

    private static bool TryParseDirectInvocation(string command)
    {
        if (command.Length <= OptionsLength + 1)
        {
            return false;
        }

        var optionsStart = command.Length - OptionsLength - 1;
        if (command[optionsStart] != ' ' ||
            !TryParseLooseOptions(command[(optionsStart + 1)..], out _, out _))
        {
            return false;
        }

        var pathPart = command[..optionsStart];
        return TryReadInvocationPath(pathPart, out var path) && HasHelperFileName(path);
    }

    private static bool TryParsePowerShellInvocation(string command)
    {
        if (command.Length <= PowerShellCommandPrefix.Length + 4 ||
            !command.StartsWith(PowerShellCommandPrefix, StringComparison.Ordinal) ||
            !command.EndsWith('"'))
        {
            return false;
        }

        var content = command[PowerShellCommandPrefix.Length..^1];
        if (!content.StartsWith("& '", StringComparison.Ordinal))
        {
            return false;
        }

        var close = FindSingleQuoteEnd(content, 3);
        if (close <= 3 ||
            close + 1 >= content.Length ||
            content[close + 1] != ' ' ||
            !TryParseLooseOptions(content[(close + 2)..], out _, out _))
        {
            return false;
        }

        return ClaudeCodeHelperCommand.TryUnquotePath(content[3..close], out var path) &&
            !path.AsSpan().ContainsAny(DoubleQuotedShellUnsafe) &&
            !path.Contains("\\\\", StringComparison.Ordinal) &&
            !path.Contains('\0') &&
            HasHelperFileName(path);
    }

    private static int FindSingleQuoteEnd(string content, int start)
    {
        var index = start;
        while (index < content.Length)
        {
            if (content[index] != '\'')
            {
                index++;
                continue;
            }

            if (index + 1 < content.Length && content[index + 1] == '\'')
            {
                index += 2;
                continue;
            }

            return index;
        }

        return -1;
    }

    private static bool TryReadInvocationPath(string pathPart, out string path)
    {
        path = string.Empty;
        if (pathPart.Length < 2)
        {
            return false;
        }

        var quote = pathPart[0];
        if (quote is '"' or '\'')
        {
            if (pathPart[^1] != quote || pathPart.IndexOf(quote, 1, pathPart.Length - 2) >= 0)
            {
                return false;
            }

            path = pathPart[1..^1];
            if (path.Length == 0)
            {
                return false;
            }

            return quote == '"'
                ? IsLiteralDoubleQuotedPath(path)
                : IsLiteralSingleQuotedPath(path);
        }

        if (!IsLiteralUnquotedDrivePath(pathPart))
        {
            return false;
        }

        path = pathPart;
        return true;
    }

    private static bool IsLiteralDoubleQuotedPath(string path) =>
        !path.AsSpan().ContainsAny(DoubleQuotedShellUnsafe) &&
        !path.Contains("\\\\", StringComparison.Ordinal) &&
        !path.EndsWith('\\') &&
        !path.Contains('\0');

    private static bool IsLiteralSingleQuotedPath(string path) =>
        !path.AsSpan().ContainsAny(SingleQuoteVariants) &&
        !path.Contains('\r') &&
        !path.Contains('\n') &&
        !path.Contains('\0');

    private static bool IsLiteralUnquotedDrivePath(string path)
    {
        if (path.Length <= 3 ||
            !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' ||
            (path[2] != '/' && path[2] != '\\'))
        {
            return false;
        }

        foreach (var character in path)
        {
            if (character != '\\' && !ClaudeCodeHelperCommand.IsPlainPathCharacter(character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseLooseOptions(
        string options,
        out Guid generation,
        out Guid context)
    {
        generation = Guid.Empty;
        context = Guid.Empty;
        var parts = options.Split(' ');
        if (parts.Length != 4 ||
            !TryParseCanonicalGuid(parts[1], out var first) ||
            !TryParseCanonicalGuid(parts[3], out var second))
        {
            return false;
        }

        if (parts[0] == CaptureOption && parts[2] == ContextOption)
        {
            generation = first;
            context = second;
            return true;
        }

        if (parts[0] == ContextOption && parts[2] == CaptureOption)
        {
            generation = second;
            context = first;
            return true;
        }

        return false;
    }

    private static bool HasHelperFileName(string path)
    {
        var lastSeparator = path.LastIndexOfAny(PathSeparators);
        var fileName = lastSeparator >= 0 ? path[(lastSeparator + 1)..] : path;
        return string.Equals(
            fileName,
            ClaudeCodeHelperCommand.HelperFileName,
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseCanonicalGuid(string token, out Guid value)
    {
        value = Guid.Empty;
        return token.Length == GuidLength &&
            Guid.TryParseExact(token, "D", out value);
    }

    private static string FoldSeparators(string path) => path.Replace('\\', '/');
}
