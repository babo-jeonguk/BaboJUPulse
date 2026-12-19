using System.Windows;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas.Antigravity;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

public partial class AntigravityAccountDialog : Window, IEnrollmentDialog
{
    private readonly EnrollmentDialogController _controller;

    public AntigravityAccountDialog(bool allowBack = false)
    {
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        SettingsFocusCues.Attach(this);
        ApplyPresentation();
        _controller = CreateController(allowBack);
        _controller.AttachAntigravityDiscovery(
            this,
            ExecutablePathTextBox,
            CandidatePanel,
            CandidateComboBox,
            ConsentCheckBox,
            allowBack);
    }

    EnrollmentExit IEnrollmentDialog.Exit => _controller.Exit;

    public string Alias => AliasTextBox.Text.Trim();

    public string ExecutablePath => ExecutablePathTextBox.Text.Trim();

    void IEnrollmentDialog.PrepareForShow() => _controller.PrepareForShow();

    private void ApplyPresentation() =>
        DataContext = EnrollmentPresentation.Describe(
            AntigravityQuotaProvider.AntigravityProviderId,
            "Antigravity",
            "CLI sign-in not verified");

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
            () => AliasTextBox,
            HasRequiredFields);
        controller.AttachText(AliasTextBox);
        controller.AttachText(ExecutablePathTextBox);
        controller.AttachConsent(ConsentCheckBox);
        controller.SetAccessibleNames(Title, $"Close {Title}", "Add account");
        controller.SetConfirmContent("Add account", "Add account");
        controller.UpdateFooterState();
        return controller;
    }

    private bool HasRequiredFields() =>
        !string.IsNullOrWhiteSpace(Alias) && !string.IsNullOrWhiteSpace(ExecutablePath);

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
        if (dialog.ShowDialog(this) == true)
        {
            _controller.SetDiscoveryTargetFromBrowse(dialog.FileName);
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
        var valid = EnrollmentDialogInput.ValidateAntigravity(
            Alias,
            ExecutablePath,
            ConsentCheckBox.IsChecked == true,
            AliasTextBox,
            ExecutablePathTextBox,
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
