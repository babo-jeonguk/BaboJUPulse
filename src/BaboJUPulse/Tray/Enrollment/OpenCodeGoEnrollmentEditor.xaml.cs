using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Tray.Enrollment;

internal sealed partial class OpenCodeGoEnrollmentEditor : UserControl, IEnrollmentEditor
{
    private readonly EnrollmentEditorSupport _support;

    public OpenCodeGoEnrollmentEditor()
    {
        InitializeComponent();
        Presentation = EnrollmentPresentation.Describe(OpenCodeGoDescription.Value);
        DataContext = Presentation;
        _support = new EnrollmentEditorSupport(OnEditorInputChanged, ConsentCheckBox);
        _support.AttachText(AliasTextBox);
        _support.AttachPassword(KeyPasswordBox, invalidatesConsent: true);
    }

    public event EventHandler? InputChanged;

    public ProviderId ProviderId => Presentation.ProviderId;

    public ProviderEnrollmentPresentation Presentation { get; }

    public FrameworkElement View => this;

    public bool HasRequiredFields =>
        !string.IsNullOrWhiteSpace(Alias) &&
        EnrollmentDialogInput.HasOpenCodeKey(KeyPasswordBox);

    public bool HasConsent => ConsentCheckBox.IsChecked == true;

    internal string Alias => AliasTextBox.Text.Trim();

    internal PasswordBox KeyPasswordBoxAccess => KeyPasswordBox;

    internal bool TryCopyKey(out byte[] key) =>
        EnrollmentDialogInput.TryCopyOpenCodeKey(KeyPasswordBox, out key);

    public void PrepareForShow()
    {
    }

    public void CancelDiscovery()
    {
    }

    public void FreezeForSubmission()
    {
    }

    public EnrollmentInput Input => new OpenCodeGoEnrollmentInput(Alias, () => KeyPasswordBox.Password);

    public EnrollmentKeySource? KeySource => new(TryCopyKey, OpenCodeGoEnrollmentInput.MissingKeyMessage);

    public FrameworkElement ControlOf(EnrollmentInputField field) => field switch
    {
        EnrollmentInputField.Key => KeyPasswordBox,
        EnrollmentInputField.Consent => ConsentCheckBox,
        _ => AliasTextBox,
    };

    public void HandleSubmissionFailure()
    {
        KeyPasswordBox.Password = string.Empty;
        ConsentCheckBox.IsChecked = false;
    }

    public FrameworkElement? FocusInitial() => AliasTextBox;

    public void Dispose()
    {
        _support.Dispose();
        InputChanged = null;
    }

    private void OnEditorInputChanged() => InputChanged?.Invoke(this, EventArgs.Empty);
}
