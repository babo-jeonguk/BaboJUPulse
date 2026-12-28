using System.Windows;
using System.Windows.Controls.Primitives;

namespace BaboJUPulse.Tray.SharedUi;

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
