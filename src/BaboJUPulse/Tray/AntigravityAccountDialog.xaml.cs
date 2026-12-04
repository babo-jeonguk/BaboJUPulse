using System.Windows;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Tray;

public partial class AntigravityAccountDialog : Window
{
    public AntigravityAccountDialog()
    {
        InitializeComponent();
        DialogWorkArea.Attach(this);
    }

    public string Alias => AliasTextBox.Text.Trim();

    public string Email => EmailTextBox.Text;

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateInput())
        {
            return;
        }

        DialogResult = true;
    }

    private bool ValidateInput()
    {
        if (string.IsNullOrWhiteSpace(Alias))
        {
            ShowError("Enter an account alias.");
            return false;
        }

        if (Alias.Length > 80)
        {
            ShowError("The account alias is too long.");
            return false;
        }

        if (!AntigravityProviderComposition.TryNormalizeIntendedEmail(Email, out _))
        {
            ShowError("Enter a valid email address for the Antigravity account you intend to monitor.");
            return false;
        }

        if (ConsentCheckBox.IsChecked != true)
        {
            ShowError("Consent is required before BaboJUPulse can create the local capture enrollment.");
            return false;
        }

        ErrorTextBlock.Visibility = Visibility.Collapsed;
        return true;
    }

    private void ShowError(string message)
    {
        ErrorTextBlock.Text = message;
        ErrorTextBlock.Visibility = Visibility.Visible;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
