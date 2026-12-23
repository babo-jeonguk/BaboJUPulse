using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Mounts at most one active provider editor for the Add account shell, owns its
/// explicit detach/clear lifecycle, and keeps Details bound to that provider.
/// </summary>
internal sealed class AddAccountEditorHost
{
    private readonly EnrollmentShell _shell;
    private readonly ContentControl _host;
    private IEnrollmentEditor? _editor;
    private ProviderId? _provider;
    private long _epoch = -1;
    private ProviderId? _detailsProvider;

    internal AddAccountEditorHost(EnrollmentShell shell, ContentControl host)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(host);
        _shell = shell;
        _host = host;
    }

    internal event EventHandler? InputChanged;

    internal IEnrollmentEditor? ActiveEditor => _editor;

    internal bool HasRequiredFields => _editor?.HasRequiredFields == true;

    internal bool HasConsent => _editor?.HasConsent == true;

    internal void SetVisible(bool visible) =>
        _host.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    internal void SetEnabled(bool enabled) => _host.IsEnabled = enabled;

    internal void FreezeActiveEditor() => _editor?.FreezeForSubmission();

    internal bool Validate(IEnrollmentFeedback feedback) =>
        _editor?.Validate(feedback) == true;

    internal void Unmount()
    {
        if (_editor is { } editor)
        {
            editor.InputChanged -= OnEditorInputChanged;
            editor.Dispose();
            _editor = null;
        }

        _host.Content = null;
        _provider = null;
        _epoch = -1;
    }

    internal void ClearDetails()
    {
        _detailsProvider = null;
        EnrollmentShellPresenter.SetDetails(_shell, null);
    }

    internal bool MountForState(AddAccountFlowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var selectedOption = state.SelectedProviderId is { } selected
            ? state.Availability.FindOption(selected)
            : null;
        if (selectedOption is null)
        {
            Unmount();
            return false;
        }

        var focusWasInEditor = ContainsKeyboardFocus(_host);
        var remounted = false;
        if (_editor is null ||
            _provider != selectedOption.ProviderId ||
            _epoch != state.EditorEpoch)
        {
            Unmount();
            _shell.ClearError();
            _editor = AddAccountEditorFactory.Create(selectedOption.ProviderId);
            if (_editor is { } editor)
            {
                _provider = selectedOption.ProviderId;
                _epoch = state.EditorEpoch;
                editor.InputChanged += OnEditorInputChanged;
                _host.Content = editor.View;
                editor.PrepareForShow();
                remounted = true;
            }
        }

        UpdateDetails(selectedOption);
        return remounted && focusWasInEditor;
    }

    internal void UpdateClaudeDetails(AddAccountFlowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var presentation = state.Availability.FindOption(new ProviderId("claude-code"))?.Presentation ??
            ClaudePresentation();
        UpdateDetails(new AddAccountProviderOption(
            new ProviderId("claude-code"),
            presentation,
            CanSelect: false,
            Reason: string.Empty));
    }

    internal void UpdateClaudeDetails() =>
        UpdateDetails(new AddAccountProviderOption(
            new ProviderId("claude-code"),
            ClaudePresentation(),
            CanSelect: false,
            Reason: string.Empty));

    private static ProviderEnrollmentPresentation ClaudePresentation() =>
        EnrollmentPresentation.Describe(
            new ProviderId("claude-code"),
            "Claude Code",
            "Subscription not verified");

    private void UpdateDetails(AddAccountProviderOption option)
    {
        if (_detailsProvider != option.ProviderId)
        {
            _detailsProvider = option.ProviderId;
            EnrollmentShellPresenter.SetDetails(_shell, option.Presentation);
            EnrollmentShellPresenter.ResetDetails(_shell);
            return;
        }

        EnrollmentShellPresenter.SetDetails(_shell, option.Presentation);
    }

    private void OnEditorInputChanged(object? sender, EventArgs e) =>
        InputChanged?.Invoke(this, EventArgs.Empty);

    private static bool ContainsKeyboardFocus(UIElement container)
    {
        if (Keyboard.FocusedElement is not DependencyObject focused)
        {
            return false;
        }

        var current = focused;
        while (current is not null)
        {
            if (ReferenceEquals(current, container))
            {
                return true;
            }

            current = current is Visual visual
                ? VisualTreeHelper.GetParent(visual)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }
}
