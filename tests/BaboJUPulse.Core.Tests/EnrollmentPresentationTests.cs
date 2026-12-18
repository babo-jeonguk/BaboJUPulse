using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class EnrollmentPresentationTests
{
    private static readonly ProviderId Codex = new("codex");
    private static readonly ProviderId Claude = new("claude-code");
    private static readonly ProviderId OpenCode = new("opencode-go");
    private static readonly ProviderId Antigravity = new("antigravity");

    [Fact]
    public void ProjectsApprovedSurfaceFactsAndNeutralNoticesByStableProviderId()
    {
        var codex = EnrollmentPresentation.Describe(Codex, "verbose codex display", "verbose detail");
        Assert.Equal("Codex", codex.DisplayName);
        Assert.Equal("Local app-server", codex.RowSubline);
        Assert.False(codex.HasNotice);
        Assert.Equal(string.Empty, codex.NoticeTitle);
        Assert.Equal(string.Empty, codex.NoticeSupport);
        Assert.Equal("Multiple accounts", codex.CardinalityPill);
        Assert.Equal(4, codex.Facts.Count);
        Assert.Equal(
            [
                "Windows-native Codex executable",
                "Short-lived local app-server",
                "Signed-in account and rate limits",
                "Distinct homes for additional accounts",
            ],
            codex.Facts.Select(fact => fact.Text).ToArray());

        AssertNotice(
            EnrollmentPresentation.Describe(Claude, "verbose", "verbose"),
            "Claude Code",
            "Subscription not verified",
            "Local context only",
            "Multiple accounts");
        AssertNotice(
            EnrollmentPresentation.Describe(OpenCode, "verbose", "verbose"),
            "OpenCode Go",
            "Workspace not verified",
            "Alias is not identity",
            "Multiple accounts");
        AssertNotice(
            EnrollmentPresentation.Describe(Antigravity, "verbose", "verbose"),
            "Antigravity",
            "CLI sign-in not verified",
            "Current sign-in only",
            "One account");
    }

    [Fact]
    public void CardinalityPillFollowsProviderPolicyRatherThanEnrolledCount()
    {
        foreach (var providerId in new[] { Codex, Claude, OpenCode, Antigravity })
        {
            var presentation = EnrollmentPresentation.Describe(providerId, providerId.Value, "detail");
            var expected = ProviderEnrollmentPolicy.AllowsMultipleAccounts(providerId.Value)
                ? "Multiple accounts"
                : "One account";
            Assert.Equal(expected, presentation.CardinalityPill);
        }
    }

    [Fact]
    public void DetailsPreserveOriginalGuidanceAndConsentWording()
    {
        var codex = EnrollmentPresentation.Describe(Codex, "Codex", "detail");
        Assert.Equal(string.Empty, codex.DetailsIntro);
        Assert.Equal(string.Empty, codex.ChooserDetailsIntro);
        Assert.Contains("Protection is at the Windows user boundary", DetailsText(codex), StringComparison.Ordinal);
        Assert.Contains("Leave blank only for the first Codex account", DetailsText(codex), StringComparison.Ordinal);
        Assert.Equal(
            "I consent to start the selected Codex app server and read quota for this account.",
            codex.FullConsent);

        var claude = EnrollmentPresentation.Describe(Claude, "Claude Code", "detail");
        Assert.Equal(
            "BaboJUPulse cannot verify which subscription or account produced these values for this local context.",
            claude.DetailsIntro);
        Assert.Contains("Distinct directories are not proof of distinct subscriptions", DetailsText(claude), StringComparison.Ordinal);
        Assert.Contains("An older Claude Code account enrolled before configuration directories were supported", DetailsText(claude), StringComparison.Ordinal);
        Assert.Contains("must remove and re-enroll before switching accounts or contexts", claude.FullConsent, StringComparison.Ordinal);

        var openCode = EnrollmentPresentation.Describe(OpenCode, "OpenCode Go", "detail");
        Assert.Equal(
            "BaboJUPulse cannot verify which workspace or subscription this key belongs to.",
            openCode.DetailsIntro);
        Assert.Contains("https://opencode.ai/inference/go/v1/usage", DetailsText(openCode), StringComparison.Ordinal);
        Assert.Contains("Usage: Read", DetailsText(openCode), StringComparison.Ordinal);
        Assert.Contains("OpenCode Console", DetailsText(openCode), StringComparison.Ordinal);
        Assert.Contains("current Windows user and machine", openCode.FullConsent, StringComparison.Ordinal);

        var antigravity = EnrollmentPresentation.Describe(Antigravity, "Antigravity", "detail");
        Assert.Equal(
            "BaboJUPulse cannot verify which subscription or account produced these values for this CLI sign-in.",
            antigravity.DetailsIntro);
        Assert.Contains("Command scripts, shims, and other executables are rejected", DetailsText(antigravity), StringComparison.Ordinal);
        Assert.Contains("close existing Antigravity sessions before each refresh", antigravity.FullConsent, StringComparison.Ordinal);
        Assert.Contains("remove and re-enroll after changing the CLI login", antigravity.FullConsent, StringComparison.Ordinal);
    }

    [Fact]
    public void ChooserDetailsAddVerificationNoticeOnlyForUnverifiedProvidersAndAvailabilityGuidance()
    {
        const string chooserNotice =
            "BaboJUPulse cannot verify which remote subscription an account actually uses; accounts are separated only by local context.";

        var codex = EnrollmentPresentation.Describe(Codex, "Codex", "detail");
        Assert.Equal(string.Empty, codex.ChooserDetailsIntro);
        foreach (var provider in new[] { Claude, OpenCode, Antigravity })
        {
            var presentation = EnrollmentPresentation.Describe(provider, provider.Value, "detail");
            Assert.Equal(chooserNotice, presentation.ChooserDetailsIntro);
        }

        var claudeDetails = EnrollmentPresentation.Describe(Claude, "Claude Code", "detail");
        Assert.Contains(
            claudeDetails.DetailsBlocks,
            block => block.Heading == "Directory");
        Assert.Contains(
            claudeDetails.ChooserDetailsBlocks,
            block => block.Heading == "Accounts"
                && block.Body.Contains("distinct local contexts", StringComparison.Ordinal));
        Assert.Contains(
            claudeDetails.ChooserDetailsBlocks,
            block => block.Heading == "Availability"
                && block.Body == "Providers that reached their limit are not listed.");
        Assert.Equal(
            claudeDetails.DetailsBlocks.Count + EnrollmentPresentation.AvailabilityBlocks.Count,
            claudeDetails.ChooserDetailsBlocks.Count);
    }

    [Fact]
    public void ProjectionPreservesEligibleProviderOrderAndFallbackBehavior()
    {
        IReadOnlyList<ProviderEnrollmentChoice> choices =
        [
            new ProviderEnrollmentChoice(OpenCode, "OpenCode Go (unverified local context)", "verbose"),
            new ProviderEnrollmentChoice(Codex, "Codex", "verbose"),
            new ProviderEnrollmentChoice(Antigravity, "Antigravity (unverified local context)", "verbose"),
            new ProviderEnrollmentChoice(Claude, "Claude Code (unverified local context)", "verbose"),
        ];

        var projected = EnrollmentPresentation.Project(choices);
        Assert.Equal(
            ["OpenCode Go", "Codex", "Antigravity", "Claude Code"],
            projected.Select(item => item.DisplayName).ToArray());
        Assert.Equal(
            ["Workspace not verified", "Local app-server", "CLI sign-in not verified", "Subscription not verified"],
            projected.Select(item => item.RowSubline).ToArray());

        var fallbackId = new ProviderId("custom-provider");
        var fallback = EnrollmentPresentation.Describe(fallbackId, "Custom Provider", "Custom detail");
        Assert.Equal("Custom Provider", fallback.DisplayName);
        Assert.Equal("Custom detail", fallback.RowSubline);
        Assert.False(fallback.HasNotice);
        Assert.Equal("One account", fallback.CardinalityPill);
        Assert.Empty(fallback.Facts);
    }

    [Fact]
    public void SelectionGuardReturnsRememberedEligibleProviderOrFirstRowOrNone()
    {
        var options = EnrollmentPresentation.Project(
        [
            new ProviderEnrollmentChoice(Codex, "Codex", "detail"),
            new ProviderEnrollmentChoice(Claude, "Claude Code", "detail"),
        ]);

        Assert.Equal(-1, EnrollmentPresentation.FindInitialSelectionIndex([], Codex));
        Assert.Equal(1, EnrollmentPresentation.FindInitialSelectionIndex(options, Claude));
        Assert.Equal(0, EnrollmentPresentation.FindInitialSelectionIndex(options, OpenCode));
        Assert.Equal(0, EnrollmentPresentation.FindInitialSelectionIndex(options, null));
    }

    [Fact]
    public void ReadinessFollowsErrorFieldsConsentAndReadyPrecedence()
    {
        var error = EnrollmentReadinessEvaluator.Evaluate(
            hasError: true,
            hasRequiredFields: false,
            hasConsent: false,
            isRebind: false);
        Assert.Equal(EnrollmentReadinessState.ResolveError, error.State);
        Assert.Equal("Resolve error", error.Caption);
        Assert.Equal(EnrollmentStatusTone.Error, error.Tone);
        Assert.False(error.CanConfirm);

        var fields = EnrollmentReadinessEvaluator.Evaluate(
            hasError: false,
            hasRequiredFields: false,
            hasConsent: false,
            isRebind: false);
        Assert.Equal(EnrollmentReadinessState.CompleteRequiredFields, fields.State);
        Assert.Equal("Complete required fields", fields.Caption);
        Assert.Equal(EnrollmentStatusTone.Pending, fields.Tone);
        Assert.False(fields.CanConfirm);

        var consent = EnrollmentReadinessEvaluator.Evaluate(
            hasError: false,
            hasRequiredFields: true,
            hasConsent: false,
            isRebind: false);
        Assert.Equal(EnrollmentReadinessState.ConsentRequired, consent.State);
        Assert.Equal("Consent required", consent.Caption);
        Assert.Equal(EnrollmentStatusTone.Pending, consent.Tone);
        Assert.False(consent.CanConfirm);

        var ready = EnrollmentReadinessEvaluator.Evaluate(
            hasError: false,
            hasRequiredFields: true,
            hasConsent: true,
            isRebind: false);
        Assert.Equal(EnrollmentReadinessState.ReadyToAdd, ready.State);
        Assert.Equal("Ready to add", ready.Caption);
        Assert.Equal(EnrollmentStatusTone.Ready, ready.Tone);
        Assert.True(ready.CanConfirm);

        var rebind = EnrollmentReadinessEvaluator.Evaluate(
            hasError: false,
            hasRequiredFields: true,
            hasConsent: true,
            isRebind: true);
        Assert.Equal(EnrollmentReadinessState.ReadyToRebind, rebind.State);
        Assert.Equal("Ready to rebind", rebind.Caption);
        Assert.Equal(EnrollmentStatusTone.Ready, rebind.Tone);
        Assert.True(rebind.CanConfirm);
    }

    [Fact]
    public void SessionStatePreservesProviderAcrossBackAndGuardsFinishedTransitions()
    {
        var state = new AddAccountSessionState();
        Assert.False(state.IsActive);
        state.Start();
        Assert.True(state.IsChoosing);
        Assert.True(state.IsActive);
        Assert.False(state.Continue(default));
        Assert.True(state.Continue(Claude));
        Assert.True(state.IsEnrolling);
        Assert.Equal(Claude, state.SelectedProvider);
        Assert.False(state.Continue(Codex));
        Assert.True(state.Complete());
        Assert.False(state.IsActive);
        Assert.Equal(AddAccountStep.Completed, state.Step);
        Assert.False(state.Back());
        Assert.False(state.Cancel());

        var backed = new AddAccountSessionState();
        backed.Start();
        Assert.True(backed.Continue(Claude));
        Assert.True(backed.Back());
        Assert.True(backed.IsChoosing);
        Assert.Equal(Claude, backed.SelectedProvider);

        var options = EnrollmentPresentation.Project(
        [
            new ProviderEnrollmentChoice(Codex, "Codex", "detail"),
            new ProviderEnrollmentChoice(Claude, "Claude Code", "detail"),
        ]);
        Assert.Equal(1, backed.ResolveChooserIndex(options));
        Assert.True(backed.Continue(Codex));
        Assert.True(backed.Cancel());
        Assert.Equal(AddAccountStep.Canceled, backed.Step);
        Assert.False(backed.IsActive);
        Assert.False(backed.Continue(OpenCode));
        Assert.False(backed.Cancel());
    }

    private static void AssertNotice(
        ProviderEnrollmentPresentation presentation,
        string displayName,
        string notice,
        string support,
        string pill)
    {
        Assert.Equal(displayName, presentation.DisplayName);
        Assert.Equal(notice, presentation.RowSubline);
        Assert.True(presentation.HasNotice);
        Assert.Equal(notice, presentation.NoticeTitle);
        Assert.Equal(support, presentation.NoticeSupport);
        Assert.Equal(pill, presentation.CardinalityPill);
        Assert.Equal(4, presentation.Facts.Count);
        Assert.All(presentation.Facts, fact => Assert.False(string.IsNullOrWhiteSpace(fact.IconKey)));
    }

    private static string DetailsText(ProviderEnrollmentPresentation presentation) =>
        string.Join(
            "\n",
            presentation.DetailsBlocks.Select(block =>
                string.IsNullOrEmpty(block.Heading)
                    ? block.Body
                    : $"{block.Heading}\n{block.Body}"));
}
