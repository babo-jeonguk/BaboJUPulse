using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Tray;

internal sealed partial class OpenCodeGoEnrollmentEditor : UserControl, IEnrollmentEditor
{
    private readonly EnrollmentEditorSupport _support;

    public OpenCodeGoEnrollmentEditor()
    {
        InitializeComponent();
        Presentation = EnrollmentPresentation.Describe(
            OpenCodeGoProvider.ProviderId,
            "OpenCode Go",
            "Workspace not verified");
        DataContext = Presentation;
        _support = new EnrollmentEditorSupport(OnEditorInputChanged, ConsentCheckBox);
        _support.AttachText(AliasTextBox);
        _support.AttachPassword(KeyPasswordBox, invalidatesConsent: true);
    }

    public event EventHandler? InputChanged;

    public ProviderId ProviderId => OpenCodeGoProvider.ProviderId;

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

    public bool Validate(IEnrollmentFeedback feedback)
    {
        ArgumentNullException.ThrowIfNull(feedback);
        return EnrollmentDialogInput.ValidateOpenCodeGo(
            Alias,
            KeyPasswordBox.Password,
            HasConsent,
            AliasTextBox,
            KeyPasswordBox,
            ConsentCheckBox,
            feedback);
    }

    public void HandleSubmissionFailure()
    {
        KeyPasswordBox.Password = string.Empty;
        ConsentCheckBox.IsChecked = false;
    }

    public FrameworkElement? FocusInitial() => AliasTextBox;

    public EnrollmentEditorSubmission CaptureSubmission() =>
        new OpenCodeGoEnrollmentSubmission(Alias, TryCopyKey);

    public void Dispose()
    {
        _support.Dispose();
        InputChanged = null;
    }

    private void OnEditorInputChanged() => InputChanged?.Invoke(this, EventArgs.Empty);
}
