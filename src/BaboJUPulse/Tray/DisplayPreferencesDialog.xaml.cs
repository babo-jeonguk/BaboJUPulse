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
        MetricsList.ItemsSource = draft.Metrics;
        AccountOrderList.ItemsSource = draft.AccountOrder;
        SelectFirstMetric();
        SelectFirstAccount();
        if (!string.IsNullOrWhiteSpace(recoveryMessage))
        {
            ShowNotice(recoveryMessage);
        }

        DialogWorkArea.Attach(this);
    }

    internal DisplayPreferencesDraft Draft => _draft;

    private void OnMoveMetricUpClick(object sender, RoutedEventArgs e)
    {
        var index = MetricsList.SelectedIndex;
        if (_draft.MoveMetricUp(index))
        {
            MetricsList.SelectedIndex = index - 1;
            MetricsList.ScrollIntoView(MetricsList.SelectedItem);
        }
    }

    private void OnMoveMetricDownClick(object sender, RoutedEventArgs e)
    {
        var index = MetricsList.SelectedIndex;
        if (_draft.MoveMetricDown(index))
        {
            MetricsList.SelectedIndex = index + 1;
            MetricsList.ScrollIntoView(MetricsList.SelectedItem);
        }
    }

    private void OnMoveAccountUpClick(object sender, RoutedEventArgs e)
    {
        var index = AccountOrderList.SelectedIndex;
        if (_draft.MoveAccountUp(index))
        {
            AccountOrderList.SelectedIndex = index - 1;
            AccountOrderList.ScrollIntoView(AccountOrderList.SelectedItem);
        }
    }

    private void OnMoveAccountDownClick(object sender, RoutedEventArgs e)
    {
        var index = AccountOrderList.SelectedIndex;
        if (_draft.MoveAccountDown(index))
        {
            AccountOrderList.SelectedIndex = index + 1;
            AccountOrderList.ScrollIntoView(AccountOrderList.SelectedItem);
        }
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        _draft.ResetToDefaults(_snapshot.Accounts);
        SelectFirstMetric();
        SelectFirstAccount();
        ShowNotice("Defaults are restored in this draft. Apply to save them; Cancel leaves the previous preferences unchanged.");
    }

    private void OnApplyClick(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;

    private void SelectFirstMetric()
    {
        if (MetricsList.Items.Count > 0)
        {
            MetricsList.SelectedIndex = 0;
        }
    }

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
