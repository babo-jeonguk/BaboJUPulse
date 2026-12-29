using BaboJUPulse.Core.Presentation.Dialogs;

namespace BaboJUPulse.Core.Tests;

public sealed class PromptPresentationLatchTests
{
    [Fact]
    public void LoadedThenPreRenderFailureReportsExactlyOneFallback()
    {
        var presentation = new PromptPresentationLatch();
        var display = new FaultingPromptDisplay(presentation);
        var fallbacks = new List<string>();

        _ = Assert.Throws<InvalidOperationException>(() =>
            display.ShowDialog(throwAfterLoaded: true, renderBeforeThrow: false));

        Assert.False(presentation.IsPresented);
        Assert.True(presentation.ReportFallbackOnce(() => fallbacks.Add("fallback")));
        Assert.False(presentation.ReportFallbackOnce(() => fallbacks.Add("duplicate")));
        Assert.Equal(["fallback"], fallbacks);
    }

    [Fact]
    public void PostRenderFailureAndNormalDismissalReportNoFallback()
    {
        var postRenderPresentation = new PromptPresentationLatch();
        var faultingDisplay = new FaultingPromptDisplay(postRenderPresentation);
        var postRenderFallbacks = new List<string>();

        _ = Assert.Throws<InvalidOperationException>(() =>
            faultingDisplay.ShowDialog(throwAfterLoaded: true, renderBeforeThrow: true));

        Assert.True(postRenderPresentation.IsPresented);
        Assert.False(postRenderPresentation.ReportFallbackOnce(
            () => postRenderFallbacks.Add("post-render")));
        Assert.Empty(postRenderFallbacks);

        var normalPresentation = new PromptPresentationLatch();
        var normalDisplay = new FaultingPromptDisplay(normalPresentation);
        var normalFallbacks = new List<string>();

        _ = normalDisplay.ShowDialog(throwAfterLoaded: false, renderBeforeThrow: false);
        normalPresentation.MarkCompletedNormally();

        Assert.True(normalPresentation.IsPresented);
        Assert.False(normalPresentation.ReportFallbackOnce(
            () => normalFallbacks.Add("normal")));
        Assert.Empty(normalFallbacks);
    }

    private sealed class FaultingPromptDisplay(PromptPresentationLatch presentation)
    {
        internal bool ShowDialog(bool throwAfterLoaded, bool renderBeforeThrow)
        {
            RaiseLoaded();
            if (renderBeforeThrow)
            {
                RaiseContentRendered();
            }

            if (throwAfterLoaded)
            {
                throw new InvalidOperationException("Injected modal display failure.");
            }

            return false;
        }

        private static void RaiseLoaded()
        {
            // Loaded alone is not delivery; the production latch has no Loaded transition.
        }

        private void RaiseContentRendered() => presentation.MarkContentRendered();
    }
}
