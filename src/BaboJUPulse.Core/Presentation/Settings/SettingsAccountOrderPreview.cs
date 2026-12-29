using BaboJUPulse.Core.Presentation.SharedUi.Accounts;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// Decides when the popup shows and withdraws the account order staged in a Settings
/// dialog. A failed attempt concerns only the dialog that started it, while an accepted
/// order becomes the popup baseline through
/// <see cref="AccountListViewModel.ApplyAccountOrder"/> whichever dialog is open. Call it
/// on the context that owns the list.
/// </summary>
public sealed class SettingsAccountOrderPreview
{
    private readonly AccountListViewModel _accounts;
    private readonly Func<bool> _isStopping;

    /// <param name="accounts">The popup's account list.</param>
    /// <param name="isStopping">Whether Settings is shutting down now.</param>
    public SettingsAccountOrderPreview(AccountListViewModel accounts, Func<bool> isStopping)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(isStopping);
        _accounts = accounts;
        _isStopping = isStopping;
    }

    /// <summary>
    /// Shows the staged order without changing the saved one. Does nothing while stopping.
    /// </summary>
    public void Show(IReadOnlyList<Guid> accountOrder)
    {
        if (!_isStopping())
        {
            _accounts.PreviewAccountOrder(accountOrder);
        }
    }

    /// <summary>
    /// Handles a returned Apply result: withdraws the preview unless the account order was
    /// accepted, and returns the text to announce, which can be null. A result for a dialog
    /// that is no longer current, or one that arrives while stopping, changes nothing and
    /// returns null.
    /// </summary>
    /// <param name="result">The returned result.</param>
    /// <param name="isCurrentDialog">Whether the dialog that asked for Apply is still open.</param>
    public string? CompleteApply(SettingsApplyResult result, Func<bool> isCurrentDialog)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(isCurrentDialog);

        if (_isStopping() || !isCurrentDialog())
        {
            return null;
        }

        if (!result.AccountApplied)
        {
            _accounts.ClearAccountOrderPreview();
        }

        return result.Announcement;
    }

    /// <summary>
    /// Withdraws whatever the dialog left staged. While stopping, only the shutdown close
    /// does so, because it still runs before the window is released.
    /// </summary>
    /// <param name="forShutdown">Whether this is the shutdown close and not the end of the dialog's own turn.</param>
    public void EndDialog(bool forShutdown)
    {
        if (forShutdown || !_isStopping())
        {
            _accounts.ClearAccountOrderPreview();
        }
    }
}
