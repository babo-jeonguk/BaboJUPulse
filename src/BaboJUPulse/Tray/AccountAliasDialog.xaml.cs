using System.Windows;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray;

public partial class AccountAliasDialog : Window
{
    public AccountAliasDialog(string alias)
    {
        InitializeComponent();
        DialogWorkArea.Attach(this);
        AliasTextBox.Text = alias;
    }

    public string Alias => AliasTextBox.Text.Trim();

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Alias))
        {
            AliasTextBox.Focus();
            return;
        }

        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
