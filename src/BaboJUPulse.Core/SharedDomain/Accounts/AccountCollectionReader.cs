using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Strict, bounded reader for the versioned **Account Collection**. Envelope corruption
/// fails closed; record problems are isolated and make the collection read-only. The
/// reader never exposes raw record content.
/// </summary>
internal static class AccountCollectionReader
{
    private const int LegacyVersion = 2;
    private const string CaptureGenerationKey = "captureGeneration";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    internal static LocalAccountLoadResult Read(AccountFileReadResult read, ProviderCatalog providers) =>
        read.Status switch
        {
            AccountFileReadStatus.Missing => LocalAccountLoadResult.Missing,
            AccountFileReadStatus.TooLarge => Unreadable(),
            AccountFileReadStatus.Success => Parse(read.Text, providers),
            _ => Unreadable(),
        };

    private static LocalAccountLoadResult Unreadable() => new([], [], true, false);

    private static LocalAccountLoadResult Parse(string text, ProviderCatalog providers)
    {
        if (!HasNoDuplicateProperties(text))
        {
            return Unreadable();
        }

        try
        {
            using var document = JsonDocument.Parse(
                text,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 32,
                });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !TryReadVersion(root, out var version))
            {
                return Unreadable();
            }

            return version switch
            {
                LegacyVersion => ParseLegacy(root, providers),
                AccountCollectionFile.CurrentVersion => ParseCollection(root, providers),
                _ => Unreadable(),
            };
        }
        catch (JsonException)
        {
            return Unreadable();
        }
        catch (InvalidOperationException)
        {
            return Unreadable();
        }
    }

    private static bool TryReadVersion(JsonElement root, out int version)
    {
        version = 0;
        return root.TryGetProperty("version", out var element) &&
            element.ValueKind == JsonValueKind.Number &&
            element.TryGetInt32(out version);
    }

    private static LocalAccountLoadResult ParseLegacy(JsonElement root, ProviderCatalog providers)
    {
        if (!root.TryGetProperty("account", out var accountElement) ||
            accountElement.ValueKind != JsonValueKind.Object)
        {
            return Unreadable();
        }

        var record = TryDeserialize(accountElement);
        if (record is null)
        {
            return new LocalAccountLoadResult(
                [],
                [new AccountCollectionProblem(
                    AccountCollectionProblemKind.InvalidRecord,
                    null,
                    "The saved account record is invalid.")],
                false,
                true);
        }

        return Validate([record], providers, isLegacyVersion2: true);
    }

    private static LocalAccountLoadResult ParseCollection(JsonElement root, ProviderCatalog providers)
    {
        if (!root.TryGetProperty("accounts", out var accountsElement) ||
            accountsElement.ValueKind != JsonValueKind.Array)
        {
            return Unreadable();
        }

        if (accountsElement.GetArrayLength() > LocalAccountStore.MaximumParsedRecords)
        {
            return Unreadable();
        }

        var records = new List<AccountConfiguration>(accountsElement.GetArrayLength());
        var problems = new List<AccountCollectionProblem>();
        foreach (var element in accountsElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object || TryDeserialize(element) is not { } record)
            {
                problems.Add(new AccountCollectionProblem(
                    AccountCollectionProblemKind.InvalidRecord,
                    null,
                    "A saved account record is invalid."));
                continue;
            }

            records.Add(record);
        }

        var validated = Validate(records, providers, isLegacyVersion2: false);
        return problems.Count == 0
            ? validated
            : new LocalAccountLoadResult(
                validated.Accounts,
                [.. validated.Problems, .. problems],
                false,
                false);
    }

    private static AccountConfiguration? TryDeserialize(JsonElement element)
    {
        try
        {
            var record = element.Deserialize<AccountConfiguration>(SerializerOptions);
            return record is not null && record.IsUsable(out _) ? record : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static LocalAccountLoadResult Validate(
        List<AccountConfiguration> records,
        ProviderCatalog providers,
        bool isLegacyVersion2)
    {
        var problems = new List<AccountCollectionProblem>();
        var limitExceeded = records.Count > LocalAccountStore.MaximumEnrollmentSlots;
        if (limitExceeded)
        {
            problems.Add(new AccountCollectionProblem(
                AccountCollectionProblemKind.AccountLimitExceeded,
                null,
                "The saved collection exceeds the supported account limit."));
        }

        var duplicateIds = records
            .GroupBy(record => record.AccountId)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet();
        var duplicateProviders = records
            .Where(record => !providers.AllowsMultipleAccounts(record.ProviderId))
            .GroupBy(record => record.ProviderId, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        var duplicateGenerations = records
            .Select(record => (record.ProviderId, Generation: ReadCaptureGeneration(record)))
            .Where(pair => pair.Generation is not null)
            .GroupBy(pair => pair)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet();

        foreach (var record in records)
        {
            if (duplicateIds.Contains(record.AccountId))
            {
                problems.Add(new AccountCollectionProblem(
                    AccountCollectionProblemKind.DuplicateAccountId,
                    record.AccountId,
                    "More than one saved account uses this local account identifier."));
                continue;
            }

            var generation = ReadCaptureGeneration(record);
            if (generation is not null &&
                duplicateGenerations.Contains((record.ProviderId, generation)))
            {
                problems.Add(new AccountCollectionProblem(
                    AccountCollectionProblemKind.DuplicateCaptureGeneration,
                    record.AccountId,
                    "More than one saved account uses this capture generation."));
            }

            if (duplicateProviders.Contains(record.ProviderId))
            {
                problems.Add(new AccountCollectionProblem(
                    AccountCollectionProblemKind.DuplicateProvider,
                    record.AccountId,
                    "More than one saved account uses a provider that permits only one account."));
            }
        }

        var quarantined = problems
            .Select(problem => problem.AccountId.GetValueOrDefault())
            .Where(accountId => accountId != Guid.Empty)
            .ToHashSet();
        if (limitExceeded)
        {
            quarantined.UnionWith(records.Select(record => record.AccountId));
        }

        var usable = records
            .Where(record => !quarantined.Contains(record.AccountId))
            .ToArray();

        return new LocalAccountLoadResult(usable, problems, false, isLegacyVersion2);
    }

    private static string? ReadCaptureGeneration(AccountConfiguration record)
    {
        if (record.AuthorizationKind != QuotaAuthorizationKind.LocalCapture ||
            !record.ProviderSettings.TryGetValue(CaptureGenerationKey, out var generation) ||
            string.IsNullOrWhiteSpace(generation))
        {
            return null;
        }

        return Guid.TryParseExact(generation, "D", out var parsed)
            ? parsed.ToString("D")
            : generation;
    }

    private static bool HasNoDuplicateProperties(string text)
    {
        try
        {
            var reader = new Utf8JsonReader(
                StrictUtf8.GetBytes(text),
                new JsonReaderOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 32,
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
                        if (objects.Count == 0 ||
                            reader.GetString() is not { } name ||
                            !objects.Peek().Add(name))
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
