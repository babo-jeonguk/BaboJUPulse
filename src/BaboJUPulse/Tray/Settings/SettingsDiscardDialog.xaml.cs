using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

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
        DialogFocusCues.Attach(this);
        Loaded += OnLoaded;
        PreviewKeyDown += OnPreviewKeyDown;
        HeaderBar.MouseLeftButtonDown += OnHeaderBarMouseLeftButtonDown;
    }

    internal bool FocusDefaultAction() => KeepEditingButton.Focus();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        DialogFocusCues.SuppressForProgrammaticFocus(this);
        _ = KeepEditingButton.Focus();
    }

    private void OnHeaderBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 1)
        {
            return;
        }

        if (DialogVisualTree.FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
        }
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

    private void OnCloseClick(object sender, RoutedEventArgs e) => Decline();

    private void OnKeepEditingClick(object sender, RoutedEventArgs e) => Decline();

    private void OnDiscardClick(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Decline() => DialogResult = false;
}
