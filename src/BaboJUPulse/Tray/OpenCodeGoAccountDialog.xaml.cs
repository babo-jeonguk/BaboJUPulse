using System.Windows;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Tray;

public partial class OpenCodeGoAccountDialog : Window, IEnrollmentDialog
{
    private readonly EnrollmentDialogController _controller;

    public OpenCodeGoAccountDialog(bool allowBack = false)
    {
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        SettingsFocusCues.Attach(this);
        ApplyPresentation();
        _controller = CreateController(allowBack);
    }

    EnrollmentExit IEnrollmentDialog.Exit => _controller.Exit;

    public string Alias => AliasTextBox.Text.Trim();

    void IEnrollmentDialog.PrepareForShow() => _controller.PrepareForShow();

    public bool TryCopyKey(out byte[] key) =>
        EnrollmentDialogInput.TryCopyOpenCodeKey(KeyPasswordBox, out key);

    private void ApplyPresentation() =>
        DataContext = EnrollmentPresentation.Describe(
            OpenCodeGoProvider.ProviderId,
            "OpenCode Go",
            "Workspace not verified");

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
        controller.AttachPassword(KeyPasswordBox);
        controller.AttachConsent(ConsentCheckBox);
        controller.SetAccessibleNames(Title, $"Close {Title}", "Add account");
        controller.SetConfirmContent("Add account", "Add account");
        controller.UpdateFooterState();
        return controller;
    }

    private bool HasRequiredFields() =>
        !string.IsNullOrWhiteSpace(Alias) &&
        EnrollmentDialogInput.HasOpenCodeKey(KeyPasswordBox);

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
        var valid = EnrollmentDialogInput.ValidateOpenCodeGo(
            Alias,
            KeyPasswordBox.Password,
            ConsentCheckBox.IsChecked == true,
            AliasTextBox,
            KeyPasswordBox,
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
