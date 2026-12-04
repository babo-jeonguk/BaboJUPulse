using System.Windows;
using BaboJUPulse.Accounts;

namespace BaboJUPulse.Tray;

public partial class ProviderChooserDialog : Window
{
    public ProviderChooserDialog(IReadOnlyList<AccountProviderChoice> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        InitializeComponent();
        DialogWorkArea.Attach(this);
        ProviderComboBox.ItemsSource = providers;
        if (providers.Count > 0)
        {
            ProviderComboBox.SelectedIndex = 0;
        }
    }

    public AccountProviderChoice? SelectedProvider => ProviderComboBox.SelectedItem as AccountProviderChoice;

    private void OnContinueClick(object sender, RoutedEventArgs e)
    {
        if (SelectedProvider is null)
        {
            return;
        }

        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
