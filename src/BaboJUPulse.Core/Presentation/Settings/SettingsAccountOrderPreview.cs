using BaboJUPulse.Core.Presentation.SharedUi.Accounts;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>Call it on the context that owns the list.</summary>
public sealed class SettingsAccountOrderPreview
{
    private readonly AccountListViewModel _accounts;
    private readonly Func<bool> _isStopping;

    public SettingsAccountOrderPreview(AccountListViewModel accounts, Func<bool> isStopping)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(isStopping);
        _accounts = accounts;
        _isStopping = isStopping;
    }

    public void Show(IReadOnlyList<Guid> accountOrder)
    {
        if (!_isStopping())
        {
            _accounts.PreviewAccountOrder(accountOrder);
        }
    }

    /// <summary>Returns the text to announce, or null.</summary>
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

    /// <param name="forShutdown">True for the shutdown close. While stopping, only that close withdraws the
    /// order, because it still runs before the window is released.</param>
    public void EndDialog(bool forShutdown)
    {
        if (forShutdown || !_isStopping())
        {
            _accounts.ClearAccountOrderPreview();
        }
    }
}
