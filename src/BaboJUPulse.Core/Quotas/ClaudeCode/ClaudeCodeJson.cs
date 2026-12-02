using System.Text.Json;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Strict shared JSON validation for the status-line payload and the local snapshot.
/// Duplicate property names are rejected at every object depth because the last-wins
/// behavior of a normal JSON DOM is not acceptable for quota data.
/// </summary>
internal static class ClaudeCodeJson
{
    internal static bool HasNoDuplicateProperties(ReadOnlySpan<byte> utf8)
    {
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

                        if (reader.GetString() is not { } name || !objects.Peek().Add(name))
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
}
