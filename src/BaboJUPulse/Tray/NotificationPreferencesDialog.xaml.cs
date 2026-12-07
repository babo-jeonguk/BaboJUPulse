using System.Globalization;
using System.Windows;
using BaboJUPulse.Core.Notifications;

namespace BaboJUPulse.Tray;

/// <summary>
/// The compact secondary notification settings surface. It validates a user-edited draft,
/// forwards one explicit Apply or Reset to the Core session, and keeps Cancel free of any
/// durable change. Business rules stay in the Core preference contract.
/// </summary>
public partial class NotificationPreferencesDialog : Window
{
    internal NotificationPreferencesDialog(
        NotificationPreferences applied,
        string? notice)
    {
        ArgumentNullException.ThrowIfNull(applied);

        InitializeComponent();
        DialogWorkArea.Attach(this);
        Populate(applied);
        if (!string.IsNullOrWhiteSpace(notice))
        {
            NoticeTextBlock.Text = notice;
            NoticeTextBlock.Visibility = Visibility.Visible;
        }
    }

    internal NotificationPreferences? SelectedPreferences { get; private set; }

    internal bool ResetRequested { get; private set; }

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        var validation = NotificationPreferences.TryCreate(
            EnabledCheckBox.IsChecked == true,
            ResourceCheckBox.IsChecked == true,
            QuotaCheckBox.IsChecked == true,
            Parse(ResourceHighTextBox.Text),
            Parse(ResourceClearTextBox.Text),
            Parse(QuotaLowTextBox.Text),
            Parse(QuotaClearTextBox.Text));

        if (validation.Preferences is not { } preferences)
        {
            ShowError(validation.Error ?? "The notification thresholds are not valid.");
            return;
        }

        SelectedPreferences = preferences;
        ResetRequested = false;
        DialogResult = true;
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(
                this,
                "Reset removes the saved notification preference file and turns all notifications off. Apply and restart behavior remain independent. Continue?",
                "BaboJUPulse",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        Populate(NotificationPreferences.Default);
        SelectedPreferences = null;
        ResetRequested = true;
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        SelectedPreferences = null;
        ResetRequested = false;
        DialogResult = false;
    }

    private void Populate(NotificationPreferences preferences)
    {
        EnabledCheckBox.IsChecked = preferences.IsEnabled;
        ResourceCheckBox.IsChecked = preferences.ResourceAlertsEnabled;
        QuotaCheckBox.IsChecked = preferences.QuotaAlertsEnabled;
        ResourceHighTextBox.Text = preferences.ResourceHighPercent.ToString(CultureInfo.CurrentCulture);
        ResourceClearTextBox.Text = preferences.ResourceClearPercent.ToString(CultureInfo.CurrentCulture);
        QuotaLowTextBox.Text = preferences.QuotaLowRemainingPercent.ToString(CultureInfo.CurrentCulture);
        QuotaClearTextBox.Text = preferences.QuotaClearRemainingPercent.ToString(CultureInfo.CurrentCulture);
        ErrorTextBlock.Visibility = Visibility.Collapsed;
    }

    private static int Parse(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value)
            ? value
            : -1;

    private void ShowError(string message)
    {
        ErrorTextBlock.Text = message;
        ErrorTextBlock.Visibility = Visibility.Visible;
    }

}
