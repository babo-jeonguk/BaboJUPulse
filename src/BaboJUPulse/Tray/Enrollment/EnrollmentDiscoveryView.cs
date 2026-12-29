using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Presentation.Enrollment.Discovery;
using BaboJUPulse.Tray.Enrollment.Discovery;

namespace BaboJUPulse.Tray.Enrollment;

/// <summary>
/// WPF adapter for one <see cref="EnrollmentDiscoveryField"/>. It forwards control input to
/// the field and shows each change on the target box, the candidate list, and the consent
/// box. The field decides what may still be published; the view only binds controls and
/// releases them when the editor retires.
/// </summary>
internal sealed class EnrollmentDiscoveryView
{
    private readonly TextBox _targetTextBox;
    private readonly FrameworkElement _candidatePanel;
    private readonly ComboBox _candidateComboBox;
    private readonly CheckBox _consentCheckBox;
    private readonly TextBox? _codexHomeTextBox;
    private readonly EnrollmentDiscoveryField _field;
    private IReadOnlyList<string> _shownChoices = Array.Empty<string>();
    private bool _rendering;
    private bool _detached;

    internal static EnrollmentDiscoveryView ForCodex(
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        TextBox? codexHomeTextBox,
        bool enableDiscovery) =>
        new(
            EnrollmentDiscoveryTarget.CodexExecutable,
            targetTextBox,
            candidatePanel,
            candidateComboBox,
            consentCheckBox,
            enableDiscovery ? new WindowsEnrollmentDiscoverySource() : null,
            codexHomeTextBox);

    internal static EnrollmentDiscoveryView ForClaudeCode(
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        bool enableDiscovery) =>
        new(
            EnrollmentDiscoveryTarget.ClaudeCodeConfigDirectory,
            targetTextBox,
            candidatePanel,
            candidateComboBox,
            consentCheckBox,
            enableDiscovery ? new WindowsEnrollmentDiscoverySource() : null);

    internal static EnrollmentDiscoveryView ForAntigravity(
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        bool enableDiscovery) =>
        new(
            EnrollmentDiscoveryTarget.AntigravityExecutable,
            targetTextBox,
            candidatePanel,
            candidateComboBox,
            consentCheckBox,
            enableDiscovery ? new WindowsEnrollmentDiscoverySource() : null);

    private EnrollmentDiscoveryView(
        EnrollmentDiscoveryTarget target,
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        IEnrollmentDiscoverySource? source,
        TextBox? codexHomeTextBox = null)
    {
        ArgumentNullException.ThrowIfNull(targetTextBox);
        ArgumentNullException.ThrowIfNull(candidatePanel);
        ArgumentNullException.ThrowIfNull(candidateComboBox);
        ArgumentNullException.ThrowIfNull(consentCheckBox);

        _targetTextBox = targetTextBox;
        _candidatePanel = candidatePanel;
        _candidateComboBox = candidateComboBox;
        _consentCheckBox = consentCheckBox;
        _codexHomeTextBox = codexHomeTextBox;
        _field = new EnrollmentDiscoveryField(
            target,
            source,
            Render,
            targetTextBox.Text,
            codexHomeTextBox?.Text);
        ShowChoices(_shownChoices);
        _targetTextBox.TextChanged += OnTargetTextChanged;
        _candidateComboBox.SelectionChanged += OnCandidateSelectionChanged;
        if (_codexHomeTextBox is not null)
        {
            _codexHomeTextBox.TextChanged += OnCodexHomeTextChanged;
        }
    }

    /// <summary>
    /// Starts the lookup without waiting. Expected failures leave manual entry available; an
    /// unexpected one is recorded without its message, which could contain a local path.
    /// </summary>
    internal void Activate() =>
        _ = _field.ActivateAsync().ContinueWith(
            static completed => Trace.TraceWarning(
                "BaboJUPulse could not finish an enrollment path lookup (" +
                completed.Exception?.InnerException?.GetType().Name +
                ")."),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

    internal void CancelDiscovery() => _field.Cancel();

    internal void SetTargetFromBrowse(string? path) => _field.Browse(path);

    internal void Detach()
    {
        if (_detached)
        {
            return;
        }

        _detached = true;
        _field.Detach();
        _targetTextBox.TextChanged -= OnTargetTextChanged;
        _candidateComboBox.SelectionChanged -= OnCandidateSelectionChanged;
        if (_codexHomeTextBox is not null)
        {
            _codexHomeTextBox.TextChanged -= OnCodexHomeTextChanged;
        }

        ShowChoices(Array.Empty<string>());
    }

    private void OnTargetTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_rendering)
        {
            _field.Edit(_targetTextBox.Text);
        }
    }

    private void OnCandidateSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_rendering)
        {
            _field.Choose(_candidateComboBox.SelectedItem as string);
        }
    }

    private void OnCodexHomeTextChanged(object sender, TextChangedEventArgs e) =>
        _field.EditCodexHome(_codexHomeTextBox?.Text);

    private void Render(EnrollmentDiscoveryChange change)
    {
        _rendering = true;
        try
        {
            if (!string.Equals(_targetTextBox.Text, change.Text, StringComparison.Ordinal))
            {
                _targetTextBox.Text = change.Text;
            }

            if (!_detached && !ReferenceEquals(_shownChoices, change.Choices))
            {
                ShowChoices(change.Choices);
            }
        }
        finally
        {
            _rendering = false;
        }

        if (change.InvalidateConsent && !_detached && _consentCheckBox.IsChecked == true)
        {
            _consentCheckBox.IsChecked = false;
        }
    }

    private void ShowChoices(IReadOnlyList<string> choices)
    {
        _shownChoices = choices;
        _candidateComboBox.Items.Clear();
        _candidateComboBox.SelectedIndex = -1;
        foreach (var choice in choices)
        {
            _ = _candidateComboBox.Items.Add(choice);
        }

        _candidatePanel.Visibility = choices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
