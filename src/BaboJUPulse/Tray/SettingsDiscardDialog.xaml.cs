using System.Windows;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owned confirmation for ordinary Settings dismissal when staged changes are dirty.
/// Keep editing is the default, initial, and cancel action; only Discard consents.
/// </summary>
public partial class SettingsDiscardDialog : Window
{
    public SettingsDiscardDialog()
    {
        InitializeComponent();
        DialogWorkArea.Attach(this);
        Loaded += OnLoaded;
    }

    internal bool FocusDefaultAction() => KeepEditingButton.Focus();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _ = KeepEditingButton.Focus();
    }

    private void OnKeepEditingClick(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnDiscardClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
