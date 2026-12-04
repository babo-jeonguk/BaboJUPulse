using System.Text;
using System.Windows;
using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Tray;

public partial class OpenCodeGoAccountDialog : Window
{
    public OpenCodeGoAccountDialog()
    {
        InitializeComponent();
        DialogWorkArea.Attach(this);
    }

    public string Alias => AliasTextBox.Text.Trim();

    public bool TryCopyKey(out byte[] key)
    {
        var password = KeyPasswordBox.Password;
        if (string.IsNullOrEmpty(password))
        {
            key = [];
            return false;
        }

        key = Encoding.UTF8.GetBytes(password);
        KeyPasswordBox.Password = string.Empty;
        return true;
    }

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

        var password = KeyPasswordBox.Password;
        if (string.IsNullOrEmpty(password))
        {
            ShowError("Enter the OpenCode Go API key.");
            return false;
        }

        if (Encoding.UTF8.GetByteCount(password) > ProviderSecret.MaximumSecretBytes)
        {
            ShowError("The API key is too long.");
            return false;
        }

        if (password.Any(char.IsControl) || password.Any(char.IsWhiteSpace))
        {
            ShowError("The API key contains whitespace or control characters. Paste only the key value.");
            return false;
        }

        if (ConsentCheckBox.IsChecked != true)
        {
            ShowError("Consent is required before BaboJUPulse can store and use the key.");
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
