using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

public partial class CodexAccountDialog : Window
{
    public CodexAccountDialog(bool isRebind)
    {
        InitializeComponent();
        DialogWorkArea.Attach(this);
        HeadingText.Text = isRebind
            ? "Re-confirm this Codex subscription"
            : "Monitor one Codex subscription";
        ConfirmButton.Content = isRebind ? "Rebind" : "Add account";
        Title = isRebind ? "Rebind Codex account" : "Add Codex account";
        ConsentText.Text = isRebind
            ? "I consent to start the selected Codex app server again and re-read quota for this account."
            : "I consent to start the selected Codex app server and read quota for this account.";

        ExecutablePathTextBox.IsReadOnly = isRebind;
        CodexHomeTextBox.IsReadOnly = isRebind;
        AliasTextBox.IsReadOnly = isRebind;
        BrowseExecutableButton.IsEnabled = !isRebind;
        BrowseHomeButton.IsEnabled = !isRebind;
    }

    public string ExecutablePath => ExecutablePathTextBox.Text.Trim();

    public string? CodexHome =>
        string.IsNullOrWhiteSpace(CodexHomeTextBox.Text) ? null : CodexHomeTextBox.Text.Trim();

    public string Alias => AliasTextBox.Text.Trim();

    public void Prefill(string executablePath, string? codexHome, string alias)
    {
        ExecutablePathTextBox.Text = executablePath;
        CodexHomeTextBox.Text = codexHome ?? string.Empty;
        AliasTextBox.Text = alias;
    }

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
            ExecutablePathTextBox.Text = dialog.FileName;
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

        if (string.IsNullOrWhiteSpace(ExecutablePath) || !Path.IsPathFullyQualified(ExecutablePath) || !File.Exists(ExecutablePath))
        {
            ShowError("Select an existing absolute path to the Windows-native Codex executable.");
            return false;
        }

        if (!string.Equals(Path.GetExtension(ExecutablePath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            ShowError("Select a Windows-native .exe Codex executable.");
            return false;
        }

        if (CodexHome is { } home && (!Path.IsPathFullyQualified(home) || !Directory.Exists(home)))
        {
            ShowError("The Codex home must be an existing absolute directory, or blank.");
            return false;
        }

        if (ConsentCheckBox.IsChecked != true)
        {
            ShowError("Consent is required before BaboJUPulse can start the Codex app server.");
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
