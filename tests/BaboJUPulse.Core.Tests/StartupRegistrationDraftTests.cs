using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class StartupRegistrationDraftTests
{
    private const string RawPath = @"C:\Old\BaboJUPulse.exe";
    private const string RawCommand = "\"C:\\Old\\BaboJUPulse.exe\"";
    private const string ExecutableFailure =
        "The running executable path cannot be used for startup registration.";

    [Fact]
    public void AbsentRegistrationEnablesExplicitlyAndTurnsBackOffWithoutWriting()
    {
        var draft = new StartupRegistrationDraft(
            new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent),
            canRegisterCurrentExecutable: true);

        Assert.False(draft.IsToggleOn);
        Assert.True(draft.IsToggleEnabled);
        Assert.False(draft.ShowRepairButton);
        Assert.False(draft.ShowWarningIcon);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.False(draft.IsDirty);
        Assert.Empty(draft.WarningTooltip);
        Assert.Contains("does not guarantee launch", draft.TooltipText, StringComparison.Ordinal);

        Assert.True(draft.SetEnabled(true));
        Assert.True(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.Enable, draft.Intent);
        Assert.Equal(StartupRegistrationOperation.Enable, draft.PendingOperation);
        Assert.Null(draft.ConfirmationRequest);
        Assert.True(draft.IsDirty);

        Assert.True(draft.SetEnabled(false));
        Assert.False(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.False(draft.IsDirty);
        Assert.False(draft.SetEnabled(false));
    }

    [Fact]
    public void AbsentRegistrationWithInvalidExecutableBlocksEnableButNotRemovalSemantics()
    {
        var draft = new StartupRegistrationDraft(
            new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent),
            canRegisterCurrentExecutable: false,
            ExecutableFailure);

        Assert.False(draft.IsToggleEnabled);
        Assert.False(draft.SetEnabled(true));
        Assert.False(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.Contains(ExecutableFailure, draft.TooltipText, StringComparison.Ordinal);
        Assert.Contains(ExecutableFailure, draft.HelpText, StringComparison.Ordinal);
    }

    [Fact]
    public void RegisteredRegistrationStagesDisableAndCanBeResetOrCanceled()
    {
        var draft = new StartupRegistrationDraft(
            new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Registered,
                RawCommand),
            canRegisterCurrentExecutable: true);

        Assert.True(draft.IsToggleOn);
        Assert.True(draft.IsToggleEnabled);
        Assert.False(draft.ShowRepairButton);
        Assert.False(draft.ShowWarningIcon);
        Assert.False(draft.IsDirty);

        Assert.True(draft.SetEnabled(false));
        Assert.Equal(StartupDraftIntent.Disable, draft.Intent);
        Assert.Equal(StartupRegistrationOperation.Disable, draft.PendingOperation);
        Assert.Null(draft.ConfirmationRequest);
        Assert.True(draft.IsDirty);

        draft.ResetToApplied();
        Assert.True(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.False(draft.IsDirty);

        draft.ResetToDefaults();
        Assert.False(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.Disable, draft.Intent);
        Assert.True(draft.IsDirty);
        Assert.DoesNotContain(RawPath, draft.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(RawCommand, draft.WarningTooltip, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StaleRegistrationStagesRepairAndRemovalInOneActionSlot()
    {
        const string staleExplanation =
            "Windows starts a different copy of BaboJUPulse. Choose Repair, then Apply to use this copy. To remove the entry, turn this switch off and choose Apply.";
        const string repairPending = "Repair pending. Apply to confirm; turning the switch off stages removal instead.";
        const string removalPending = "Removal pending. Apply to confirm or turn the switch on to cancel.";
        var draft = new StartupRegistrationDraft(
            new StartupRegistrationSnapshot(StartupRegistrationStatus.Stale, RawCommand),
            canRegisterCurrentExecutable: true);

        Assert.True(draft.IsToggleOn);
        Assert.True(draft.ShowRepairButton);
        Assert.True(draft.CanRepair);
        Assert.True(draft.CanRequestRepair);
        Assert.True(draft.ShowWarningIcon);
        Assert.False(draft.IsRepairStaged);
        Assert.False(draft.IsRemovalStaged);
        Assert.Equal("Repair startup registration", draft.RepairButtonAccessibleName);
        Assert.Equal("Removal action", draft.RemovalActionAccessibleName);
        Assert.Equal(string.Empty, draft.RemovalActionTooltip);
        Assert.Equal(staleExplanation, draft.WarningTooltip);
        Assert.Contains("different copy of BaboJUPulse", draft.TooltipText, StringComparison.Ordinal);
        Assert.Equal(staleExplanation, draft.RepairTooltip);
        Assert.Contains("turn this switch off", draft.RepairTooltip, StringComparison.Ordinal);
        Assert.Contains("choose Apply", draft.RepairTooltip, StringComparison.Ordinal);
        Assert.DoesNotContain(RawPath, draft.WarningTooltip, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(RawPath, draft.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(RawPath, draft.RepairTooltip, StringComparison.OrdinalIgnoreCase);
        Assert.False(draft.IsDirty);

        var changed = new HashSet<string>(StringComparer.Ordinal);
        draft.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not null)
            {
                changed.Add(args.PropertyName);
            }
        };
        Assert.True(draft.RequestRepair());
        Assert.Contains(nameof(StartupRegistrationDraft.CanRequestRepair), changed);
        Assert.Contains(nameof(StartupRegistrationDraft.IsRepairStaged), changed);
        Assert.Contains(nameof(StartupRegistrationDraft.IsRemovalStaged), changed);
        Assert.Contains(nameof(StartupRegistrationDraft.RepairButtonAccessibleName), changed);
        Assert.Contains(nameof(StartupRegistrationDraft.RemovalActionAccessibleName), changed);
        Assert.Contains(nameof(StartupRegistrationDraft.RemovalActionTooltip), changed);
        Assert.Equal(StartupDraftIntent.Repair, draft.Intent);
        Assert.Equal(StartupConfirmationRequest.Repair, draft.ConfirmationRequest);
        Assert.Equal(StartupRegistrationOperation.Repair, draft.PendingOperation);
        Assert.True(draft.IsRepairStaged);
        Assert.False(draft.IsRemovalStaged);
        Assert.True(draft.IsDirty);
        Assert.False(draft.CanRequestRepair);
        Assert.Equal("Repair pending; apply to confirm", draft.RepairButtonAccessibleName);
        Assert.Equal("Removal action", draft.RemovalActionAccessibleName);
        Assert.Equal(string.Empty, draft.RemovalActionTooltip);
        Assert.True(draft.ShowRepairButton);
        Assert.True(draft.ShowWarningIcon);
        Assert.Equal($"{repairPending} {staleExplanation}", draft.WarningTooltip);
        Assert.Contains("Apply", draft.WarningTooltip, StringComparison.Ordinal);
        Assert.Contains("different copy of BaboJUPulse", draft.WarningTooltip, StringComparison.Ordinal);
        Assert.Equal($"{repairPending} {staleExplanation}", draft.RepairTooltip);
        Assert.Contains("Repair pending", draft.RepairTooltip, StringComparison.Ordinal);
        Assert.Contains("Apply", draft.RepairTooltip, StringComparison.Ordinal);
        Assert.Contains("turn this switch off", draft.RepairTooltip, StringComparison.Ordinal);
        Assert.Contains(repairPending, draft.TooltipText, StringComparison.Ordinal);
        Assert.Contains(staleExplanation, draft.TooltipText, StringComparison.Ordinal);
        var repairRevision = draft.Revision;
        Assert.False(draft.RequestRepair());
        Assert.Equal(repairRevision, draft.Revision);

        Assert.True(draft.SetEnabled(false));
        Assert.False(draft.IsToggleOn);
        Assert.False(draft.ShowRepairButton);
        Assert.True(draft.ShowWarningIcon);
        Assert.Equal(StartupDraftIntent.RemoveStale, draft.Intent);
        Assert.Equal(StartupConfirmationRequest.RemoveStale, draft.ConfirmationRequest);
        Assert.True(draft.IsRemovalStaged);
        Assert.False(draft.IsRepairStaged);
        Assert.Equal("Repair startup registration", draft.RepairButtonAccessibleName);
        Assert.Equal("Removal pending; apply to confirm", draft.RemovalActionAccessibleName);
        Assert.Equal(removalPending, draft.RemovalActionTooltip);
        Assert.Equal(removalPending, draft.WarningTooltip);
        Assert.Contains(removalPending, draft.TooltipText, StringComparison.Ordinal);
        Assert.False(draft.CanRequestRepair);
        Assert.False(draft.IsRepairStaged);

        Assert.True(draft.SetEnabled(true));
        Assert.True(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.False(draft.IsRepairStaged);
        Assert.False(draft.IsRemovalStaged);
        Assert.True(draft.ShowRepairButton);
        Assert.True(draft.ShowWarningIcon);
        Assert.True(draft.CanRequestRepair);
        Assert.Equal("Removal action", draft.RemovalActionAccessibleName);
        Assert.Equal(string.Empty, draft.RemovalActionTooltip);
        Assert.Equal(staleExplanation, draft.WarningTooltip);
        Assert.Equal(staleExplanation, draft.RepairTooltip);
        Assert.False(draft.IsDirty);

        draft.ResetToDefaults();
        Assert.False(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.RemoveStale, draft.Intent);
        Assert.True(draft.ShowWarningIcon);
        Assert.True(draft.IsRemovalStaged);
        Assert.False(draft.IsRepairStaged);
        Assert.Equal("Removal pending; apply to confirm", draft.RemovalActionAccessibleName);
        Assert.Equal(removalPending, draft.RemovalActionTooltip);
        Assert.Equal(removalPending, draft.WarningTooltip);
        Assert.False(draft.CanRequestRepair);
        draft.ResetToDefaults();
        Assert.Equal(StartupDraftIntent.RemoveStale, draft.Intent);
        Assert.True(draft.IsRemovalStaged);
        Assert.False(draft.IsRepairStaged);
        Assert.Equal(removalPending, draft.RemovalActionTooltip);

        draft.ResetToApplied();
        Assert.True(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.False(draft.IsRepairStaged);
        Assert.False(draft.IsRemovalStaged);
        Assert.True(draft.ShowRepairButton);
        Assert.True(draft.ShowWarningIcon);
        Assert.True(draft.CanRequestRepair);
        Assert.Equal(string.Empty, draft.RemovalActionTooltip);
        Assert.Equal(staleExplanation, draft.WarningTooltip);
    }

    [Fact]
    public void StaleRegistrationWithInvalidExecutableBlocksRepairButAllowsRemoval()
    {
        const string removalPending = "Removal pending. Apply to confirm or turn the switch on to cancel.";
        var draft = new StartupRegistrationDraft(
            new StartupRegistrationSnapshot(StartupRegistrationStatus.Stale, RawCommand),
            canRegisterCurrentExecutable: false,
            ExecutableFailure);

        Assert.True(draft.ShowRepairButton);
        Assert.False(draft.CanRepair);
        Assert.False(draft.CanRequestRepair);
        Assert.False(draft.IsRepairStaged);
        Assert.False(draft.IsRemovalStaged);
        Assert.Equal("Repair startup registration", draft.RepairButtonAccessibleName);
        Assert.Equal("Removal action", draft.RemovalActionAccessibleName);
        Assert.Equal(string.Empty, draft.RemovalActionTooltip);
        Assert.True(draft.ShowWarningIcon);
        var revision = draft.Revision;
        Assert.False(draft.RequestRepair());
        Assert.Equal(revision, draft.Revision);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.Equal(ExecutableFailure, draft.RepairTooltip);
        Assert.Contains(ExecutableFailure, draft.WarningTooltip, StringComparison.Ordinal);
        Assert.Contains("Turn off to remove", draft.WarningTooltip, StringComparison.Ordinal);
        Assert.Contains(ExecutableFailure, draft.TooltipText, StringComparison.Ordinal);
        Assert.Contains("Turn off to remove", draft.TooltipText, StringComparison.Ordinal);

        Assert.True(draft.SetEnabled(false));
        Assert.Equal(StartupDraftIntent.RemoveStale, draft.Intent);
        Assert.Equal(StartupConfirmationRequest.RemoveStale, draft.ConfirmationRequest);
        Assert.True(draft.ShowWarningIcon);
        Assert.True(draft.IsRemovalStaged);
        Assert.False(draft.IsRepairStaged);
        Assert.Equal("Removal pending; apply to confirm", draft.RemovalActionAccessibleName);
        Assert.Equal(removalPending, draft.RemovalActionTooltip);
        Assert.Equal(removalPending, draft.WarningTooltip);
        Assert.DoesNotContain(RawPath, draft.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("C:\\Old", draft.WarningTooltip, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("C:\\Old", draft.RemovalActionTooltip, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConflictingAndUnavailableStatesRemainReadOnlyAndResetSkipsThem()
    {
        var conflicting = new StartupRegistrationDraft(
            new StartupRegistrationSnapshot(StartupRegistrationStatus.Conflicting, RawCommand),
            canRegisterCurrentExecutable: true);
        var unavailable = new StartupRegistrationDraft(
            new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Unavailable,
                Failure: StartupRegistrationFailure.AccessDenied),
            canRegisterCurrentExecutable: true);

        foreach (var draft in new[] { conflicting, unavailable })
        {
            Assert.False(draft.IsToggleOn);
            Assert.False(draft.IsToggleEnabled);
            Assert.True(draft.ShowWarningIcon);
            Assert.False(draft.ShowRepairButton);
            Assert.False(draft.CanRequestRepair);
            Assert.False(draft.IsRepairStaged);
            Assert.False(draft.IsRemovalStaged);
            Assert.Equal("Removal action", draft.RemovalActionAccessibleName);
            Assert.Equal(string.Empty, draft.RemovalActionTooltip);
            Assert.False(draft.SetEnabled(true));
            Assert.False(draft.SetEnabled(false));
            Assert.False(draft.RequestRepair());
            Assert.Equal(StartupDraftIntent.None, draft.Intent);
            Assert.False(draft.IsDirty);

            draft.ResetToDefaults();
            Assert.Equal(StartupDraftIntent.None, draft.Intent);
            Assert.False(draft.IsToggleOn);
            draft.ResetToApplied();
            Assert.Equal(StartupDraftIntent.None, draft.Intent);
            Assert.False(draft.IsDirty);
        }

        Assert.Contains("will not modify", conflicting.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Windows denied access", unavailable.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(RawPath, conflicting.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(RawCommand, conflicting.WarningTooltip, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("denied access", unavailable.WarningTooltip, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AcceptObservedAdoptsSuccessfulResultsAndResetsStagedIntent()
    {
        var draft = new StartupRegistrationDraft(
            new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent),
            canRegisterCurrentExecutable: true);
        Assert.True(draft.SetEnabled(true));

        draft.AcceptObserved(new StartupRegistrationSnapshot(
            StartupRegistrationStatus.Registered,
            RawCommand));

        Assert.Equal(StartupRegistrationStatus.Registered, draft.Status);
        Assert.True(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.False(draft.IsDirty);
        Assert.False(draft.ShowWarningIcon);

        Assert.True(draft.SetEnabled(false));
        draft.AcceptObserved(new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent));
        Assert.Equal(StartupRegistrationStatus.Absent, draft.Status);
        Assert.False(draft.IsToggleOn);
        Assert.Equal(StartupDraftIntent.None, draft.Intent);
        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void ConfirmationMessagesAreScopedAndSanitized()
    {
        Assert.Contains("Repair will replace", StartupConfirmationMessages.For(StartupConfirmationRequest.Repair), StringComparison.Ordinal);
        Assert.Contains("Remove will delete", StartupConfirmationMessages.For(StartupConfirmationRequest.RemoveStale), StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\Old", StartupConfirmationMessages.For(StartupConfirmationRequest.Repair), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("C:\\", StartupConfirmationMessages.For(StartupConfirmationRequest.RemoveStale), StringComparison.OrdinalIgnoreCase);
    }
}
