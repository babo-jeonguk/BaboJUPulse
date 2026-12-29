namespace BaboJUPulse.Core.Presentation.Dialogs;

/// <summary>
/// An exception after Loaded but before ContentRendered means that the prompt was not presented.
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
