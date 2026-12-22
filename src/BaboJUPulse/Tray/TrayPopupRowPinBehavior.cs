using System.Windows;
using System.Windows.Input;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

internal static class TrayPopupRowPinBehavior
{
    internal static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled",
        typeof(bool),
        typeof(TrayPopupRowPinBehavior),
        new PropertyMetadata(false, OnEnabledChanged));

    internal static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    internal static void SetEnabled(DependencyObject element, bool value) =>
        element.SetValue(EnabledProperty, value);

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        if (e.NewValue is true)
        {
            element.MouseEnter += OnMouseEnter;
        }
        else
        {
            element.MouseEnter -= OnMouseEnter;
        }
    }

    private static void OnMouseEnter(object sender, MouseEventArgs e)
    {
        _ = e;
        if (sender is FrameworkElement { DataContext: AccountListItemViewModel row } element &&
            row.IsOutcomePinned &&
            Window.GetWindow(element)?.DataContext is TrayPopupViewModel viewModel)
        {
            viewModel.AccountList.ClearOutcomePin(row.AccountId);
        }
    }
}
