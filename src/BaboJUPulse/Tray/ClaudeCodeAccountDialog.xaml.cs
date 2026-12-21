using System.Windows;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

public partial class ClaudeCodeAccountDialog : Window, IEnrollmentDialog
{
    private readonly EnrollmentDialogController _controller;

    public ClaudeCodeAccountDialog(bool allowBack = false)
    {
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        SettingsFocusCues.Attach(this);
        ApplyPresentation();
        _controller = CreateController(allowBack);
        _controller.AttachClaudeCodeDiscovery(
            this,
            ConfigDirectoryTextBox,
            CandidatePanel,
            CandidateComboBox,
            ConsentCheckBox,
            allowBack);
    }

    EnrollmentExit IEnrollmentDialog.Exit => _controller.Exit;

    public string Alias => AliasTextBox.Text.Trim();

    public string ConfigDirectory => ConfigDirectoryTextBox.Text.Trim();

    void IEnrollmentDialog.PrepareForShow() => _controller.PrepareForShow();

    private void ApplyPresentation() =>
        DataContext = EnrollmentPresentation.Describe(
            ClaudeCodeQuotaProvider.ClaudeCodeProviderId,
            "Claude Code",
            "Subscription not verified");

    private EnrollmentDialogController CreateController(bool allowBack)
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
        };
        var controller = new EnrollmentDialogController(
            controls,
            isRebind: false,
            allowBack,
            CancelDialog,
            () => ConfigDirectoryTextBox,
            HasRequiredFields);
        controller.AttachText(ConfigDirectoryTextBox);
        controller.AttachText(AliasTextBox);
        controller.AttachConsent(ConsentCheckBox);
        controller.SetAccessibleNames(Title, $"Close {Title}", "Add account");
        controller.SetConfirmContent("Add account", "Add account");
        controller.UpdateFooterState();
        return controller;
    }

    private bool HasRequiredFields() =>
        !string.IsNullOrWhiteSpace(Alias) && !string.IsNullOrWhiteSpace(ConfigDirectory);

    private void OnBrowseDirectoryClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select the Claude Code configuration directory for this account",
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) == true)
        {
            _controller.SetDiscoveryTargetFromBrowse(dialog.FolderName);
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
        var valid = EnrollmentDialogInput.ValidateClaudeCode(
            Alias,
            ConfigDirectory,
            ConsentCheckBox.IsChecked == true,
            AliasTextBox,
            ConfigDirectoryTextBox,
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
