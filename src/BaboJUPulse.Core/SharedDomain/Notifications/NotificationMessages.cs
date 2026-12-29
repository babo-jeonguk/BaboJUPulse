namespace BaboJUPulse.Core.SharedDomain.Notifications;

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

internal sealed record NotificationCandidate(
    NotificationConditionKey Key,
    NotificationCandidateKind Kind,
    string Title,
    string Body,
    NotificationSeverity Severity,
    DateTimeOffset EvaluatedAt);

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

public interface INotificationSink
{
    NotificationDeliveryResult Publish(NotificationMessage message);
}
