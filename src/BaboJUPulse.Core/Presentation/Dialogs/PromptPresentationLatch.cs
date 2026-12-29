namespace BaboJUPulse.Core.Presentation.Dialogs;

/// <summary>
/// Tracks one modal prompt presentation. Rendered content or a normal modal dismissal
/// means the prompt was presented; an exception after Loaded but before ContentRendered
/// does not. Fallback reporting is latched so a failed notice or startup prompt reports
/// at most one fallback.
/// </summary>
public sealed class PromptPresentationLatch
{
    private bool _contentRendered;
    private bool _completedNormally;
    private bool _fallbackReported;

    public bool IsPresented => _contentRendered || _completedNormally;

    public void MarkContentRendered() => _contentRendered = true;

    public void MarkCompletedNormally() => _completedNormally = true;

    public bool ReportFallbackOnce(Action reportFallback)
    {
        ArgumentNullException.ThrowIfNull(reportFallback);
        if (IsPresented || _fallbackReported)
        {
            return false;
        }

        _fallbackReported = true;
        reportFallback();
        return true;
    }
}
