using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

internal sealed partial class AntigravityEnrollmentEditor : UserControl, IEnrollmentEditor
{
    private readonly EnrollmentDiscoveryView _discovery;
    private readonly EnrollmentEditorSupport _support;

    public AntigravityEnrollmentEditor()
    {
        InitializeComponent();
        Presentation = EnrollmentPresentation.Describe(
            AntigravityQuotaProvider.AntigravityProviderId,
            "Antigravity",
            "CLI sign-in not verified");
        DataContext = Presentation;
        _support = new EnrollmentEditorSupport(OnEditorInputChanged, ConsentCheckBox);
        _support.AttachText(AliasTextBox);
        _support.AttachText(ExecutablePathTextBox);
        _discovery = EnrollmentDiscoveryView.ForAntigravity(
            ExecutablePathTextBox,
            CandidatePanel,
            CandidateComboBox,
            ConsentCheckBox,
            enableDiscovery: true);
        _support.AttachDiscovery(_discovery);
    }

    public event EventHandler? InputChanged;

    public ProviderId ProviderId => AntigravityQuotaProvider.AntigravityProviderId;

    public ProviderEnrollmentPresentation Presentation { get; }

    public FrameworkElement View => this;

    public bool HasRequiredFields =>
        !string.IsNullOrWhiteSpace(Alias) && !string.IsNullOrWhiteSpace(ExecutablePath);

    public bool HasConsent => ConsentCheckBox.IsChecked == true;

    internal string Alias => AliasTextBox.Text.Trim();

    internal string ExecutablePath => ExecutablePathTextBox.Text.Trim();

    public void PrepareForShow() => _support.PrepareForShow();

    public void CancelDiscovery() => _support.CancelDiscovery();

    public void FreezeForSubmission() => _support.FreezeForSubmission();

    public bool Validate(IEnrollmentFeedback feedback)
    {
        ArgumentNullException.ThrowIfNull(feedback);
        return EnrollmentDialogInput.ValidateAntigravity(
            Alias,
            ExecutablePath,
            HasConsent,
            AliasTextBox,
            ExecutablePathTextBox,
            ConsentCheckBox,
            feedback);
    }

    public void HandleSubmissionFailure()
    {
    }

    public FrameworkElement? FocusInitial() => AliasTextBox;

    public EnrollmentEditorSubmission CaptureSubmission() =>
        new AntigravityEnrollmentSubmission(Alias, ExecutablePath);

    public void Dispose()
    {
        _support.Dispose();
        InputChanged = null;
    }

    private void OnEditorInputChanged() => InputChanged?.Invoke(this, EventArgs.Empty);

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select the Antigravity CLI executable",
            CheckFileExists = true,
            CheckPathExists = true,
            Filter = "Windows executable (*.exe)|*.exe",
            Multiselect = false,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            _discovery.SetTargetFromBrowse(dialog.FileName);
        }
    }
}
