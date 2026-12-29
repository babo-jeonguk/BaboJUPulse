using BaboJUPulse.Core.SharedDomain.Notifications;

namespace BaboJUPulse.Core.Tests;

public sealed class NotificationPreferencesDraftTests
{
    private static readonly NotificationPreferences Configured = new(
        isEnabled: true,
        resourceAlertsEnabled: true,
        quotaAlertsEnabled: true,
        resourceHighPercent: 80,
        resourceClearPercent: 70,
        quotaLowRemainingPercent: 20,
        quotaClearRemainingPercent: 30);

    [Fact]
    public void AppliedPreferencesLoadValidAndCleanWithFocusedTooltips()
    {
        var draft = new NotificationPreferencesDraft(Configured);

        Assert.True(draft.IsEnabled);
        Assert.True(draft.ResourceAlertsEnabled);
        Assert.True(draft.QuotaAlertsEnabled);
        Assert.Equal("80", draft.ResourceHigh.RawText);
        Assert.Equal("70", draft.ResourceClear.RawText);
        Assert.Equal("80", draft.QuotaLow.RawText);
        Assert.Equal("70", draft.QuotaClear.RawText);
        Assert.True(draft.IsValid);
        Assert.False(draft.IsDirty);
        Assert.False(draft.HasInvalidThresholds);
        Assert.Contains("1 to 100", draft.ResourceHigh.TooltipText, StringComparison.Ordinal);
        Assert.Contains("below the alert", draft.ResourceClear.TooltipText, StringComparison.Ordinal);
        Assert.Contains("not a guaranteed reset", draft.QuotaClear.TooltipText, StringComparison.Ordinal);
    }

    [Fact]
    public void QuotaThresholdsAreEditedAsUsedAndSavedAsRemaining()
    {
        var draft = new NotificationPreferencesDraft(Configured);

        Assert.True(draft.TryBuild(out var unchanged, out _));
        Assert.Equal(Configured, unchanged);

        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "95");
        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "60");
        Assert.True(draft.TryBuild(out var preferences, out _));
        var built = Assert.IsType<NotificationPreferences>(preferences);
        Assert.Equal(5, built.QuotaLowRemainingPercent);
        Assert.Equal(40, built.QuotaClearRemainingPercent);

        draft.AcceptApplied(built);
        Assert.False(draft.IsDirty);
        Assert.Equal("95", draft.QuotaLow.RawText);
        Assert.Equal("60", draft.QuotaClear.RawText);
    }

    [Fact]
    public void ThresholdAccessibleNamesCarryTheDisplayedUnit()
    {
        var draft = new NotificationPreferencesDraft(NotificationPreferences.Default);

        Assert.Equal(NotificationThresholdKind.ResourceHigh, draft.ResourceHigh.Kind);
        Assert.Equal(NotificationThresholdKind.ResourceClear, draft.ResourceClear.Kind);
        Assert.Equal(NotificationThresholdKind.QuotaLow, draft.QuotaLow.Kind);
        Assert.Equal(NotificationThresholdKind.QuotaClear, draft.QuotaClear.Kind);
        Assert.EndsWith("percent", draft.ResourceHigh.AccessibleName, StringComparison.Ordinal);
        Assert.EndsWith("percent", draft.ResourceClear.AccessibleName, StringComparison.Ordinal);
        Assert.EndsWith("percent used", draft.QuotaLow.AccessibleName, StringComparison.Ordinal);
        Assert.EndsWith("percent used", draft.QuotaClear.AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public void TextEntryStripsNonDigitsCapsIntrinsicBoundsAndAllowsTemporaryBlank()
    {
        var draft = new NotificationPreferencesDraft(Configured);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "1a5b0");
        Assert.Equal("100", draft.ResourceHigh.RawText);
        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "999999999999");
        Assert.Equal("100", draft.ResourceHigh.RawText);
        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "150");
        Assert.Equal("99", draft.ResourceClear.RawText);
        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "999");
        Assert.Equal("100", draft.QuotaLow.RawText);
        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "-");
        Assert.Equal(string.Empty, draft.QuotaClear.RawText);

        Assert.True(draft.IsDirty);
        Assert.True(draft.HasInvalidThresholds);
        Assert.False(draft.ResourceHigh.IsInvalid);
        Assert.False(draft.ResourceClear.IsInvalid);
        Assert.True(draft.QuotaLow.IsInvalid);
        Assert.True(draft.QuotaClear.IsInvalid);
        Assert.False(draft.IsValid);
        Assert.False(draft.TryBuild(out var preferences, out var error));
        Assert.Null(preferences);
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.Equal("Fix invalid thresholds to apply.", draft.ApplyTooltip);
    }

    [Theory]
    [InlineData(NotificationThresholdKind.ResourceHigh, NotificationThresholdKind.ResourceClear, "1 to 100")]
    [InlineData(NotificationThresholdKind.ResourceClear, NotificationThresholdKind.ResourceHigh, "0 to 99")]
    [InlineData(NotificationThresholdKind.QuotaLow, NotificationThresholdKind.QuotaClear, "1 to 100")]
    [InlineData(NotificationThresholdKind.QuotaClear, NotificationThresholdKind.QuotaLow, "0 to 99")]
    public void ValidationMessagePrioritizesAnUnparsablePartnerBoundsMessage(
        NotificationThresholdKind unparsable,
        NotificationThresholdKind partner,
        string expectedBoundsFragment)
    {
        var draft = new NotificationPreferencesDraft(Configured);
        draft.SetThresholdText(partner, "50");
        draft.SetThresholdText(unparsable, string.Empty);

        Assert.False(draft.IsValid);
        Assert.False(draft.TryBuild(out _, out var error));
        Assert.NotNull(error);
        Assert.Contains(expectedBoundsFragment, error, StringComparison.Ordinal);
        Assert.DoesNotContain("above the clear", error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("below the alert", error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("above the alert", error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("below the clear", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StrictOrderingAndBoundsAreNeverLoosened()
    {
        var draft = new NotificationPreferencesDraft(Configured);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "70");
        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "70");
        Assert.False(draft.IsValid);
        Assert.Contains("above", draft.ResourceHigh.ValidationMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("below", draft.ResourceClear.ValidationMessage, StringComparison.OrdinalIgnoreCase);
        Assert.False(draft.TryBuild(out _, out _));

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "71");
        Assert.True(draft.IsValid);
        Assert.True(draft.TryBuild(out var preferences, out var error));
        Assert.Null(error);
        var built = Assert.IsType<NotificationPreferences>(preferences);
        Assert.Equal(71, built.ResourceHighPercent);
        Assert.Equal(70, built.ResourceClearPercent);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "0");
        Assert.False(draft.IsValid);
        Assert.True(draft.ResourceHigh.IsInvalid);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "90");
        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "30");
        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "30");
        Assert.False(draft.IsValid);
        Assert.Contains("below", draft.QuotaClear.ValidationMessage, StringComparison.OrdinalIgnoreCase);
        Assert.False(draft.TryBuild(out _, out _));

        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "29");
        Assert.True(draft.IsValid);
        Assert.True(draft.TryBuild(out var quotaPreferences, out _));
        var builtQuota = Assert.IsType<NotificationPreferences>(quotaPreferences);
        Assert.Equal(70, builtQuota.QuotaLowRemainingPercent);
        Assert.Equal(71, builtQuota.QuotaClearRemainingPercent);
    }

    [Fact]
    public void SliderSyncClampsAtPartnerConstraintsAndTextDoesNotCoercePartner()
    {
        var draft = new NotificationPreferencesDraft(Configured);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "75");
        Assert.Equal(75d, draft.ResourceHigh.SliderValue);
        Assert.Equal(0d, draft.ResourceClear.Minimum);
        Assert.Equal(74d, draft.ResourceClear.Maximum);

        Assert.True(draft.SetThresholdFromSlider(NotificationThresholdKind.ResourceClear, 90));
        Assert.Equal("74", draft.ResourceClear.RawText);
        Assert.Equal(74d, draft.ResourceClear.SliderValue);
        Assert.Equal(75d, draft.ResourceHigh.Minimum);
        Assert.Equal(75d, draft.ResourceHigh.SliderValue);
        Assert.True(draft.IsValid);

        Assert.True(draft.SetThresholdFromSlider(NotificationThresholdKind.ResourceHigh, 200));
        Assert.Equal("100", draft.ResourceHigh.RawText);
        Assert.Equal(99d, draft.ResourceClear.Maximum);
        Assert.True(draft.SetThresholdFromSlider(NotificationThresholdKind.ResourceHigh, -10));
        Assert.Equal("75", draft.ResourceHigh.RawText);

        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "85");
        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "80");
        Assert.Equal("80", draft.ResourceHigh.RawText);
        Assert.Equal("85", draft.ResourceClear.RawText);
        Assert.False(draft.IsValid);
        Assert.Equal(86d, draft.ResourceHigh.Minimum);
        Assert.Equal(86d, draft.ResourceHigh.SliderValue);
        Assert.Equal(79d, draft.ResourceClear.Maximum);
        Assert.Equal(79d, draft.ResourceClear.SliderValue);
        Assert.Equal("80", draft.ResourceHigh.RawText);
        Assert.Equal("85", draft.ResourceClear.RawText);
        Assert.Contains("above", draft.ResourceHigh.ValidationMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("below", draft.ResourceClear.ValidationMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(draft.ResourceHigh.IsInvalid);
        Assert.True(draft.ResourceClear.IsInvalid);

        Assert.True(draft.SetThresholdFromSlider(NotificationThresholdKind.ResourceHigh, 86));
        Assert.Equal("86", draft.ResourceHigh.RawText);
        Assert.Equal("85", draft.ResourceClear.RawText);
        Assert.True(draft.IsValid);

        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "90");
        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "84");
        Assert.Equal(85d, draft.QuotaLow.Minimum);
        Assert.Equal(89d, draft.QuotaClear.Maximum);
        Assert.True(draft.SetThresholdFromSlider(NotificationThresholdKind.QuotaLow, 1));
        Assert.Equal("85", draft.QuotaLow.RawText);
        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "80");
        Assert.True(draft.SetThresholdFromSlider(NotificationThresholdKind.QuotaClear, 100));
        Assert.Equal("84", draft.QuotaClear.RawText);
        Assert.True(draft.IsValid);
    }

    [Fact]
    public void NormalizationRestoresBlankFromPartnerAndNeverFakesEquality()
    {
        var draft = new NotificationPreferencesDraft(Configured);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "");
        Assert.False(draft.IsValid);
        Assert.True(draft.NormalizeThreshold(NotificationThresholdKind.ResourceHigh));
        Assert.Equal("71", draft.ResourceHigh.RawText);
        Assert.True(draft.IsValid);

        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "");
        Assert.False(draft.IsValid);
        Assert.True(draft.NormalizeThreshold(NotificationThresholdKind.ResourceClear));
        Assert.Equal("70", draft.ResourceClear.RawText);
        Assert.True(draft.IsValid);

        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "");
        Assert.True(draft.NormalizeThreshold(NotificationThresholdKind.QuotaLow));
        Assert.Equal("71", draft.QuotaLow.RawText);
        Assert.True(draft.IsValid);

        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "");
        Assert.True(draft.NormalizeThreshold(NotificationThresholdKind.QuotaClear));
        Assert.Equal("70", draft.QuotaClear.RawText);
        Assert.True(draft.IsValid);

        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "71");
        Assert.False(draft.IsValid);
        draft.NormalizeThreshold(NotificationThresholdKind.ResourceClear);
        draft.NormalizeThreshold(NotificationThresholdKind.ResourceHigh);
        Assert.Equal("71", draft.ResourceClear.RawText);
        Assert.Equal("71", draft.ResourceHigh.RawText);
        Assert.False(draft.IsValid);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "0");
        draft.NormalizeThreshold(NotificationThresholdKind.ResourceHigh);
        Assert.Equal("1", draft.ResourceHigh.RawText);
        Assert.False(draft.IsValid);
    }

    [Fact]
    public void MasterOffRestoresInvalidPairsPreservesTogglesAndDimStatesAreAuthoritative()
    {
        var draft = new NotificationPreferencesDraft(Configured);
        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "60");
        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "65");
        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "65");
        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "70");
        Assert.True(draft.ResourcePairInvalid);
        Assert.True(draft.QuotaPairInvalid);

        Assert.True(draft.SetNotificationsEnabled(false));
        Assert.True(draft.LastChangeRestoredInvalidThresholds);

        Assert.False(draft.IsEnabled);
        Assert.True(draft.ResourceAlertsEnabled);
        Assert.True(draft.QuotaAlertsEnabled);
        Assert.Equal("80", draft.ResourceHigh.RawText);
        Assert.Equal("70", draft.ResourceClear.RawText);
        Assert.Equal("80", draft.QuotaLow.RawText);
        Assert.Equal("70", draft.QuotaClear.RawText);
        Assert.True(draft.IsValid);
        Assert.False(draft.ResourceThresholdsEnabled);
        Assert.False(draft.QuotaThresholdsEnabled);
        Assert.False(draft.CategoryTogglesEnabled);
        Assert.True(draft.HeadIconMuted);
        Assert.False(draft.ResourceBodyDimmed);
        Assert.False(draft.QuotaBodyDimmed);

        Assert.False(draft.SetResourceAlertsEnabled(false));
        Assert.True(draft.ResourceAlertsEnabled);

        Assert.True(draft.SetNotificationsEnabled(true));
        Assert.False(draft.LastChangeRestoredInvalidThresholds);
        Assert.True(draft.IsEnabled);
        Assert.True(draft.ResourceAlertsEnabled);
        Assert.True(draft.QuotaAlertsEnabled);
        Assert.True(draft.ResourceThresholdsEnabled);
        Assert.True(draft.QuotaThresholdsEnabled);
        Assert.False(draft.HeadIconMuted);
    }

    [Fact]
    public void CategoryOffRestoresOnlyItsInvalidPairAndKeepsItsSwitchUsable()
    {
        var draft = new NotificationPreferencesDraft(Configured);
        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "60");
        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "65");
        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "75");
        Assert.True(draft.ResourcePairInvalid);
        Assert.False(draft.QuotaPairInvalid);

        Assert.True(draft.SetResourceAlertsEnabled(false));

        Assert.True(draft.IsEnabled);
        Assert.False(draft.ResourceAlertsEnabled);
        Assert.True(draft.QuotaAlertsEnabled);
        Assert.Equal("80", draft.ResourceHigh.RawText);
        Assert.Equal("70", draft.ResourceClear.RawText);
        Assert.Equal("75", draft.QuotaLow.RawText);
        Assert.True(draft.IsValid);
        Assert.False(draft.ResourceThresholdsEnabled);
        Assert.True(draft.QuotaThresholdsEnabled);
        Assert.True(draft.ResourceBodyDimmed);
        Assert.False(draft.QuotaBodyDimmed);

        Assert.False(draft.SetResourceAlertsEnabled(false));
        Assert.True(draft.SetResourceAlertsEnabled(true));
        Assert.True(draft.ResourceAlertsEnabled);
        Assert.False(draft.ResourceBodyDimmed);
        Assert.True(draft.ResourceThresholdsEnabled);
    }

    [Fact]
    public void ResetStagesDefaultsAndExplicitResetIsDirtyEvenWhenValuesAlreadyMatchDefaults()
    {
        var defaultsDraft = new NotificationPreferencesDraft(NotificationPreferences.Default);
        Assert.False(defaultsDraft.IsDirty);

        defaultsDraft.ResetToDefaults();

        Assert.True(defaultsDraft.ResetRequested);
        Assert.True(defaultsDraft.IsDirty);
        Assert.False(defaultsDraft.IsEnabled);
        Assert.False(defaultsDraft.ResourceAlertsEnabled);
        Assert.False(defaultsDraft.QuotaAlertsEnabled);
        Assert.Equal("90", defaultsDraft.ResourceHigh.RawText);
        Assert.Equal("85", defaultsDraft.ResourceClear.RawText);
        Assert.Equal("90", defaultsDraft.QuotaLow.RawText);
        Assert.Equal("85", defaultsDraft.QuotaClear.RawText);
        Assert.True(defaultsDraft.IsValid);

        Assert.True(defaultsDraft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "95"));
        Assert.False(defaultsDraft.ResetRequested);

        var repaired = new NotificationPreferencesDraft(NotificationPreferences.Default);
        repaired.ResetToDefaults();
        repaired.SetThresholdText(NotificationThresholdKind.QuotaLow, "91");
        Assert.False(repaired.ResetRequested);
        repaired.ResetToApplied(NotificationPreferences.Default);
        Assert.False(repaired.ResetRequested);
        Assert.False(repaired.IsDirty);
        Assert.Equal("90", repaired.QuotaLow.RawText);
    }

    [Fact]
    public void RecoveryWarningIsNotDirtyAndExplicitResetAuthorizesReplacement()
    {
        var draft = new NotificationPreferencesDraft(
            NotificationPreferences.Default,
            recoveryPending: true);
        Assert.False(draft.IsDirty);
        Assert.True(draft.TryBuild(out var preferences, out _));
        Assert.IsType<NotificationPreferences>(preferences);

        draft.ResetToApplied(NotificationPreferences.Default);
        Assert.True(draft.RecoveryPending);
        Assert.False(draft.IsDirty);

        draft.ResetToDefaults();
        Assert.True(draft.ResetRequested);
        Assert.True(draft.IsDirty);

        draft.ResetToApplied(NotificationPreferences.Default);
        Assert.True(draft.RecoveryPending);
        Assert.False(draft.IsDirty);

        draft.SetNotificationsEnabled(true);
        draft.SetResourceAlertsEnabled(true);
        Assert.True(draft.IsDirty);
        Assert.True(draft.TryBuild(out var updated, out _));
        draft.AcceptApplied(Assert.IsType<NotificationPreferences>(updated));

        Assert.False(draft.RecoveryPending);
        Assert.False(draft.ResetRequested);
        Assert.False(draft.IsDirty);
        Assert.True(draft.IsEnabled);
        Assert.True(draft.ResourceAlertsEnabled);
    }

    [Fact]
    public void TryBuildStillUsesStrictDomainValidationWhenMasterAndCategoryAreOff()
    {
        var draft = new NotificationPreferencesDraft(NotificationPreferences.Default);
        draft.SetNotificationsEnabled(false);
        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "85");
        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "85");

        Assert.False(draft.IsValid);
        Assert.False(draft.TryBuild(out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "86");
        Assert.True(draft.TryBuild(out var preferences, out var validationError));
        Assert.Null(validationError);
        Assert.False(Assert.IsType<NotificationPreferences>(preferences).IsEnabled);
    }

    [Fact]
    public void ThresholdTrackScalesAreFixedByKindAndIgnoreLegalBoundChanges()
    {
        var draft = new NotificationPreferencesDraft(Configured);
        AssertTrackScale(draft.ResourceHigh, 1, 100);
        AssertTrackScale(draft.ResourceClear, 0, 99);
        AssertTrackScale(draft.QuotaLow, 1, 100);
        AssertTrackScale(draft.QuotaClear, 0, 99);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "75");
        Assert.Equal(75d, draft.ResourceHigh.SliderValue);
        Assert.Equal(0d, draft.ResourceClear.Minimum);
        Assert.Equal(74d, draft.ResourceClear.Maximum);
        AssertTrackScale(draft.ResourceHigh, 1, 100);
        AssertTrackScale(draft.ResourceClear, 0, 99);

        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "90");
        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "84");
        Assert.Equal(85d, draft.QuotaLow.Minimum);
        Assert.Equal(89d, draft.QuotaClear.Maximum);
        AssertTrackScale(draft.QuotaLow, 1, 100);
        AssertTrackScale(draft.QuotaClear, 0, 99);
    }

    [Theory]
    [InlineData(
        NotificationThresholdKind.ResourceHigh,
        NotificationThresholdKind.ResourceClear,
        100d,
        71d,
        0d,
        99d,
        0d,
        70d)]
    [InlineData(
        NotificationThresholdKind.ResourceClear,
        NotificationThresholdKind.ResourceHigh,
        60d,
        79d,
        61d,
        100d,
        80d,
        100d)]
    [InlineData(
        NotificationThresholdKind.QuotaLow,
        NotificationThresholdKind.QuotaClear,
        95d,
        71d,
        0d,
        94d,
        0d,
        70d)]
    [InlineData(
        NotificationThresholdKind.QuotaClear,
        NotificationThresholdKind.QuotaLow,
        60d,
        79d,
        61d,
        100d,
        80d,
        100d)]
    public void PartnerSliderMotionKeepsUnchangedPartnerValueAndEmitsNoSliderValueChange(
        NotificationThresholdKind sourceKind,
        NotificationThresholdKind partnerKind,
        double firstValue,
        double secondValue,
        double expectedMinimumAfterFirst,
        double expectedMaximumAfterFirst,
        double expectedMinimumAfterSecond,
        double expectedMaximumAfterSecond)
    {
        var draft = new NotificationPreferencesDraft(Configured);
        var partner = draft[partnerKind];
        var initialValue = partner.SliderValue;
        var initialMinimum = partner.Minimum;
        var initialMaximum = partner.Maximum;
        var partnerSliderValueEvents = 0;
        partner.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(NotificationThresholdDraft.SliderValue))
            {
                partnerSliderValueEvents++;
            }
        };

        Assert.True(draft.SetThresholdFromSlider(sourceKind, firstValue));
        Assert.Equal(initialValue, partner.SliderValue);
        Assert.Equal(expectedMinimumAfterFirst, partner.Minimum);
        Assert.Equal(expectedMaximumAfterFirst, partner.Maximum);
        Assert.True(
            partner.Minimum != initialMinimum || partner.Maximum != initialMaximum,
            "Source motion must change the partner legal bounds in this scenario.");
        Assert.Equal(0, partnerSliderValueEvents);

        Assert.True(draft.SetThresholdFromSlider(sourceKind, secondValue));
        Assert.True(draft.IsValid);
        Assert.Equal(initialValue, partner.SliderValue);
        Assert.Equal(expectedMinimumAfterSecond, partner.Minimum);
        Assert.Equal(expectedMaximumAfterSecond, partner.Maximum);
        Assert.True(
            partner.Minimum != expectedMinimumAfterFirst ||
            partner.Maximum != expectedMaximumAfterFirst,
            "Reversing source motion must change the partner legal bounds again.");
        Assert.Equal(0, partnerSliderValueEvents);
    }

    [Fact]
    public void SingletonAndAlternatingEndpointMotionKeepFixedTrackScales()
    {
        var draft = new NotificationPreferencesDraft(Configured);
        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "100");
        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "99");
        Assert.True(draft.IsValid);
        Assert.Equal(100d, draft.ResourceHigh.Minimum);
        Assert.Equal(100d, draft.ResourceHigh.Maximum);
        Assert.Equal(100d, draft.ResourceHigh.SliderValue);
        AssertTrackScale(draft.ResourceHigh, 1, 100);
        AssertTrackScale(draft.ResourceClear, 0, 99);

        var highSliderValueEvents = 0;
        draft.ResourceHigh.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(NotificationThresholdDraft.SliderValue))
            {
                highSliderValueEvents++;
            }
        };
        for (var index = 0; index < 2; index++)
        {
            Assert.True(draft.SetThresholdFromSlider(NotificationThresholdKind.ResourceClear, 0));
            Assert.Equal(100d, draft.ResourceHigh.SliderValue);
            Assert.Equal(0d, draft.ResourceClear.SliderValue);
            Assert.True(draft.SetThresholdFromSlider(NotificationThresholdKind.ResourceClear, 99));
            Assert.Equal(100d, draft.ResourceHigh.SliderValue);
            Assert.Equal(99d, draft.ResourceClear.SliderValue);
        }

        Assert.Equal(0, highSliderValueEvents);
        AssertTrackScale(draft.ResourceHigh, 1, 100);
        AssertTrackScale(draft.ResourceClear, 0, 99);

        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "100");
        draft.SetThresholdText(NotificationThresholdKind.QuotaClear, "99");
        Assert.True(draft.IsValid);
        Assert.Equal(100d, draft.QuotaLow.Minimum);
        Assert.Equal(100d, draft.QuotaLow.Maximum);
        Assert.Equal(100d, draft.QuotaLow.SliderValue);
        AssertTrackScale(draft.QuotaLow, 1, 100);
        AssertTrackScale(draft.QuotaClear, 0, 99);
    }

    [Fact]
    public void TypedCrossingAndBlankRecoveryKeepFixedTrackScales()
    {
        var draft = new NotificationPreferencesDraft(Configured);
        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "80");
        draft.SetThresholdText(NotificationThresholdKind.ResourceClear, "85");
        Assert.False(draft.IsValid);
        Assert.Equal("80", draft.ResourceHigh.RawText);
        Assert.Equal("85", draft.ResourceClear.RawText);
        Assert.Equal(86d, draft.ResourceHigh.SliderValue);
        Assert.Equal(79d, draft.ResourceClear.SliderValue);
        AssertTrackScale(draft.ResourceHigh, 1, 100);
        AssertTrackScale(draft.ResourceClear, 0, 99);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "86");
        Assert.True(draft.IsValid);
        draft.SetThresholdText(NotificationThresholdKind.QuotaLow, "");
        Assert.False(draft.IsValid);
        Assert.Equal(string.Empty, draft.QuotaLow.RawText);
        Assert.True(draft.NormalizeThreshold(NotificationThresholdKind.QuotaLow));
        Assert.True(draft.IsValid);
        Assert.Equal("71", draft.QuotaLow.RawText);
        Assert.Equal(71d, draft.QuotaLow.SliderValue);
        AssertTrackScale(draft.QuotaLow, 1, 100);
    }

    [Fact]
    public void DisabledResetAndReapplyKeepFixedTrackScales()
    {
        var draft = new NotificationPreferencesDraft(Configured);
        draft.SetNotificationsEnabled(false);
        AssertTrackScale(draft.ResourceHigh, 1, 100);
        AssertTrackScale(draft.ResourceClear, 0, 99);
        AssertTrackScale(draft.QuotaLow, 1, 100);
        AssertTrackScale(draft.QuotaClear, 0, 99);

        draft.SetThresholdText(NotificationThresholdKind.ResourceHigh, "95");
        draft.ResetToDefaults();
        Assert.False(draft.IsEnabled);
        Assert.Equal("90", draft.ResourceHigh.RawText);
        Assert.Equal("85", draft.ResourceClear.RawText);
        Assert.Equal("90", draft.QuotaLow.RawText);
        Assert.Equal("85", draft.QuotaClear.RawText);
        Assert.Equal(90d, draft.ResourceHigh.SliderValue);
        Assert.Equal(85d, draft.ResourceClear.SliderValue);
        Assert.Equal(90d, draft.QuotaLow.SliderValue);
        Assert.Equal(85d, draft.QuotaClear.SliderValue);
        AssertTrackScale(draft.ResourceHigh, 1, 100);
        AssertTrackScale(draft.ResourceClear, 0, 99);
        AssertTrackScale(draft.QuotaLow, 1, 100);
        AssertTrackScale(draft.QuotaClear, 0, 99);

        draft.ResetToApplied(Configured);
        Assert.True(draft.IsEnabled);
        Assert.Equal("80", draft.ResourceHigh.RawText);
        Assert.Equal("70", draft.ResourceClear.RawText);
        Assert.Equal("80", draft.QuotaLow.RawText);
        Assert.Equal("70", draft.QuotaClear.RawText);
        AssertTrackScale(draft.ResourceHigh, 1, 100);
        AssertTrackScale(draft.ResourceClear, 0, 99);
        AssertTrackScale(draft.QuotaLow, 1, 100);
        AssertTrackScale(draft.QuotaClear, 0, 99);
    }

    private static void AssertTrackScale(
        NotificationThresholdDraft threshold,
        double minimum,
        double maximum)
    {
        Assert.Equal(minimum, threshold.TrackMinimum);
        Assert.Equal(maximum, threshold.TrackMaximum);
    }
}
