using System.Windows;
using System.Windows.Controls.Primitives;

namespace BaboJUPulse.Tray;

/// <summary>
/// Applies the Settings switch CheckStates with transitions only when motion is requested,
/// the switch is loaded and visible, and the OS client-area animation preference is enabled.
/// The preference is read for each transition rather than through static subscriptions.
/// </summary>
internal sealed class SettingsSwitchVisualStateManager : VisualStateManager
{
    protected override bool GoToStateCore(
        FrameworkElement control,
        FrameworkElement stateGroupsRoot,
        string stateName,
        VisualStateGroup group,
        VisualState state,
        bool useTransitions)
    {
        if (control is null || stateGroupsRoot is null || group is null || state is null)
        {
            return false;
        }

        var transitions = useTransitions
            && control.IsLoaded
            && control.IsVisible
            && stateGroupsRoot.IsLoaded
            && stateGroupsRoot.IsVisible
            && SystemParameters.ClientAreaAnimation;
        return base.GoToStateCore(control, stateGroupsRoot, stateName, group, state, transitions);
    }
}

/// <summary>
/// Drives the Settings switch CheckStates from the native ToggleButton state. The initial
/// state snaps without animation; only explicit Checked/Unchecked changes request transitions.
/// </summary>
internal static class SettingsSwitchMotion
{
    public static readonly DependencyProperty IsAttachedProperty =
        DependencyProperty.RegisterAttached(
            "IsAttached",
            typeof(bool),
            typeof(SettingsSwitchMotion),
            new PropertyMetadata(false, OnIsAttachedChanged));

    public static bool GetIsAttached(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsAttachedProperty);
    }

    public static void SetIsAttached(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsAttachedProperty, value);
    }

    private static void OnIsAttachedChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not ToggleButton toggle)
        {
            return;
        }

        if (e.NewValue is true)
        {
            toggle.Loaded += OnToggleLoaded;
            toggle.Checked += OnToggleStateChanged;
            toggle.Unchecked += OnToggleStateChanged;
            if (toggle.IsLoaded)
            {
                ApplyState(toggle, useTransitions: false);
            }
        }
        else
        {
            toggle.Loaded -= OnToggleLoaded;
            toggle.Checked -= OnToggleStateChanged;
            toggle.Unchecked -= OnToggleStateChanged;
        }
    }

    private static void OnToggleLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton toggle)
        {
            ApplyState(toggle, useTransitions: false);
        }
    }

    private static void OnToggleStateChanged(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { IsLoaded: true } toggle)
        {
            ApplyState(toggle, useTransitions: true);
        }
    }

    private static void ApplyState(ToggleButton toggle, bool useTransitions)
    {
        _ = VisualStateManager.GoToState(
            toggle,
            toggle.IsChecked == true ? "Checked" : "Unchecked",
            useTransitions);
    }
}
