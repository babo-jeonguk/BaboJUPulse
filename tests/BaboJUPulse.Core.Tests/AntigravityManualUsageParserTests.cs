using System.Text;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityManualUsageParserTests
{
    private static readonly DateTimeOffset Start =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ValidGroupsAndBucketsMapOnlyRemainingFractions()
    {
        var result = Parse(SuccessJson(
            Group("Models", Bucket("a", "Alpha", "5h", "0.5", "2026-01-01T12:00:00+02:00")),
            Group("Other", Bucket("b", "Beta", "weekly", "1", null))));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Windows.Count);
        Assert.Equal(0.5m, result.Windows[0].RemainingFraction);
        Assert.Equal(
            new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero),
            result.Windows[0].ResetsAt);
        Assert.Equal(1m, result.Windows[1].RemainingFraction);
        Assert.Null(result.Windows[1].ResetsAt);
    }

    [Fact]
    public void LabelsAreShortAndShorterWindowsComeFirst()
    {
        var result = Parse(SuccessJson(
            Group(
                "Gemini Models",
                Bucket("w", "Weekly Limit Remaining", "weekly", "0.5", null),
                Bucket("h", "Five Hour Limit Remaining", "5h", "0.5", null)),
            Group("Models", Bucket("m", "Monthly Remaining", "monthly", "0.5", null))));

        Assert.Equal(
            ["Gemini · 5h", "Gemini · Weekly", "Monthly"],
            result.Windows.Select(window => window.Label));
    }

    [Fact]
    public void OnlyFiveHourAndWeeklyWindowsHaveALength() =>
        Assert.Equal(
            [TimeSpan.FromHours(5), TimeSpan.FromDays(7), null],
            Observe(GeminiJson()).Windows.Select(window => window.Duration));

    [Fact]
    public void RowUsesTheWindowLengthsAsLabels()
    {
        var item = Row(Observe(GeminiJson()));

        Assert.Equal(("5h", "40%"), (item.PrimaryWindowLabel, item.PrimaryPercentText));
        Assert.Equal(("7d", "10%"), (item.SecondaryWindowLabel, item.SecondaryPercentText));
        Assert.Contains("Gemini · 5h", item.TooltipText, StringComparison.Ordinal);
    }

    [Fact]
    public void BucketWithoutAWindowIsNamedAndComesLast()
    {
        var result = Parse(SuccessJson(Group(
            "Gemini Models",
            "{\"id\":\"other\",\"name\":\"Bonus Remaining\",\"remaining_fraction\":0.5}",
            Bucket("h", "Five Hour Limit Remaining", "5h", "0.5", null))));

        Assert.Equal(["Gemini · 5h", "Gemini · Bonus"], result.Windows.Select(window => window.Label));
    }

    [Fact]
    public void BucketsUpToTheBoundAreAccepted()
    {
        var buckets = Enumerable.Range(0, AntigravityManualUsageParser.MaximumBuckets)
            .Select(index => Bucket($"b{index}", "B", "5h", "0.5", null))
            .ToArray();

        Assert.Equal(buckets.Length, Parse(SuccessJson(Group("G", buckets))).Windows.Count);
    }

    [Fact]
    public void ZeroAndFractionalValuesAreAccepted()
    {
        var result = Parse(SuccessJson(
            Group("G", Bucket("a", "A", "5h", "0", null), Bucket("b", "B", "5h", "0.125", null))));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Windows.Count);
        Assert.Equal(0m, result.Windows[0].RemainingFraction);
        Assert.Equal(0.125m, result.Windows[1].RemainingFraction);
    }

    [Theory]
    [InlineData("1.1")]
    [InlineData("-0.1")]
    [InlineData("\"0.5\"")]
    public void FractionOutsideTheSupportedRangeIsMalformed(string value)
    {
        var result = Parse(SuccessJson(Group("G", Bucket("a", "A", "5h", value, null))));
        Assert.Equal(QuotaFailureKind.Malformed, result.Failure);
    }

    [Fact]
    public void DisabledAndAmountOnlyBucketsAreUnavailable()
    {
        var disabled = "{\"id\":\"d\",\"name\":\"D\",\"window\":\"5h\",\"remaining_fraction\":0.9,\"disabled\":true}";
        var amountOnly = "{\"id\":\"m\",\"name\":\"M\",\"window\":\"5h\",\"remaining_amount\":12}";
        var result = Parse(SuccessJson(Group("G", disabled, amountOnly)));

        Assert.Equal(QuotaFailureKind.NoSubscriptionQuota, result.Failure);
        Assert.Empty(result.Windows);
    }

    [Fact]
    public void FractionAndAmountTogetherAreMalformed()
    {
        var both = "{\"id\":\"x\",\"name\":\"X\",\"window\":\"5h\",\"remaining_fraction\":0.9,\"remaining_amount\":12}";
        var result = Parse(SuccessJson(Group("G", both)));
        Assert.Equal(QuotaFailureKind.Malformed, result.Failure);
    }

    [Fact]
    public void NonBooleanDisabledIsMalformed()
    {
        var bucket = "{\"id\":\"x\",\"name\":\"X\",\"window\":\"5h\",\"remaining_fraction\":0.9,\"disabled\":\"true\"}";
        var result = Parse(SuccessJson(Group("G", bucket)));
        Assert.Equal(QuotaFailureKind.Malformed, result.Failure);
    }

    [Fact]
    public void DuplicateBucketIdsAcrossGroupsAreMalformed()
    {
        var result = Parse(SuccessJson(
            Group("A", Bucket("same", "A", "5h", "0.5", null)),
            Group("B", Bucket("same", "B", "5h", "0.5", null))));
        Assert.Equal(QuotaFailureKind.Malformed, result.Failure);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-time")]
    [InlineData("1970-01-01T00:00:00Z")]
    [InlineData("2026-01-01T12:00:00")]
    public void UnavailableResetTimesStayUnavailable(string? reset)
    {
        var result = Parse(SuccessJson(Group("G", Bucket("a", "A", "5h", "0.5", reset))));
        Assert.True(result.IsSuccess);
        Assert.Null(result.Windows[0].ResetsAt);
    }

    [Fact]
    public void EmptyGroupsAreNoSubscriptionQuota()
    {
        var result = Parse(SuccessJson());
        Assert.Equal(QuotaFailureKind.NoSubscriptionQuota, result.Failure);
    }

    [Theory]
    [InlineData("API key sign-in has no subscription quota", QuotaFailureKind.NoSubscriptionQuota)]
    [InlineData("Sign in required", QuotaFailureKind.AuthRequired)]
    [InlineData("backend exploded", QuotaFailureKind.ProviderError)]
    public void ProviderStatusTextOnlyClassifiesAFailure(string message, QuotaFailureKind expected)
    {
        var json = "{\"status\":\"FAILED\",\"response\":\"" + message + "\"}";
        var result = Parse(json);
        Assert.Equal(expected, result.Failure);
    }

    [Fact]
    public void HumanReadableTextNeverOverridesStructuredSuccess()
    {
        var json = "{\"status\":\"SUCCESS\",\"response\":\"API key sign-in failed\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[{\"name\":\"G\",\"buckets\":[" +
            Bucket("a", "A", "5h", "0.5", null) + "]}]}}}";
        var result = Parse(json);
        Assert.True(result.IsSuccess);
        Assert.Single(result.Windows);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"SUCCESS\"")]
    public void NonObjectRootIsMalformed(string json)
    {
        Assert.Equal(QuotaFailureKind.Malformed, Parse(json).Failure);
    }

    [Fact]
    public void MissingOrWrongCommandNameIsUnsupported()
    {
        Assert.Equal(
            QuotaFailureKind.Unsupported,
            Parse("{\"status\":\"SUCCESS\",\"command\":{\"name\":\"other\",\"data\":{\"groups\":[]}}}").Failure);
        Assert.Equal(
            QuotaFailureKind.Unsupported,
            Parse("{\"status\":\"SUCCESS\"}").Failure);
    }

    [Fact]
    public void DuplicatePropertiesAreRejected()
    {
        var json = "{\"status\":\"SUCCESS\",\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[]}}}";
        Assert.Equal(QuotaFailureKind.Malformed, Parse(json).Failure);
    }

    [Fact]
    public void InvalidUtf8AndByteOrderMarkAreRejected()
    {
        Assert.Equal(
            QuotaFailureKind.Malformed,
            AntigravityManualUsageParser.Parse([0xff, 0xfe, 0xfd]).Failure);
        var bom = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(Encoding.UTF8.GetBytes(SuccessJson()))
            .ToArray();
        Assert.Equal(
            QuotaFailureKind.Malformed,
            AntigravityManualUsageParser.Parse(bom).Failure);
    }

    [Fact]
    public void OversizedInputIsRejected()
    {
        var oversized = new byte[AntigravityManualUsageParser.MaximumBytes + 1];
        Assert.Equal(
            QuotaFailureKind.Malformed,
            AntigravityManualUsageParser.Parse(oversized).Failure);
    }

    [Fact]
    public void TooManyGroupsAreRejected()
    {
        var groups = Enumerable.Range(0, AntigravityManualUsageParser.MaximumGroups + 1)
            .Select(index => Group($"G{index}", Bucket($"b{index}", "B", "5h", "0.5", null)))
            .ToArray();
        Assert.Equal(QuotaFailureKind.Malformed, Parse(SuccessJson(groups)).Failure);
    }

    [Fact]
    public void TooManyBucketsAreRejected()
    {
        var buckets = Enumerable.Range(0, AntigravityManualUsageParser.MaximumBuckets + 1)
            .Select(index => Bucket($"b{index}", "B", "5h", "0.5", null))
            .ToArray();
        Assert.Equal(QuotaFailureKind.Malformed, Parse(SuccessJson(Group("G", buckets))).Failure);
    }

    [Fact]
    public void BucketIdBoundLeavesRoomForTheMappedWindowKey()
    {
        var maximum = new string('a', AntigravityManualUsageParser.MaximumBucketIdLength);
        var accepted = Parse(SuccessJson(Group("G", Bucket(maximum, "A", "5h", "0.5", null))));
        Assert.True(accepted.IsSuccess);
        var mapped = Observe(SuccessJson(Group("G", Bucket(maximum, "A", "5h", "0.5", null))));
        Assert.True(mapped.Windows[0].Key.Length <= QuotaWindow.MaximumKeyLength);

        var tooLong = new string('a', AntigravityManualUsageParser.MaximumBucketIdLength + 1);
        Assert.Equal(
            QuotaFailureKind.Malformed,
            Parse(SuccessJson(Group("G", Bucket(tooLong, "A", "5h", "0.5", null)))).Failure);
    }

    [Fact]
    public void ControlCharactersInLabelsAndIdsAreRejected()
    {
        Assert.Equal(
            QuotaFailureKind.Malformed,
            Parse(SuccessJson(Group("G\u0001", Bucket("a", "A", "5h", "0.5", null)))).Failure);
        Assert.Equal(
            QuotaFailureKind.Malformed,
            Parse(SuccessJson(Group("G", Bucket("a\nb", "A", "5h", "0.5", null)))).Failure);
    }

    [Fact]
    public void ExcessiveNestingIsMalformed()
    {
        var nested = new string('[', 40) + new string(']', 40);
        var json = "{\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":" + nested + "}}}";
        Assert.Equal(QuotaFailureKind.Malformed, Parse(json).Failure);
    }

    private static AntigravityManualUsageParseResult Parse(string json) =>
        AntigravityManualUsageParser.Parse(Encoding.UTF8.GetBytes(json));

    private static string GeminiJson() => SuccessJson(Group(
        "Gemini Models",
        Bucket("w", "Weekly Limit Remaining", "weekly", "0.9", null),
        Bucket("h", "Five Hour Limit Remaining", "5h", "0.6", null),
        Bucket("m", "Monthly Remaining", "monthly", "0.5", null)));

    private static QuotaObservation Observe(string json) =>
        AntigravityManualObservationFactory.Create(
            new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("antigravity"),
                "Manual",
                QuotaAuthorizationKind.DelegatedProviderLogin),
            Parse(json).Windows,
            "9.9.9",
            Start);

    private static AccountListItemViewModel Row(QuotaObservation observation)
    {
        var item = TestProviders.Row(QuotaAccountId.New(), Start);
        item.Update(
            new QuotaAccountState
            {
                Account = observation.Account,
                Observation = observation,
                Status = QuotaRefreshStatus.Ready,
                IsExplicitManual = true,
            },
            isEnabled: true);
        return item;
    }

    private static string SuccessJson(params string[] groups) =>
        "{\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[" +
        string.Join(',', groups) + "]}}}";

    private static string Group(string name, params string[] buckets) =>
        "{\"name\":\"" + name + "\",\"buckets\":[" + string.Join(',', buckets) + "]}";

    private static string Bucket(
        string id,
        string name,
        string window,
        string fraction,
        string? reset)
    {
        var resetPart = reset is null
            ? string.Empty
            : ",\"reset_time\":\"" + reset + "\"";
        return "{\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"window\":\"" + window +
            "\",\"remaining_fraction\":" + fraction + resetPart + "}";
    }
}
