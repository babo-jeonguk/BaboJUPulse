using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

public partial class ClaudeCodeAccountDialog : Window
{
    public ClaudeCodeAccountDialog()
    {
        InitializeComponent();
        DialogWorkArea.Attach(this);
    }

    public string Alias => AliasTextBox.Text.Trim();

    public string ConfigDirectory => ConfigDirectoryTextBox.Text.Trim();

    private void OnBrowseDirectoryClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select the Claude Code configuration directory for this account",
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) == true)
        {
            ConfigDirectoryTextBox.Text = dialog.FolderName;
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

        if (string.IsNullOrWhiteSpace(ConfigDirectory) ||
            !Path.IsPathFullyQualified(ConfigDirectory) ||
            !Directory.Exists(ConfigDirectory))
        {
            ShowError("Select an existing absolute Claude Code configuration directory for this account.");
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
