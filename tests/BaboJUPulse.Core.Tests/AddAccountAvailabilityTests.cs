using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AddAccountAvailabilityTests
{
    private const string ReadOnlyMessage = "The saved account collection needs recovery.";
    private const string LimitMessage =
        "The local limit of 32 configured or recoverable accounts has been reached. Remove an account before adding another.";

    private static readonly ProviderId Codex = new("codex");
    private static readonly ProviderId Claude = new("claude-code");
    private static readonly ProviderId OpenCode = new("opencode-go");
    private static readonly ProviderId Antigravity = new("antigravity");

    [Fact]
    public void ProjectsStableOrderedFourItemCatalogWithoutFalseReasons()
    {
        var load = EmptyLoad();

        var availability = Project(load);

        Assert.Equal(
            ["Codex", "Claude Code", "OpenCode Go", "Antigravity"],
            availability.Options.Select(option => option.Presentation.DisplayName).ToArray());
        Assert.Equal(
            [Codex, Claude, OpenCode, Antigravity],
            availability.Options.Select(option => option.ProviderId).ToArray());
        Assert.All(availability.Options, option =>
        {
            Assert.True(option.CanSelect);
            Assert.Equal(string.Empty, option.Reason);
        });
        Assert.Null(availability.StatusMessage);
        Assert.False(availability.IsReadOnlyCollection);
    }

    [Fact]
    public void KeepsMultiAccountProvidersSelectableWhenAccountsAlreadyExist()
    {
        var load = Load(
            CreateAccount("codex", enabled: true),
            CreateAccount("codex", enabled: false),
            CreateAccount("claude-code", enabled: true),
            CreateAccount("opencode-go", enabled: false));

        var availability = Project(load);

        AssertOption(availability, Codex, canSelect: true, reason: string.Empty);
        AssertOption(availability, Claude, canSelect: true, reason: string.Empty);
        AssertOption(availability, OpenCode, canSelect: true, reason: string.Empty);
        AssertOption(availability, Antigravity, canSelect: true, reason: string.Empty);
        Assert.Null(availability.StatusMessage);
    }

    [Theory]
    [InlineData("active")]
    [InlineData("disabled")]
    [InlineData("legacy")]
    [InlineData("cleanup-incomplete")]
    public void OccupiedAntigravityStaysVisibleDisabledWithAlreadyAddedReason(string occupancy)
    {
        var accountId = Guid.NewGuid();
        var keyId = Guid.NewGuid();
        var record = occupancy switch
        {
            "active" => CreateAccount("antigravity", enabled: true),
            "disabled" => CreateAccount("antigravity", enabled: false),
            "legacy" => CreateAccount(
                "antigravity",
                enabled: true,
                authorizationKind: QuotaAuthorizationKind.LocalCapture),
            "cleanup-incomplete" => CreateAccount(
                "antigravity",
                enabled: true,
                accountId: accountId,
                bindingKeyId: keyId,
                pendingCleanupTargets:
                [
                    AccountKeyTarget.Create(
                        "antigravity",
                        accountId,
                        keyId),
                ]),
            _ => throw new InvalidOperationException("Unknown occupancy fixture."),
        };

        var availability = Project(Load(record));

        Assert.Equal(4, availability.Options.Count);
        AssertOption(availability, Antigravity, canSelect: false, reason: AddAccountAvailabilityProjector.AlreadyAddedReason);
        AssertOption(availability, Codex, canSelect: true, reason: string.Empty);
        Assert.DoesNotContain(
            availability.Options,
            option => option.ProviderId != Antigravity && !string.IsNullOrEmpty(option.Reason));
    }

    [Fact]
    public void FullCollectionShowsGlobalLimitAndRetainsKnownAntigravityReservationReason()
    {
        var accounts = Enumerable.Range(0, LocalAccountStore.MaximumEnrollmentSlots - 1)
            .Select(index => CreateAccount("codex", alias: $"Synthetic {index}"))
            .ToArray();
        var withAntigravity = accounts
            .Append(CreateAccount("antigravity"))
            .ToArray();

        var occupied = Project(Load(withAntigravity));

        Assert.Equal(LimitMessage, occupied.StatusMessage);
        Assert.False(occupied.IsReadOnlyCollection);
        AssertOption(occupied, Codex, canSelect: false, reason: AddAccountAvailabilityProjector.AccountLimitReason);
        AssertOption(occupied, Claude, canSelect: false, reason: AddAccountAvailabilityProjector.AccountLimitReason);
        AssertOption(occupied, OpenCode, canSelect: false, reason: AddAccountAvailabilityProjector.AccountLimitReason);
        AssertOption(occupied, Antigravity, canSelect: false, reason: AddAccountAvailabilityProjector.AlreadyAddedReason);

        var full = new LocalAccountLoadResult(
            accounts.Append(CreateAccount("claude-code")).ToArray(),
            [],
            false,
            false);
        var noAntigravity = Project(full);

        Assert.Equal(LimitMessage, noAntigravity.StatusMessage);
        Assert.All(noAntigravity.Options, option =>
        {
            Assert.False(option.CanSelect);
            Assert.Equal(AddAccountAvailabilityProjector.AccountLimitReason, option.Reason);
        });
    }

    [Fact]
    public void ReadOnlyOrUnreadableCollectionBlocksAllProvidersWithRecoveryStatus()
    {
        var accounts = Enumerable.Range(0, LocalAccountStore.MaximumEnrollmentSlots)
            .Select(index => CreateAccount("codex", alias: $"Synthetic {index}"))
            .ToArray();
        var problems = new[]
        {
            new AccountCollectionProblem(
                AccountCollectionProblemKind.InvalidRecord,
                null,
                "A saved account record is invalid."),
        };
        var readOnly = new LocalAccountLoadResult(accounts, problems, false, false);
        var unreadable = new LocalAccountLoadResult([], [], true, false);

        foreach (var load in new[] { readOnly, unreadable })
        {
            var availability = Project(load);

            Assert.True(availability.IsReadOnlyCollection);
            Assert.Equal(ReadOnlyMessage, availability.StatusMessage);
            Assert.Equal(4, availability.Options.Count);
            Assert.All(availability.Options, option =>
            {
                Assert.False(option.CanSelect);
                Assert.Equal(
                    AddAccountAvailabilityProjector.ReadOnlyCollectionReason,
                    option.Reason);
                Assert.NotEqual(
                    AddAccountAvailabilityProjector.AccountLimitReason,
                    option.Reason);
            });
        }
    }

    [Fact]
    public void UnsupportedProviderIsDisabledButNoUnknownProviderBecomesAFifthTile()
    {
        var availability = AddAccountAvailabilityProjector.Project(
            EmptyLoad(),
            TestProviders.Catalog,
            [Codex, Claude, OpenCode],
            ReadOnlyMessage,
            LimitMessage);

        Assert.Equal(4, availability.Options.Count);
        AssertOption(availability, Antigravity, canSelect: false, reason: AddAccountAvailabilityProjector.ProviderUnavailableReason);
        Assert.DoesNotContain(
            availability.Options,
            option => option.ProviderId == new ProviderId("custom-provider"));
    }

    [Fact]
    public void AntigravityRestoresOnlyWhenItsRecordIsActuallyGone()
    {
        var record = CreateAccount("antigravity");

        var beforeRemoval = Project(Load(record));
        var failedRemovalKeepsRecord = Project(Load(record));
        var afterSuccessfulRemoval = Project(EmptyLoad());

        AssertOption(beforeRemoval, Antigravity, canSelect: false, reason: AddAccountAvailabilityProjector.AlreadyAddedReason);
        AssertOption(failedRemovalKeepsRecord, Antigravity, canSelect: false, reason: AddAccountAvailabilityProjector.AlreadyAddedReason);
        AssertOption(afterSuccessfulRemoval, Antigravity, canSelect: true, reason: string.Empty);
    }

    private static AddAccountAvailability Project(LocalAccountLoadResult load) =>
        AddAccountAvailabilityProjector.Project(
            load,
            TestProviders.Catalog,
            [Codex, Claude, OpenCode, Antigravity],
            ReadOnlyMessage,
            LimitMessage);

    private static LocalAccountLoadResult EmptyLoad() => new([], [], false, false);

    private static LocalAccountLoadResult Load(params AccountConfiguration[] accounts) =>
        new(accounts, [], false, false);

    private static void AssertOption(
        AddAccountAvailability availability,
        ProviderId providerId,
        bool canSelect,
        string reason)
    {
        var option = availability.FindOption(providerId);
        Assert.NotNull(option);
        Assert.Equal(canSelect, option.CanSelect);
        Assert.Equal(reason, option.Reason);
    }

    private static AccountConfiguration CreateAccount(
        string providerId,
        bool enabled = true,
        string alias = "Synthetic account",
        Guid? accountId = null,
        Guid? bindingKeyId = null,
        QuotaAuthorizationKind authorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
        IReadOnlyList<string>? pendingCleanupTargets = null)
    {
        var resolvedAccountId = accountId ?? Guid.NewGuid();
        var resolvedKeyId = bindingKeyId ?? Guid.NewGuid();
        return new AccountConfiguration
        {
            AccountId = resolvedAccountId,
            ProviderId = providerId,
            Alias = alias,
            Enabled = enabled,
            BindingKeyId = resolvedKeyId,
            BindingFingerprint = "synthetic-fingerprint",
            AuthorizationKind = authorizationKind,
            ProviderSecretKeyId = authorizationKind == QuotaAuthorizationKind.UserSuppliedKey
                ? Guid.NewGuid()
                : null,
            PendingCleanupTargets = pendingCleanupTargets,
        };
    }
}
