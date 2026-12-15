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
    private PresentationTone _statusTone = PresentationTone.Normal;
    private bool _hasUnverifiedContext;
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

    public PresentationTone StatusTone
    {
        get => _statusTone;
        private set => SetField(ref _statusTone, value);
    }

    public bool HasUnverifiedContext
    {
        get => _hasUnverifiedContext;
        private set => SetField(ref _hasUnverifiedContext, value);
    }

    public void Update(QuotaAccountState state, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(state);
        Alias = state.Account.Alias;
        ProviderName = ProviderDisplayName.Format(state.Account.ProviderId);
        StatusText = QuotaPresentationPolicy.FormatCompactAccountStatus(state, isEnabled);
        StatusTone = QuotaPresentationPolicy.GetAccountStatusTone(state, isEnabled);
        HasUnverifiedContext = QuotaPresentationPolicy.HasUnverifiedContext(state);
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

    private void SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
