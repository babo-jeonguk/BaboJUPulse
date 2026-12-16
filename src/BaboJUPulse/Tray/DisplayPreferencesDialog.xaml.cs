using System.Windows;
using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Tray;

public partial class DisplayPreferencesDialog : Window
{
    private readonly DisplayPreferencesDraft _draft;
    private readonly AccountOrderSnapshot _snapshot;

    internal DisplayPreferencesDialog(
        DisplayPreferencesDraft draft,
        AccountOrderSnapshot snapshot,
        string? recoveryMessage)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(snapshot);

        _draft = draft;
        _snapshot = snapshot;
        InitializeComponent();
        AccountOrderList.ItemsSource = draft.AccountOrder;
        SelectFirstAccount();
        if (!string.IsNullOrWhiteSpace(recoveryMessage))
        {
            ShowNotice(recoveryMessage);
        }

        DialogWorkArea.Attach(this);
    }

    internal DisplayPreferencesDraft Draft => _draft;

    private void OnMoveAccountUpClick(object sender, RoutedEventArgs e)
    {
        if (AccountOrderList.SelectedItem is not AccountOrderEntry entry)
        {
            return;
        }

        if (_draft.MoveAccountUp(entry.AccountId))
        {
            AccountOrderList.ScrollIntoView(entry);
        }
    }

    private void OnMoveAccountDownClick(object sender, RoutedEventArgs e)
    {
        if (AccountOrderList.SelectedItem is not AccountOrderEntry entry)
        {
            return;
        }

        if (_draft.MoveAccountDown(entry.AccountId))
        {
            AccountOrderList.ScrollIntoView(entry);
        }
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        _draft.ResetToDefaults(_snapshot.Accounts);
        SelectFirstAccount();
        ShowNotice("Defaults are restored in this draft. Apply to save them; Cancel leaves the previous preferences unchanged.");
    }

    private void OnApplyClick(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;

    private void SelectFirstAccount()
    {
        if (AccountOrderList.Items.Count > 0)
        {
            AccountOrderList.SelectedIndex = 0;
        }
    }

    private void ShowNotice(string message)
    {
        NoticeTextBlock.Text = message;
        NoticeTextBlock.Visibility = Visibility.Visible;
    }
}
