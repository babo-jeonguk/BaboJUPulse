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
    private string _displayAlias = string.Empty;
    private string _providerName = string.Empty;
    private string _statusText = "Waiting";
    private string _accessibleName = "Account";
    private bool _showDisambiguator;

    public AccountListItemViewModel(QuotaAccountId accountId) => AccountId = accountId;

    public event PropertyChangedEventHandler? PropertyChanged;

    public QuotaAccountId AccountId { get; }

    public string Alias
    {
        get => _alias;
        private set => SetField(ref _alias, value);
    }

    public string DisplayAlias
    {
        get => _displayAlias;
        private set => SetField(ref _displayAlias, value);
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
        RefreshDisplayAlias();
    }

    /// <summary>
    /// A duplicate alias never selects an Account. When two rows share a label, a short
    /// suffix of the local **QuotaAccountId** keeps the rows distinguishable without
    /// exposing a provider identity.
    /// </summary>
    public void SetDisambiguator(bool show)
    {
        _showDisambiguator = show;
        RefreshDisplayAlias();
    }

    private void RefreshDisplayAlias()
    {
        DisplayAlias = _showDisambiguator
            ? $"{Alias} ({AccountId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture)[..6]})"
            : Alias;
        AccessibleName = $"{ProviderName}. {DisplayAlias}. {StatusText}";
    }

    private static string FormatStatus(QuotaAccountState state, bool isEnabled)
    {
        if (!isEnabled &&
            state.Failure is null &&
            state.Status is not (
                QuotaRefreshStatus.BindingUnavailable or
                QuotaRefreshStatus.ActivationDeferred or
                QuotaRefreshStatus.ContextUnavailable))
        {
            return "Disabled";
        }

        if (state.IsStale)
        {
            return "Stale";
        }

        return state.Status switch
        {
            QuotaRefreshStatus.NotChecked => "Not checked",
            QuotaRefreshStatus.Waiting or QuotaRefreshStatus.WaitingForData =>
                state.RequiresManualRefreshConfirmation ? "Not checked" : "Waiting",
            QuotaRefreshStatus.Refreshing => "Refreshing",
            QuotaRefreshStatus.Ready => state.RequiresManualRefreshConfirmation ? "Current (unverified)" : "Current",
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
            QuotaRefreshStatus.ContextUnavailable => "Context unavailable",
            QuotaRefreshStatus.NoSubscriptionQuota => "No subscription quota",
            QuotaRefreshStatus.ProviderError => "Provider error",
            QuotaRefreshStatus.PreflightRejected => "Close sessions",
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
