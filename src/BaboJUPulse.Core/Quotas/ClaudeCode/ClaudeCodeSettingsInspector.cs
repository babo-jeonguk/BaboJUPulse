using System.Text.Json;
using System.Text.Unicode;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Reads only the declared user settings file, strictly and boundedly, to classify its
/// statusLine member. It never writes, executes, or returns file content. A settings file
/// that is itself a link is refused; a linked parent folder is allowed.
/// </summary>
public static class ClaudeCodeSettingsInspector
{
    private const int MaximumBytes = 256 * 1024;

    private static readonly JsonReaderOptions ReaderOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 64,
    };

    public static ClaudeCodeSettingsState Inspect(string settingsPath, string expectedCommand)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        ArgumentNullException.ThrowIfNull(expectedCommand);

        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(settingsPath);
        }
        catch (FileNotFoundException)
        {
            return HasExistingFolder(settingsPath)
                ? ClaudeCodeSettingsState.NoFile
                : ClaudeCodeSettingsState.Unreadable;
        }
        catch (DirectoryNotFoundException)
        {
            return ClaudeCodeSettingsState.Unreadable;
        }
        catch (Exception exception) when (IsFileSystemFailure(exception))
        {
            return ClaudeCodeSettingsState.Unreadable;
        }

        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
        {
            return ClaudeCodeSettingsState.Unreadable;
        }

        try
        {
            using var stream = new FileStream(
                settingsPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096,
                FileOptions.SequentialScan);
            return InspectOpen(settingsPath, stream, expectedCommand);
        }
        catch (FileNotFoundException)
        {
            return HasExistingFolder(settingsPath)
                ? ClaudeCodeSettingsState.NoFile
                : ClaudeCodeSettingsState.Unreadable;
        }
        catch (DirectoryNotFoundException)
        {
            return ClaudeCodeSettingsState.Unreadable;
        }
        catch (Exception exception) when (IsFileSystemFailure(exception))
        {
            return ClaudeCodeSettingsState.Unreadable;
        }
    }

    internal static ClaudeCodeSettingsState InspectOpen(
        string settingsPath,
        Stream stream,
        string expectedCommand)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(expectedCommand);

        var attributes = TryGetAttributes(settingsPath);
        if (attributes is not { } currentAttributes ||
            (currentAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
        {
            return ClaudeCodeSettingsState.Unreadable;
        }

        try
        {
            return TryReadBounded(stream, out var content)
                ? Parse(content, expectedCommand)
                : ClaudeCodeSettingsState.Unreadable;
        }
        catch (Exception exception) when (IsFileSystemFailure(exception))
        {
            return ClaudeCodeSettingsState.Unreadable;
        }
    }

    private static FileAttributes? TryGetAttributes(string settingsPath)
    {
        try
        {
            return File.GetAttributes(settingsPath);
        }
        catch (Exception exception) when (IsFileSystemFailure(exception))
        {
            return null;
        }
    }

    private static bool TryReadBounded(Stream stream, out byte[] content)
    {
        var buffer = new byte[MaximumBytes + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = stream.Read(buffer, total, buffer.Length - total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        if (total > MaximumBytes)
        {
            content = [];
            return false;
        }

        content = buffer.AsSpan(0, total).ToArray();
        return true;
    }

    private static ClaudeCodeSettingsState Parse(byte[] content, string expectedCommand)
    {
        var bytes = content.AsSpan();
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            bytes = bytes[3..];
        }

        if (IsJsonWhitespace(bytes))
        {
            return ClaudeCodeSettingsState.NoFile;
        }

        if (!Utf8.IsValid(bytes))
        {
            return ClaudeCodeSettingsState.Invalid;
        }

        try
        {
            return ParseJson(bytes, expectedCommand);
        }
        catch (JsonException)
        {
            return ClaudeCodeSettingsState.Invalid;
        }
        catch (InvalidOperationException)
        {
            return ClaudeCodeSettingsState.Invalid;
        }
    }

    private static ClaudeCodeSettingsState ParseJson(
        ReadOnlySpan<byte> bytes,
        string expectedCommand)
    {
        var reader = new Utf8JsonReader(bytes, ReaderOptions);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return ClaudeCodeSettingsState.Invalid;
        }

        var hasMember = false;
        var hasStatusLine = false;
        var state = ClaudeCodeSettingsState.OtherStatusLine;
        var completed = false;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                completed = true;
                break;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                return ClaudeCodeSettingsState.Invalid;
            }

            hasMember = true;
            if (!TryReadString(ref reader, out var name))
            {
                return ClaudeCodeSettingsState.Invalid;
            }

            if (string.Equals(name, "statusLine", StringComparison.Ordinal))
            {
                if (hasStatusLine)
                {
                    return ClaudeCodeSettingsState.Invalid;
                }

                hasStatusLine = true;
                if (!reader.Read())
                {
                    return ClaudeCodeSettingsState.Invalid;
                }

                state = ParseStatusLine(ref reader, expectedCommand);
                if (state == ClaudeCodeSettingsState.Invalid)
                {
                    return ClaudeCodeSettingsState.Invalid;
                }
            }
            else
            {
                if (!reader.Read() || !SkipValue(ref reader))
                {
                    return ClaudeCodeSettingsState.Invalid;
                }
            }
        }

        if (!completed || reader.Read())
        {
            return ClaudeCodeSettingsState.Invalid;
        }

        if (hasStatusLine)
        {
            return state;
        }

        return hasMember
            ? ClaudeCodeSettingsState.NoStatusLine
            : ClaudeCodeSettingsState.EmptyObject;
    }

    private static ClaudeCodeSettingsState ParseStatusLine(
        ref Utf8JsonReader reader,
        string expectedCommand)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return SkipValue(ref reader)
                ? ClaudeCodeSettingsState.OtherStatusLine
                : ClaudeCodeSettingsState.Invalid;
        }

        var hasCommand = false;
        string? command = null;
        var hasType = false;
        var completed = false;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                completed = true;
                break;
            }

            if (reader.TokenType != JsonTokenType.PropertyName ||
                !TryReadString(ref reader, out var name))
            {
                return ClaudeCodeSettingsState.Invalid;
            }

            if (string.Equals(name, "command", StringComparison.Ordinal))
            {
                if (hasCommand || !TryReadStringValue(ref reader, out var value))
                {
                    return ClaudeCodeSettingsState.Invalid;
                }

                hasCommand = true;
                command = value;
            }
            else if (string.Equals(name, "type", StringComparison.Ordinal))
            {
                if (hasType ||
                    !TryReadStringValue(ref reader, out var value) ||
                    !string.Equals(value, "command", StringComparison.Ordinal))
                {
                    return ClaudeCodeSettingsState.Invalid;
                }

                hasType = true;
            }
            else
            {
                if (!reader.Read() || !SkipValue(ref reader))
                {
                    return ClaudeCodeSettingsState.Invalid;
                }
            }
        }

        if (!completed)
        {
            return ClaudeCodeSettingsState.Invalid;
        }

        if (!hasCommand)
        {
            return ClaudeCodeSettingsState.OtherStatusLine;
        }

        if (!hasType || command is null)
        {
            return ClaudeCodeSettingsState.Invalid;
        }

        return ClaudeCodeCommandMatcher.Match(command, expectedCommand);
    }

    private static bool SkipValue(ref Utf8JsonReader reader)
    {
        if (reader.TokenType is not (JsonTokenType.StartObject or JsonTokenType.StartArray))
        {
            return ValidateStringToken(ref reader);
        }

        var endToken = reader.TokenType == JsonTokenType.StartObject
            ? JsonTokenType.EndObject
            : JsonTokenType.EndArray;
        var startDepth = reader.CurrentDepth;
        while (reader.Read())
        {
            if (!ValidateStringToken(ref reader))
            {
                return false;
            }

            if (reader.TokenType == endToken && reader.CurrentDepth == startDepth)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ValidateStringToken(ref Utf8JsonReader reader)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName) ||
            !reader.ValueIsEscaped)
        {
            return true;
        }

        return HasValidEscapes(reader.ValueSpan);
    }

    private static bool HasValidEscapes(ReadOnlySpan<byte> value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != (byte)'\\')
            {
                continue;
            }

            if (++index >= value.Length)
            {
                return false;
            }

            if (value[index] != (byte)'u')
            {
                if (value[index] is not ((byte)'"' or (byte)'\\' or (byte)'/' or
                    (byte)'b' or (byte)'f' or (byte)'n' or (byte)'r' or (byte)'t'))
                {
                    return false;
                }

                continue;
            }

            if (index + 5 > value.Length ||
                !TryParseHex4(value.Slice(index + 1, 4), out var code))
            {
                return false;
            }

            index += 4;
            if (code is >= 0xDC00 and <= 0xDFFF)
            {
                return false;
            }

            if (code is < 0xD800 or > 0xDBFF)
            {
                continue;
            }

            if (index + 7 > value.Length ||
                value[index + 1] != (byte)'\\' ||
                value[index + 2] != (byte)'u' ||
                !TryParseHex4(value.Slice(index + 3, 4), out var low) ||
                low is < 0xDC00 or > 0xDFFF)
            {
                return false;
            }

            index += 6;
        }

        return true;
    }

    private static bool TryParseHex4(ReadOnlySpan<byte> value, out int code)
    {
        code = 0;
        foreach (var digit in value)
        {
            var numeric = digit switch
            {
                >= (byte)'0' and <= (byte)'9' => digit - (byte)'0',
                >= (byte)'a' and <= (byte)'f' => digit - (byte)'a' + 10,
                >= (byte)'A' and <= (byte)'F' => digit - (byte)'A' + 10,
                _ => -1,
            };
            if (numeric < 0)
            {
                return false;
            }

            code = (code << 4) | numeric;
        }

        return true;
    }

    private static bool TryReadStringValue(ref Utf8JsonReader reader, out string value)
    {
        value = string.Empty;
        if (!reader.Read() || reader.TokenType != JsonTokenType.String)
        {
            return false;
        }

        return TryReadString(ref reader, out value);
    }

    private static bool TryReadString(ref Utf8JsonReader reader, out string value)
    {
        try
        {
            var text = reader.GetString();
            if (text is null)
            {
                value = string.Empty;
                return false;
            }

            value = text;
            return true;
        }
        catch (InvalidOperationException)
        {
            value = string.Empty;
            return false;
        }
    }

    private static bool IsJsonWhitespace(ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            if (value is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasExistingFolder(string settingsPath)
    {
        try
        {
            var folder = Path.GetDirectoryName(settingsPath);
            return Directory.Exists(string.IsNullOrEmpty(folder) ? "." : folder);
        }
        catch (Exception exception) when (IsFileSystemFailure(exception))
        {
            return false;
        }
    }

    private static bool IsFileSystemFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
