using System.IO;
using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

internal sealed partial class CodexEnrollmentEditor : UserControl, IEnrollmentEditor
{
    private const string RebindConsent =
        "I consent to start the selected Codex app server again and re-read quota for this account.";

    private readonly bool _isRebind;
    private readonly EnrollmentDiscoveryView _discovery;
    private readonly EnrollmentEditorSupport _support;

    public CodexEnrollmentEditor(bool isRebind = false)
    {
        InitializeComponent();
        _isRebind = isRebind;
        var basePresentation = EnrollmentPresentation.Describe(
            CodexQuotaProvider.CodexProviderId,
            "Codex",
            "Local app-server");
        Presentation = isRebind
            ? basePresentation with { ShortConsent = RebindConsent, FullConsent = RebindConsent }
            : basePresentation;
        DataContext = Presentation;
        _support = new EnrollmentEditorSupport(OnEditorInputChanged, ConsentCheckBox);
        _support.AttachText(ExecutablePathTextBox);
        _support.AttachText(CodexHomeTextBox);
        _support.AttachText(AliasTextBox);
        _discovery = EnrollmentDiscoveryView.ForCodex(
            ExecutablePathTextBox,
            CandidatePanel,
            CandidateComboBox,
            ConsentCheckBox,
            enableDiscovery: !isRebind);
        _support.AttachDiscovery(_discovery);
        if (!isRebind)
        {
            _discovery.TrackOptionalConsentField(CodexHomeTextBox);
        }
        else
        {
            ExecutablePathTextBox.IsReadOnly = true;
            CodexHomeTextBox.IsReadOnly = true;
            AliasTextBox.IsReadOnly = true;
            BrowseExecutableButton.IsEnabled = false;
            BrowseHomeButton.IsEnabled = false;
        }
    }

    public event EventHandler? InputChanged;

    public ProviderId ProviderId => CodexQuotaProvider.CodexProviderId;

    public ProviderEnrollmentPresentation Presentation { get; }

    public FrameworkElement View => this;

    public bool HasRequiredFields =>
        !string.IsNullOrWhiteSpace(Alias) && !string.IsNullOrWhiteSpace(ExecutablePath);

    public bool HasConsent => ConsentCheckBox.IsChecked == true;

    internal string Alias => AliasTextBox.Text.Trim();

    internal string ExecutablePath => ExecutablePathTextBox.Text.Trim();

    internal string? CodexHome =>
        string.IsNullOrWhiteSpace(CodexHomeTextBox.Text) ? null : CodexHomeTextBox.Text.Trim();

    internal void Prefill(string executablePath, string? codexHome, string alias)
    {
        ExecutablePathTextBox.Text = executablePath;
        CodexHomeTextBox.Text = codexHome ?? string.Empty;
        AliasTextBox.Text = alias;
    }

    public void PrepareForShow() => _support.PrepareForShow();

    public void CancelDiscovery() => _support.CancelDiscovery();

    public void FreezeForSubmission() => _support.FreezeForSubmission();

    public bool Validate(IEnrollmentFeedback feedback)
    {
        ArgumentNullException.ThrowIfNull(feedback);
        return EnrollmentDialogInput.ValidateCodex(
            Alias,
            ExecutablePath,
            CodexHome,
            HasConsent,
            AliasTextBox,
            ExecutablePathTextBox,
            CodexHomeTextBox,
            ConsentCheckBox,
            feedback);
    }

    public void HandleSubmissionFailure()
    {
    }

    public FrameworkElement? FocusInitial() => ExecutablePathTextBox;

    public EnrollmentEditorSubmission CaptureSubmission() =>
        new CodexEnrollmentSubmission(Alias, ExecutablePath, CodexHome);

    public void Dispose()
    {
        _support.Dispose();
        InputChanged = null;
    }

    private void OnEditorInputChanged() => InputChanged?.Invoke(this, EventArgs.Empty);

    private void OnBrowseExecutableClick(object sender, RoutedEventArgs e)
    {
        if (_isRebind)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Select the Windows-native Codex executable",
            Filter = "Codex executable (codex.exe)|codex.exe|Executable files (*.exe)|*.exe|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            _discovery.SetTargetFromBrowse(dialog.FileName);
        }
    }

    private void OnBrowseHomeClick(object sender, RoutedEventArgs e)
    {
        if (_isRebind)
        {
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = "Select the existing Codex configuration home",
            Multiselect = false,
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            CodexHomeTextBox.Text = dialog.FolderName;
        }
    }
}
