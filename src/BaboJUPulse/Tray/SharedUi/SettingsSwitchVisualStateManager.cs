using System.Windows;

namespace BaboJUPulse.Tray.SharedUi;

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
