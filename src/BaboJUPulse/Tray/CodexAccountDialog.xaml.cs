using System.IO;
using System.Windows;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas.Codex;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

public partial class CodexAccountDialog : Window, IEnrollmentDialog
{
    private const string AddTitle = "Add Codex account";
    private const string RebindTitle = "Rebind Codex account";
    private const string AddConsent =
        "I consent to start the selected Codex app server and read quota for this account.";
    private const string RebindConsent =
        "I consent to start the selected Codex app server again and re-read quota for this account.";

    private readonly EnrollmentDialogController _controller;

    public CodexAccountDialog(bool isRebind, bool allowBack = false)
    {
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        SettingsFocusCues.Attach(this);
        ApplyPresentation(isRebind);
        _controller = CreateController(isRebind, allowBack);
        _controller.AttachCodexDiscovery(
            this,
            ExecutablePathTextBox,
            CandidatePanel,
            CandidateComboBox,
            ConsentCheckBox,
            allowBack && !isRebind);
        if (allowBack && !isRebind)
        {
            _controller.TrackCodexHomeConsentChange(CodexHomeTextBox);
        }
    }

    EnrollmentExit IEnrollmentDialog.Exit => _controller.Exit;

    public string ExecutablePath => ExecutablePathTextBox.Text.Trim();

    public string? CodexHome =>
        string.IsNullOrWhiteSpace(CodexHomeTextBox.Text) ? null : CodexHomeTextBox.Text.Trim();

    public string Alias => AliasTextBox.Text.Trim();

    void IEnrollmentDialog.PrepareForShow() => _controller.PrepareForShow();

    public void Prefill(string executablePath, string? codexHome, string alias)
    {
        ExecutablePathTextBox.Text = executablePath;
        CodexHomeTextBox.Text = codexHome ?? string.Empty;
        AliasTextBox.Text = alias;
        _controller.ClearError();
        _controller.UpdateFooterState();
    }

    private void ApplyPresentation(bool isRebind)
    {
        var presentation = EnrollmentPresentation.Describe(
            CodexQuotaProvider.CodexProviderId,
            "Codex",
            "Local app-server");
        DataContext = presentation;
        Title = isRebind ? RebindTitle : AddTitle;
        HeadingText.Text = Title;
        ConsentText.Text = isRebind ? RebindConsent : presentation.ShortConsent;
        DetailsConsentText.Text = isRebind ? RebindConsent : presentation.FullConsent;
        ExecutablePathTextBox.IsReadOnly = isRebind;
        CodexHomeTextBox.IsReadOnly = isRebind;
        AliasTextBox.IsReadOnly = isRebind;
        BrowseExecutableButton.IsEnabled = !isRebind;
        BrowseHomeButton.IsEnabled = !isRebind;
    }

    private EnrollmentDialogController CreateController(bool isRebind, bool allowBack)
    {
        var controls = new EnrollmentDialogControls
        {
            Window = this,
            HeaderBar = HeaderBar,
            DetailsExpander = DetailsExpander,
            DetailsScrollViewer = DetailsScrollViewer,
            DetailsOverflowHint = DetailsOverflowHint,
            ErrorTextBlock = ErrorTextBlock,
            EnrollmentStatusText = EnrollmentStatusText,
            EnrollmentStatusDot = EnrollmentStatusDot,
            ConfirmButton = ConfirmButton,
            BackButton = BackButton,
            CloseButton = CloseButton,
            ConsentCheckBox = ConsentCheckBox,
            ConfirmToolTip = ConfirmToolTip,
        };
        var controller = new EnrollmentDialogController(
            controls,
            isRebind,
            allowBack && !isRebind,
            CancelDialog,
            () => ExecutablePathTextBox,
            HasRequiredFields);
        controller.AttachText(ExecutablePathTextBox);
        controller.AttachText(CodexHomeTextBox);
        controller.AttachText(AliasTextBox);
        controller.AttachConsent(ConsentCheckBox);
        controller.SetAccessibleNames(
            Title,
            $"Close {Title}",
            isRebind ? "Rebind account" : "Add account");
        controller.SetConfirmContent(
            isRebind ? "Rebind" : "Add account",
            isRebind ? "Rebind account" : "Add account");
        controller.UpdateFooterState();
        return controller;
    }

    private bool HasRequiredFields() =>
        !string.IsNullOrWhiteSpace(Alias) && !string.IsNullOrWhiteSpace(ExecutablePath);

    private void OnBrowseExecutableClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select the Windows-native Codex executable",
            Filter = "Codex executable (codex.exe)|codex.exe|Executable files (*.exe)|*.exe|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) == true)
        {
            _controller.SetDiscoveryTargetFromBrowse(dialog.FileName);
        }
    }

    private void OnBrowseHomeClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select the existing Codex configuration home",
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) == true)
        {
            CodexHomeTextBox.Text = dialog.FolderName;
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateInput())
        {
            return;
        }

        _controller.Confirm();
    }

    private bool ValidateInput()
    {
        var valid = EnrollmentDialogInput.ValidateCodex(
            Alias,
            ExecutablePath,
            CodexHome,
            ConsentCheckBox.IsChecked == true,
            AliasTextBox,
            ExecutablePathTextBox,
            CodexHomeTextBox,
            ConsentCheckBox,
            _controller);
        if (valid)
        {
            _controller.ClearError();
        }

        return valid;
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => _controller.Back();

    private void OnCancelClick(object sender, RoutedEventArgs e) => CancelDialog();

    private void OnCloseClick(object sender, RoutedEventArgs e) => CancelDialog();

    private void CancelDialog() => _controller.Cancel();
}
