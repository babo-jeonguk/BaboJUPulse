using System.Windows;
using System.Windows.Input;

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
        PreviewKeyDown += OnPreviewKeyDown;
    }

    internal bool FocusDefaultAction() => KeepEditingButton.Focus();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _ = KeepEditingButton.Focus();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        if (e.IsRepeat)
        {
            return;
        }

        Decline();
    }

    private void OnKeepEditingClick(object sender, RoutedEventArgs e) => Decline();

    private void OnDiscardClick(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Decline() => DialogResult = false;
}
