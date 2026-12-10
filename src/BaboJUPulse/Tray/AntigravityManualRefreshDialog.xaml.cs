using System.Windows;

namespace BaboJUPulse.Tray;

/// <summary>
/// A per-acquisition confirmation. Consent is not stored or reused; every manual attempt
/// opens a fresh dialog and consumes one token.
/// </summary>
public partial class AntigravityManualRefreshDialog : Window
{
    public AntigravityManualRefreshDialog()
    {
        InitializeComponent();
        DialogWorkArea.Attach(this);
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (SessionsClosedCheckBox.IsChecked != true)
        {
            ErrorTextBlock.Text =
                "Confirm that existing Antigravity sessions are closed before this refresh.";
            ErrorTextBlock.Visibility = Visibility.Visible;
            return;
        }

        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
