namespace BaboJUPulse.Core.SharedDomain.Notifications;

public sealed record NotificationPreferences
{
    public const int DefaultResourceHighPercent = 90;
    public const int DefaultResourceClearPercent = 85;
    public const int DefaultQuotaLowRemainingPercent = 10;
    public const int DefaultQuotaClearRemainingPercent = 15;

    public NotificationPreferences(
        bool isEnabled,
        bool resourceAlertsEnabled,
        bool quotaAlertsEnabled,
        int resourceHighPercent,
        int resourceClearPercent,
        int quotaLowRemainingPercent,
        int quotaClearRemainingPercent)
    {
        if (resourceHighPercent is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(resourceHighPercent),
                "The resource alert threshold must be between 1 and 100.");
        }

        if (resourceClearPercent < 0 || resourceClearPercent >= resourceHighPercent)
        {
            throw new ArgumentOutOfRangeException(
                nameof(resourceClearPercent),
                "The resource clear threshold must be below the alert threshold.");
        }

        if (quotaLowRemainingPercent is < 0 or > 99)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quotaLowRemainingPercent),
                "The quota alert threshold must be between 0 and 99 percent remaining.");
        }

        if (quotaClearRemainingPercent <= quotaLowRemainingPercent || quotaClearRemainingPercent > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quotaClearRemainingPercent),
                "The quota clear threshold must be above the alert threshold and at most 100 percent remaining.");
        }

        IsEnabled = isEnabled;
        ResourceAlertsEnabled = resourceAlertsEnabled;
        QuotaAlertsEnabled = quotaAlertsEnabled;
        ResourceHighPercent = resourceHighPercent;
        ResourceClearPercent = resourceClearPercent;
        QuotaLowRemainingPercent = quotaLowRemainingPercent;
        QuotaClearRemainingPercent = quotaClearRemainingPercent;
    }

    public static NotificationPreferences Default { get; } = new(
        isEnabled: false,
        resourceAlertsEnabled: false,
        quotaAlertsEnabled: false,
        resourceHighPercent: DefaultResourceHighPercent,
        resourceClearPercent: DefaultResourceClearPercent,
        quotaLowRemainingPercent: DefaultQuotaLowRemainingPercent,
        quotaClearRemainingPercent: DefaultQuotaClearRemainingPercent);

    public bool IsEnabled { get; }

    public bool ResourceAlertsEnabled { get; }

    public bool QuotaAlertsEnabled { get; }

    public int ResourceHighPercent { get; }

    public int ResourceClearPercent { get; }

    public int QuotaLowRemainingPercent { get; }

    public int QuotaClearRemainingPercent { get; }

    public static NotificationPreferencesValidationResult TryCreate(
        bool isEnabled,
        bool resourceAlertsEnabled,
        bool quotaAlertsEnabled,
        int resourceHighPercent,
        int resourceClearPercent,
        int quotaLowRemainingPercent,
        int quotaClearRemainingPercent)
    {
        try
        {
            return new NotificationPreferencesValidationResult(
                new NotificationPreferences(
                    isEnabled,
                    resourceAlertsEnabled,
                    quotaAlertsEnabled,
                    resourceHighPercent,
                    resourceClearPercent,
                    quotaLowRemainingPercent,
                    quotaClearRemainingPercent),
                Error: null);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return new NotificationPreferencesValidationResult(
                Preferences: null,
                exception.ParamName switch
                {
                    nameof(resourceHighPercent) =>
                        "Resource alert threshold must be a whole number from 1 to 100.",
                    nameof(resourceClearPercent) =>
                        "Resource clear threshold must be a whole number below the resource alert threshold.",
                    nameof(quotaLowRemainingPercent) =>
                        "Quota alert threshold must be a whole number from 1 to 100 percent used.",
                    nameof(quotaClearRemainingPercent) =>
                        "Quota clear threshold must be a whole number below the quota alert threshold.",
                    _ => "The notification thresholds are not valid.",
                });
        }
    }
}

public sealed record NotificationPreferencesValidationResult(
    NotificationPreferences? Preferences,
    string? Error)
{
    public bool IsValid => Preferences is not null;
}
