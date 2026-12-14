using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

public partial class AntigravityAccountDialog : Window
{
    public AntigravityAccountDialog()
    {
        InitializeComponent();
        DialogWorkArea.Attach(this);
    }

    public string Alias => AliasTextBox.Text.Trim();

    public string ExecutablePath => ExecutablePathTextBox.Text.Trim();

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
            ExecutablePathTextBox.Text = dialog.FileName;
        }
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

        if (string.IsNullOrWhiteSpace(ExecutablePath) ||
            !Path.IsPathRooted(ExecutablePath))
        {
            ShowError("Select the existing Antigravity CLI executable.");
            return false;
        }

        if (ConsentCheckBox.IsChecked != true)
        {
            ShowError("Consent is required before BaboJUPulse can enroll the manual CLI source.");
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
