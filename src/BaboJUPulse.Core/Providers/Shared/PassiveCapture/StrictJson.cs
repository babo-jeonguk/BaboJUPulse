using System.Text.Json;
using System.Text.Unicode;

namespace BaboJUPulse.Core.Providers.Shared.PassiveCapture;

/// <summary>
/// Strict shared JSON validation for passive payloads and local snapshots. Invalid UTF-8,
/// malformed escaped UTF-16, and duplicate property names are rejected at every object
/// depth because the last-wins behavior of a normal JSON DOM is not acceptable for quota
/// data.
/// </summary>
internal static class StrictJson
{
    internal static bool HasNoDuplicateProperties(ReadOnlySpan<byte> utf8)
    {
        if (!Utf8.IsValid(utf8))
        {
            return false;
        }

        try
        {
            var reader = new Utf8JsonReader(
                utf8,
                new JsonReaderOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                });
            var objects = new Stack<HashSet<string>>();
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        objects.Push(new HashSet<string>(StringComparer.Ordinal));
                        break;
                    case JsonTokenType.EndObject:
                        if (objects.Count > 0)
                        {
                            _ = objects.Pop();
                        }

                        break;
                    case JsonTokenType.PropertyName:
                        if (objects.Count == 0)
                        {
                            return false;
                        }

                        if (!TryGetString(ref reader, out var name) ||
                            name is not { } propertyName ||
                            !objects.Peek().Add(propertyName))
                        {
                            return false;
                        }

                        break;
                    case JsonTokenType.String when reader.ValueIsEscaped:
                        if (!TryGetString(ref reader, out _))
                        {
                            return false;
                        }

                        break;
                }
            }

            return objects.Count == 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryGetString(ref Utf8JsonReader reader, out string? value)
    {
        try
        {
            value = reader.GetString();
            return value is not null;
        }
        catch (InvalidOperationException)
        {
            // The reader rejects malformed escaped UTF-16, such as an unpaired surrogate,
            // through this documented transcoding exception.
            value = null;
            return false;
        }
    }
}
