namespace BaboJUPulse.Core.Presentation.Popup;

public enum TrayNoticeSeverity
{
    Information,
    Warning,
}

/// <summary>The message must not contain provider output, credentials, or local paths.</summary>
public sealed class TrayFeedbackNotice
{
    public TrayFeedbackNotice(string message, TrayNoticeSeverity severity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (severity is not (TrayNoticeSeverity.Information or TrayNoticeSeverity.Warning))
        {
            throw new ArgumentOutOfRangeException(nameof(severity));
        }

        Message = message;
        Severity = severity;
    }

    public string Message { get; }

    public TrayNoticeSeverity Severity { get; }

    public string SeverityLabel => Severity == TrayNoticeSeverity.Warning ? "Warning" : "Information";

    public string AccessibleName => $"{SeverityLabel}: {Message}";

    public string DismissAccessibleName => $"Dismiss {SeverityLabel.ToLowerInvariant()} notice: {Message}";
}
