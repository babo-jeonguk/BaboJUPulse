using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

internal sealed partial class ClaudeCodeEnrollmentEditor : UserControl, IEnrollmentEditor
{
    private readonly EnrollmentDiscoveryView _discovery;
    private readonly EnrollmentEditorSupport _support;

    public ClaudeCodeEnrollmentEditor()
    {
        InitializeComponent();
        Presentation = EnrollmentPresentation.Describe(
            ClaudeCodeQuotaProvider.ClaudeCodeProviderId,
            "Claude Code",
            "Subscription not verified");
        DataContext = Presentation;
        _support = new EnrollmentEditorSupport(OnEditorInputChanged, ConsentCheckBox);
        _support.AttachText(ConfigDirectoryTextBox);
        _support.AttachText(AliasTextBox);
        _discovery = EnrollmentDiscoveryView.ForClaudeCode(
            ConfigDirectoryTextBox,
            CandidatePanel,
            CandidateComboBox,
            ConsentCheckBox,
            enableDiscovery: true);
        _support.AttachDiscovery(_discovery);
    }

    public event EventHandler? InputChanged;

    public ProviderId ProviderId => ClaudeCodeQuotaProvider.ClaudeCodeProviderId;

    public ProviderEnrollmentPresentation Presentation { get; }

    public FrameworkElement View => this;

    public bool HasRequiredFields =>
        !string.IsNullOrWhiteSpace(Alias) && !string.IsNullOrWhiteSpace(ConfigDirectory);

    public bool HasConsent => ConsentCheckBox.IsChecked == true;

    internal string Alias => AliasTextBox.Text.Trim();

    internal string ConfigDirectory => ConfigDirectoryTextBox.Text.Trim();

    public void PrepareForShow() => _support.PrepareForShow();

    public void CancelDiscovery() => _support.CancelDiscovery();

    public void FreezeForSubmission() => _support.FreezeForSubmission();

    public bool Validate(IEnrollmentFeedback feedback)
    {
        ArgumentNullException.ThrowIfNull(feedback);
        return EnrollmentDialogInput.ValidateClaudeCode(
            Alias,
            ConfigDirectory,
            HasConsent,
            AliasTextBox,
            ConfigDirectoryTextBox,
            ConsentCheckBox,
            feedback);
    }

    public void HandleSubmissionFailure()
    {
    }

    public FrameworkElement? FocusInitial() => ConfigDirectoryTextBox;

    public EnrollmentEditorSubmission CaptureSubmission() =>
        new ClaudeCodeEnrollmentSubmission(Alias, ConfigDirectory);

    public void Dispose()
    {
        _support.Dispose();
        InputChanged = null;
    }

    private void OnEditorInputChanged() => InputChanged?.Invoke(this, EventArgs.Empty);

    private void OnBrowseDirectoryClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select the Claude Code configuration directory for this account",
            Multiselect = false,
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            _discovery.SetTargetFromBrowse(dialog.FolderName);
        }
    }
}
