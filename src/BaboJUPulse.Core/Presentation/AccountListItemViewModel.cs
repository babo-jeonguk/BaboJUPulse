using System.ComponentModel;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// One compact row in the Tray Popup account list. The local **QuotaAccountId** is the
/// routing identity; the alias is only a label and duplicate aliases are allowed.
/// </summary>
public sealed class AccountListItemViewModel : INotifyPropertyChanged
{
    private string _alias = string.Empty;
    private string _providerName = string.Empty;
    private string _statusText = "Waiting";
    private string _accessibleName = "Account";

    public AccountListItemViewModel(QuotaAccountId accountId) => AccountId = accountId;

    public event PropertyChangedEventHandler? PropertyChanged;

    public QuotaAccountId AccountId { get; }

    public string Alias
    {
        get => _alias;
        private set => SetField(ref _alias, value);
    }

    public string ProviderName
    {
        get => _providerName;
        private set => SetField(ref _providerName, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public string AccessibleName
    {
        get => _accessibleName;
        private set => SetField(ref _accessibleName, value);
    }

    public void Update(QuotaAccountState state, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(state);
        Alias = state.Account.Alias;
        ProviderName = ProviderDisplayName.Format(state.Account.ProviderId);
        StatusText = FormatStatus(state, isEnabled);
        AccessibleName = $"{ProviderName}. {state.Account.Alias}. {StatusText}";
    }

    private static string FormatStatus(QuotaAccountState state, bool isEnabled)
    {
        if (!isEnabled &&
            state.Failure is null &&
            state.Status is not (QuotaRefreshStatus.BindingUnavailable or QuotaRefreshStatus.ActivationDeferred))
        {
            return "Disabled";
        }

        if (state.IsStale)
        {
            return "Stale";
        }

        return state.Status switch
        {
            QuotaRefreshStatus.Waiting or QuotaRefreshStatus.WaitingForData => "Waiting",
            QuotaRefreshStatus.Refreshing => "Refreshing",
            QuotaRefreshStatus.Ready => "Current",
            QuotaRefreshStatus.Stale => "Stale",
            QuotaRefreshStatus.Conflict => "Conflict",
            QuotaRefreshStatus.AuthRequired => "Sign-in required",
            QuotaRefreshStatus.PermissionDenied => "Permission denied",
            QuotaRefreshStatus.Unsupported => "Unsupported",
            QuotaRefreshStatus.TransientFailure => "Retrying",
            QuotaRefreshStatus.Malformed => "Malformed",
            QuotaRefreshStatus.AccountMismatch => "Account mismatch",
            QuotaRefreshStatus.IdentityUnavailable => "Identity unavailable",
            QuotaRefreshStatus.BindingUnavailable => "Binding unavailable",
            QuotaRefreshStatus.ActivationDeferred => "Deferred",
            QuotaRefreshStatus.Deferred => "Paused",
            _ => "Unavailable",
        };
    }

    private void SetField(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (string.Equals(field, value, StringComparison.Ordinal))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
