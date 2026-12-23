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
        var claude = EnrollmentPresentation.Describe(Claude, "verbose", "verbose");
        Assert.Equal("Claude Code", claude.DisplayName);
        Assert.Equal("Local claude.exe", claude.RowSubline);
        Assert.False(claude.HasNotice);
        Assert.Equal("Multiple accounts", claude.CardinalityPill);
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
    public void DetailsKeepEveryDisclosureAsShortLabeledFacts()
    {
        AssertFacts(
            Codex,
            ("Contacts", "OpenAI"),
            ("Stores", "keyed fingerprint"),
            ("Never stores", "Tokens, email"));
        AssertFacts(
            Claude,
            ("Runs", "claude.exe, only while reading"),
            ("Contacts", "Anthropic"),
            ("Reads", "Plan limits of the folder's sign-in"),
            ("Never touches", "Logins, settings, transcripts"));
        AssertFacts(
            OpenCode,
            ("Key stored in", "Windows Credential Manager"),
            ("Key sent to", "opencode.ai/console/api/go/status"),
            ("If that fails, to", "opencode.ai/inference/go/v1/usage"),
            ("Key scope", "Prefer restricted Usage: Read"),
            ("Revoke in", "OpenCode Console"));
        AssertFacts(
            Antigravity,
            ("Runs", "Once per Refresh"),
            ("Accepts", "Google-signed antigravity.exe or agy.exe"),
            ("Each Refresh", "Close Antigravity sessions first"),
            ("New login or file", "Remove, then add again"));
    }

    [Fact]
    public void ConsentNamesTheActionAndItsPurposeInOneSentence()
    {
        AssertConsent(Codex, "start this Codex app-server", "read this account's quota");
        AssertConsent(
            Claude,
            "start claude.exe with this folder now, every 10 minutes, and on Refresh",
            "read its plan limits");
        AssertConsent(OpenCode, "store this key in Windows Credential Manager", "send it to the OpenCode Console and usage endpoints to read quota");
        AssertConsent(Antigravity, "inspect this executable now", "run its fixed quota command once each time I select Refresh");
        Assert.DoesNotContain(
            "I confirm",
            EnrollmentPresentation.Describe(Antigravity, "verbose", "verbose").Consent,
            StringComparison.Ordinal);
    }

    [Fact]
    public void FallbackPresentationRemainsNeutralAndExplicit()
    {
        var fallbackId = new ProviderId("custom-provider");
        var fallback = EnrollmentPresentation.Describe(fallbackId, "Custom Provider", "Custom detail");
        Assert.Equal("Custom Provider", fallback.DisplayName);
        Assert.Equal("Custom detail", fallback.RowSubline);
        Assert.False(fallback.HasNotice);
        Assert.Equal("One account", fallback.CardinalityPill);
        Assert.Empty(fallback.Facts);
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
    }

    private static void AssertFacts(ProviderId providerId, params (string Label, string Text)[] expected)
    {
        var facts = EnrollmentPresentation.Describe(providerId, "verbose", "verbose").Facts;
        Assert.InRange(facts.Count, 1, 5);
        Assert.All(facts, fact =>
        {
            Assert.False(string.IsNullOrWhiteSpace(fact.IconKey));
            Assert.InRange(fact.Label.Length, 1, 20);
            Assert.InRange(fact.Text.Length, 1, 46);
        });
        foreach (var (label, text) in expected)
        {
            Assert.Contains(text, Assert.Single(facts, fact => fact.Label == label).Text, StringComparison.Ordinal);
        }
    }

    private static void AssertConsent(ProviderId providerId, params string[] expected)
    {
        var consent = EnrollmentPresentation.Describe(providerId, "verbose", "verbose").Consent;
        Assert.StartsWith("I consent to ", consent, StringComparison.Ordinal);
        Assert.DoesNotContain(". ", consent, StringComparison.Ordinal);
        foreach (var text in expected)
        {
            Assert.Contains(text, consent, StringComparison.Ordinal);
        }
    }
}
