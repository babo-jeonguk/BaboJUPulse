using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Window-owned Settings focus-cue modality. Cues are hidden after pointer input
/// until keyboard navigation or activation, and are always shown in high contrast.
/// </summary>
public static class SettingsFocusCues
{
    public static readonly DependencyProperty ShowCuesProperty =
        DependencyProperty.RegisterAttached(
            "ShowCues",
            typeof(bool),
            typeof(SettingsFocusCues),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    private static readonly DependencyProperty ControllerProperty =
        DependencyProperty.RegisterAttached(
            "Controller",
            typeof(Controller),
            typeof(SettingsFocusCues),
            new PropertyMetadata(null));

    private static readonly DependencyProperty HighContrastProperty =
        DependencyProperty.RegisterAttached(
            "HighContrast",
            typeof(bool),
            typeof(SettingsFocusCues),
            new PropertyMetadata(false, OnHighContrastChanged));

    public static bool GetShowCues(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(ShowCuesProperty);
    }

    public static void SetShowCues(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ShowCuesProperty, value);
    }

    internal static void Attach(SettingsDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);

        var controller = new Controller(dialog);
        dialog.SetValue(ControllerProperty, controller);
        controller.Subscribe();
        dialog.SetResourceReference(HighContrastProperty, SystemParameters.HighContrastKey);
        controller.Refresh();
    }

    internal static void SuppressForProgrammaticFocus(SettingsDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        if (dialog.GetValue(ControllerProperty) is Controller controller)
        {
            controller.SuppressForProgrammaticFocus();
        }
    }

    private static void OnHighContrastChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is SettingsDialog dialog &&
            dialog.GetValue(ControllerProperty) is Controller controller)
        {
            controller.Refresh();
        }
    }

    private sealed class Controller
    {
        private readonly SettingsDialog _dialog;
        private readonly FocusCueModality _modality = new();
        private readonly KeyEventHandler _keyDownHandler;
        private readonly MouseButtonEventHandler _mouseDownHandler;
        private readonly StylusDownEventHandler _stylusDownHandler;
        private readonly EventHandler<TouchEventArgs> _touchDownHandler;
        private bool _detached;

        internal Controller(SettingsDialog dialog)
        {
            _dialog = dialog;
            _keyDownHandler = OnPreviewKeyDown;
            _mouseDownHandler = OnPreviewMouseDown;
            _stylusDownHandler = OnPreviewStylusDown;
            _touchDownHandler = OnPreviewTouchDown;
        }

        internal void Subscribe()
        {
            _dialog.AddHandler(UIElement.PreviewKeyDownEvent, _keyDownHandler, handledEventsToo: true);
            _dialog.AddHandler(UIElement.PreviewMouseDownEvent, _mouseDownHandler, handledEventsToo: true);
            _dialog.AddHandler(UIElement.PreviewStylusDownEvent, _stylusDownHandler, handledEventsToo: true);
            _dialog.AddHandler(UIElement.PreviewTouchDownEvent, _touchDownHandler, handledEventsToo: true);
            _dialog.Closed += OnClosed;
        }

        internal void Refresh()
        {
            if (_detached)
            {
                return;
            }

            var highContrast = _dialog.GetValue(HighContrastProperty) is true;
            SetShowCues(_dialog, _modality.ShowCues(highContrast));
        }

        internal void SuppressForProgrammaticFocus()
        {
            if (_modality.ResetForProgrammaticFocus())
            {
                Refresh();
            }
        }

        private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e) => NotePointerDown();

        private void OnPreviewStylusDown(object sender, StylusDownEventArgs e) => NotePointerDown();

        private void OnPreviewTouchDown(object? sender, TouchEventArgs e) => NotePointerDown();

        private void NotePointerDown()
        {
            if (_modality.Apply(FocusCueInput.PointerDown))
            {
                Refresh();
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var systemKey = e.Key == Key.System;
            var key = systemKey ? e.SystemKey : e.Key;
            if (IsModifierKey(key))
            {
                NoteInput(FocusCueInput.ModifierOnly);
                return;
            }

            if (key == Key.Tab)
            {
                NoteInput(FocusCueInput.KeyboardNavigation);
                return;
            }

            if (IsEditingControl(Keyboard.FocusedElement))
            {
                NoteInput(FocusCueInput.KeyboardEditing);
                return;
            }

            if (systemKey || IsKeyboardCueKey(key))
            {
                NoteInput(FocusCueInput.KeyboardNavigation);
            }
        }

        private void NoteInput(FocusCueInput input)
        {
            if (_modality.Apply(input))
            {
                Refresh();
            }
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            if (_detached)
            {
                return;
            }

            _detached = true;
            _dialog.RemoveHandler(UIElement.PreviewKeyDownEvent, _keyDownHandler);
            _dialog.RemoveHandler(UIElement.PreviewMouseDownEvent, _mouseDownHandler);
            _dialog.RemoveHandler(UIElement.PreviewStylusDownEvent, _stylusDownHandler);
            _dialog.RemoveHandler(UIElement.PreviewTouchDownEvent, _touchDownHandler);
            _dialog.Closed -= OnClosed;
            _dialog.ClearValue(ControllerProperty);
            _dialog.ClearValue(HighContrastProperty);
            _dialog.ClearValue(ShowCuesProperty);
        }

        private static bool IsEditingControl(IInputElement? focused)
        {
            if (focused is not DependencyObject element)
            {
                return false;
            }

            if (element is TextBoxBase or PasswordBox)
            {
                return true;
            }

            return SettingsVisualTree.FindAncestor<TextBoxBase>(element) is not null ||
                SettingsVisualTree.FindAncestor<PasswordBox>(element) is not null;
        }

        private static bool IsModifierKey(Key key) => key is
            Key.LeftShift or Key.RightShift or
            Key.LeftCtrl or Key.RightCtrl or
            Key.LeftAlt or Key.RightAlt or
            Key.LWin or Key.RWin or
            Key.None;

        private static bool IsKeyboardCueKey(Key key) => key is
            Key.Left or Key.Right or Key.Up or Key.Down or
            Key.Home or Key.End or Key.PageUp or Key.PageDown or
            Key.Enter or Key.Space;
    }
}
