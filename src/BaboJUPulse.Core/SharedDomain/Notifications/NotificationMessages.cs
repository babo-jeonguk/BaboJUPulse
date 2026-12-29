namespace BaboJUPulse.Core.SharedDomain.Notifications;

/// <summary>
/// The supported resource metrics for a local notification. GPU shared memory is excluded
/// because it has no verified percentage denominator, and temperature remains deferred.
/// </summary>
internal enum NotificationMetric
{
    CpuUtilization,
    RamUsage,
    GpuUtilization,
    DedicatedGpuMemory,
}

public enum NotificationSeverity
{
    Info,
    Warning,
}

internal enum NotificationCandidateKind
{
    ResourceHigh,
    QuotaLow,
    QuotaExhausted,
    QuotaRecovery,
}

internal enum NotificationConditionKind
{
    Resource,
    Quota,
}

/// <summary>
/// A stable condition identity. A resource condition is keyed by metric; a quota condition
/// is keyed by local account, provider, and the provider-scoped window key. An alias,
/// index, or formatted value is never part of the key.
/// </summary>
internal sealed record NotificationConditionKey(
    NotificationConditionKind Kind,
    NotificationMetric? Metric,
    Guid? AccountId,
    string? ProviderId,
    string? WindowKey)
{
    public static NotificationConditionKey ForResource(NotificationMetric metric) =>
        new(NotificationConditionKind.Resource, metric, null, null, null);

    public static NotificationConditionKey ForQuota(Guid accountId, string providerId, string windowKey) =>
        new(NotificationConditionKind.Quota, null, accountId, providerId, windowKey);

    internal string SortKey => Kind switch
    {
        NotificationConditionKind.Resource => $"resource:{Metric}",
        NotificationConditionKind.Quota => $"quota:{AccountId:D}:{ProviderId}:{WindowKey}",
        _ => "unknown",
    };
}

/// <summary>
/// One deterministic notification candidate. The title and body are bounded and sanitized
/// by <see cref="NotificationMessage"/>; they never contain an account ID, alias, token,
/// path, key, or raw provider payload.
/// </summary>
internal sealed record NotificationCandidate(
    NotificationConditionKey Key,
    NotificationCandidateKind Kind,
    string Title,
    string Body,
    NotificationSeverity Severity,
    DateTimeOffset EvaluatedAt);

/// <summary>
/// The bounded, sanitized text submitted to the operating system. A successful submission
/// is not proof that the user saw it: Windows and the user may suppress or hide it.
/// </summary>
public sealed record NotificationMessage
{
    public const int MaximumTitleLength = 63;
    public const int MaximumBodyLength = 255;

    public NotificationMessage(string title, string body, NotificationSeverity severity)
    {
        Title = Normalize(title, MaximumTitleLength, nameof(title));
        Body = Normalize(body, MaximumBodyLength, nameof(body));
        Severity = severity;
    }

    public string Title { get; }

    public string Body { get; }

    public NotificationSeverity Severity { get; }

    private static string Normalize(string value, int maximumLength, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);

        var builder = new System.Text.StringBuilder(value.Length);
        var previousWasSpace = false;
        foreach (var character in value.Trim())
        {
            var normalized = char.IsControl(character) ? ' ' : character;
            if (normalized == ' ')
            {
                if (previousWasSpace)
                {
                    continue;
                }

                previousWasSpace = true;
            }
            else
            {
                previousWasSpace = false;
            }

            builder.Append(normalized);
        }

        var result = builder.ToString();
        if (result.Length <= maximumLength)
        {
            return result;
        }

        return result[..maximumLength].TrimEnd();
    }
}

public enum NotificationDeliveryOutcome
{
    Delivered,
    Unavailable,
    Rejected,
}

public readonly record struct NotificationDeliveryResult(NotificationDeliveryOutcome Outcome)
{
    public static NotificationDeliveryResult Delivered { get; } = new(NotificationDeliveryOutcome.Delivered);

    public static NotificationDeliveryResult Unavailable { get; } = new(NotificationDeliveryOutcome.Unavailable);

    public static NotificationDeliveryResult Rejected { get; } = new(NotificationDeliveryOutcome.Rejected);
}

/// <summary>
/// The narrow delivery boundary. A sink failure or suppression is reported to the caller
/// but never changes monitoring or quota state, and it is never retried automatically.
/// </summary>
public interface INotificationSink
{
    NotificationDeliveryResult Publish(NotificationMessage message);
}
