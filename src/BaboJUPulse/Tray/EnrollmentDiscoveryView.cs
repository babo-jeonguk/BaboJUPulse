using System.IO;
using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas.Discovery;
using BaboJUPulse.Infrastructure.Discovery;

namespace BaboJUPulse.Tray;

/// <summary>
/// WPF wiring for one enrollment target field. It forwards async read-only discovery
/// through the portable <see cref="EnrollmentDiscoveryField"/>, keeps Browse and manual
/// edits available, never overwrites late edits, and clears consent when a target change
/// invalidates the approved path. Activation, cancellation, and detach are explicit so a
/// retired editor cannot publish late results or clear another editor's consent.
/// </summary>
internal sealed class EnrollmentDiscoveryView
{
    private readonly EnrollmentDiscoveryTarget _target;
    private readonly TextBox _targetTextBox;
    private readonly FrameworkElement _candidatePanel;
    private readonly ComboBox _candidateComboBox;
    private readonly CheckBox _consentCheckBox;
    private readonly EnrollmentDiscoveryField _field = new();
    private readonly IEnrollmentDiscoverySource? _source;
    private TextBox? _consentFieldTextBox;
    private EnrollmentConsentChangeTracker? _consentFieldTracker;
    private CancellationTokenSource? _pending;
    private Task _running = Task.CompletedTask;
    private bool _synchronizing;
    private bool _detached;

    internal static EnrollmentDiscoveryView ForCodex(
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        bool enableDiscovery) =>
        new(
            EnrollmentDiscoveryTarget.CodexExecutable,
            targetTextBox,
            candidatePanel,
            candidateComboBox,
            consentCheckBox,
            enableDiscovery ? new WindowsEnrollmentDiscoverySource() : null);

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

    internal EnrollmentDiscoveryView(
        EnrollmentDiscoveryTarget target,
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        IEnrollmentDiscoverySource? source)
    {
        ArgumentNullException.ThrowIfNull(targetTextBox);
        ArgumentNullException.ThrowIfNull(candidatePanel);
        ArgumentNullException.ThrowIfNull(candidateComboBox);
        ArgumentNullException.ThrowIfNull(consentCheckBox);

        _target = target;
        _source = source;
        _targetTextBox = targetTextBox;
        _candidatePanel = candidatePanel;
        _candidateComboBox = candidateComboBox;
        _consentCheckBox = consentCheckBox;
        _targetTextBox.TextChanged += OnTargetTextChanged;
        _candidateComboBox.SelectionChanged += OnCandidateSelectionChanged;
        UpdateCandidateChoices();
    }

    internal Task Running => _running;

    internal void Activate()
    {
        if (_detached)
        {
            return;
        }

        UpdateCandidateChoices();
        if (_source is not { } source)
        {
            return;
        }

        if (_pending is not null)
        {
            CancelDiscovery();
        }

        if (!_field.CanStartDiscovery)
        {
            return;
        }

        var generation = _field.BeginDiscovery();
        if (generation == 0)
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        _pending = cancellation;
        _running = RunDiscoveryAsync(generation, source, cancellation);
    }

    internal void CancelDiscovery()
    {
        _field.CancelDiscovery();
        var pending = _pending;
        if (pending is null)
        {
            return;
        }

        try
        {
            pending.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    internal void TrackOptionalConsentField(TextBox textBox)
    {
        ArgumentNullException.ThrowIfNull(textBox);
        if (_detached)
        {
            return;
        }

        if (_consentFieldTextBox is { } previous)
        {
            previous.TextChanged -= OnConsentFieldTextChanged;
        }

        _consentFieldTextBox = textBox;
        _consentFieldTracker = new EnrollmentConsentChangeTracker(textBox.Text);
        textBox.TextChanged += OnConsentFieldTextChanged;
    }

    internal void SetTargetFromBrowse(string? path)
    {
        if (_detached)
        {
            return;
        }

        var changed = _field.SetTargetFromBrowse(path);
        SetTargetText(_field.Text);
        UpdateCandidateChoices();
        if (changed)
        {
            InvalidateConsent();
        }
    }

    internal void OnCandidateSelected()
    {
        if (_detached || _synchronizing || _candidateComboBox.SelectedItem is not string candidate)
        {
            return;
        }

        var update = _field.ChooseCandidate(candidate);
        if (update.Kind != EnrollmentDiscoveryUpdateKind.ChoiceApplied)
        {
            return;
        }

        SetTargetText(_field.Text);
        UpdateCandidateChoices();
        if (update.TargetChanged)
        {
            InvalidateConsent();
        }
    }

    internal void Detach()
    {
        if (_detached)
        {
            return;
        }

        _detached = true;
        CancelDiscovery();
        _targetTextBox.TextChanged -= OnTargetTextChanged;
        _candidateComboBox.SelectionChanged -= OnCandidateSelectionChanged;
        if (_consentFieldTextBox is { } consentField)
        {
            consentField.TextChanged -= OnConsentFieldTextChanged;
            _consentFieldTextBox = null;
        }

        _consentFieldTracker = null;
        _candidateComboBox.Items.Clear();
        _candidateComboBox.SelectedIndex = -1;
        _candidatePanel.Visibility = Visibility.Collapsed;
    }

    private async Task RunDiscoveryAsync(
        int generation,
        IEnrollmentDiscoverySource source,
        CancellationTokenSource cancellation)
    {
        try
        {
            var result = await EnrollmentPathDiscovery.DiscoverAsync(
                _target,
                source,
                cancellation.Token).ConfigureAwait(true);
            if (cancellation.IsCancellationRequested || _detached)
            {
                return;
            }

            ApplyResult(generation, result);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or
                InvalidOperationException or ArgumentException or NotSupportedException)
        {
            if (!_detached && !cancellation.IsCancellationRequested)
            {
                ApplyResult(
                    generation,
                    EnrollmentDiscoveryResult.Incomplete(Array.Empty<string>()));
            }
        }
        finally
        {
            if (ReferenceEquals(_pending, cancellation))
            {
                _pending = null;
            }

            cancellation.Dispose();
        }
    }

    private void ApplyResult(int generation, EnrollmentDiscoveryResult result)
    {
        if (_detached)
        {
            return;
        }

        var update = _field.ApplyDiscovery(generation, result);
        if (update.Kind == EnrollmentDiscoveryUpdateKind.Prefilled)
        {
            SetTargetText(_field.Text);
            if (update.TargetChanged)
            {
                InvalidateConsent();
            }
        }

        UpdateCandidateChoices();
    }

    private void OnTargetTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_detached || _synchronizing)
        {
            return;
        }

        var changed = _field.NoteUserEdit(_targetTextBox.Text);
        if (_field.HasChoices || _candidatePanel.Visibility == Visibility.Visible)
        {
            UpdateCandidateChoices();
        }

        if (changed)
        {
            InvalidateConsent();
        }
    }

    private void OnCandidateSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        OnCandidateSelected();

    private void OnConsentFieldTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_detached ||
            _consentFieldTextBox is not { } textBox ||
            _consentFieldTracker is not { } tracker)
        {
            return;
        }

        if (tracker.Observe(textBox.Text))
        {
            InvalidateConsent();
        }
    }

    private void UpdateCandidateChoices()
    {
        _synchronizing = true;
        try
        {
            _candidateComboBox.Items.Clear();
            _candidateComboBox.SelectedIndex = -1;
            if (_field.HasChoices)
            {
                foreach (var choice in _field.Choices)
                {
                    _ = _candidateComboBox.Items.Add(choice);
                }

                _candidatePanel.Visibility = Visibility.Visible;
            }
            else
            {
                _candidatePanel.Visibility = Visibility.Collapsed;
            }
        }
        finally
        {
            _synchronizing = false;
        }
    }

    private void SetTargetText(string text)
    {
        _synchronizing = true;
        try
        {
            _targetTextBox.Text = text;
        }
        finally
        {
            _synchronizing = false;
        }
    }

    private void InvalidateConsent()
    {
        if (!_detached && _consentCheckBox.IsChecked == true)
        {
            _consentCheckBox.IsChecked = false;
        }
    }
}
