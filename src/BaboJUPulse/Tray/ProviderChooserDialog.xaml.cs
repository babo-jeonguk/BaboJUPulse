using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

public partial class ProviderChooserDialog : Window
{
    private readonly ProviderChooserCatalog _catalog;
    private readonly EnrollmentDialogChrome _chrome;

    public ProviderChooserDialog(
        IReadOnlyList<AccountProviderChoice> providers,
        ProviderId? rememberedProvider = null)
    {
        ArgumentNullException.ThrowIfNull(providers);
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        SettingsFocusCues.Attach(this);
        _catalog = new ProviderChooserCatalog(providers);
        _chrome = new EnrollmentDialogChrome(
            this,
            HeaderBar,
            DetailsExpander,
            DetailsScrollViewer,
            DetailsOverflowHint,
            Cancel,
            FocusInitial);
        InitializeSelection(rememberedProvider);
    }

    public AccountProviderChoice? SelectedProvider =>
        ProviderListBox.SelectedItem is ProviderEnrollmentPresentation presentation
            ? _catalog.ResolveChoice(presentation)
            : null;

    private void InitializeSelection(ProviderId? rememberedProvider)
    {
        ProviderListBox.ItemsSource = _catalog.Presentations;
        ProviderCountText.Text = _catalog.CountText;
        var selectedIndex = _catalog.FindInitialIndex(rememberedProvider);
        if (selectedIndex >= 0)
        {
            ProviderListBox.SelectedIndex = selectedIndex;
        }

        UpdateContinueState();
    }

    private void OnProviderSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _chrome.ResetDetailsForProviderChange();
        UpdateContinueState();
    }

    private void UpdateContinueState()
    {
        ContinueButton.IsEnabled = ProviderListBox.SelectedItem is ProviderEnrollmentPresentation;
    }

    private FrameworkElement? FocusInitial()
    {
        if (ProviderListBox.SelectedIndex < 0)
        {
            return ProviderListBox;
        }

        ProviderListBox.ScrollIntoView(ProviderListBox.SelectedItem);
        ProviderListBox.UpdateLayout();
        return ProviderListBox.ItemContainerGenerator.ContainerFromIndex(ProviderListBox.SelectedIndex)
            is ListBoxItem item
            ? item
            : ProviderListBox;
    }

    private void OnContinueClick(object sender, RoutedEventArgs e)
    {
        if (SelectedProvider is null)
        {
            return;
        }

        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Cancel();

    private void OnCloseClick(object sender, RoutedEventArgs e) => Cancel();

    private void Cancel()
    {
        if (IsVisible)
        {
            DialogResult = false;
        }
    }
}
