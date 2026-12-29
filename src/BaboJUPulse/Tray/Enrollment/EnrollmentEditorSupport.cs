using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Tray.Enrollment;

internal interface IEnrollmentEditor : IDisposable
{
    ProviderId ProviderId { get; }

    ProviderEnrollmentPresentation Presentation { get; }

    FrameworkElement View { get; }

    bool HasRequiredFields { get; }

    bool HasConsent { get; }

    event EventHandler? InputChanged;

    void PrepareForShow();

    void CancelDiscovery();

    void FreezeForSubmission();

    /// <summary>The values that are entered now.</summary>
    EnrollmentInput Input { get; }

    FrameworkElement ControlOf(EnrollmentInputField field);

    void HandleSubmissionFailure();

    FrameworkElement? FocusInitial();

    /// <summary>The entered key, for a provider that needs one.</summary>
    EnrollmentKeySource? KeySource { get; }
}

/// <summary>
/// Editor-local input listener and explicit detach lifetime. Each mounted editor owns its
/// own field handlers, discovery view, consent box, and sensitive controls; disposal
/// clears values once and cannot observe or mutate a replacement editor.
/// </summary>
internal sealed class EnrollmentEditorSupport : IDisposable
{
    private readonly Action _inputChanged;
    private readonly Action? _clearExtra;
    private readonly CheckBox _consentCheckBox;
    private readonly List<TextBox> _textBoxes = [];
    private readonly List<PasswordBox> _passwordBoxes = [];
    private readonly List<PasswordBox> _consentInvalidatingPasswords = [];
    private EnrollmentDiscoveryView? _discovery;
    private bool _disposed;

    internal EnrollmentEditorSupport(
        Action inputChanged,
        CheckBox consentCheckBox,
        Action? clearExtra = null)
    {
        ArgumentNullException.ThrowIfNull(inputChanged);
        ArgumentNullException.ThrowIfNull(consentCheckBox);
        _inputChanged = inputChanged;
        _consentCheckBox = consentCheckBox;
        _clearExtra = clearExtra;
        _consentCheckBox.Checked += OnConsentChanged;
        _consentCheckBox.Unchecked += OnConsentChanged;
    }

    internal void AttachText(TextBox textBox)
    {
        ArgumentNullException.ThrowIfNull(textBox);
        if (_disposed || _textBoxes.Contains(textBox))
        {
            return;
        }

        _textBoxes.Add(textBox);
        textBox.TextChanged += OnTextChanged;
    }

    internal void AttachPassword(PasswordBox passwordBox, bool invalidatesConsent = false)
    {
        ArgumentNullException.ThrowIfNull(passwordBox);
        if (_disposed || _passwordBoxes.Contains(passwordBox))
        {
            return;
        }

        _passwordBoxes.Add(passwordBox);
        if (invalidatesConsent)
        {
            _consentInvalidatingPasswords.Add(passwordBox);
        }

        passwordBox.PasswordChanged += OnPasswordChanged;
    }

    internal void AttachDiscovery(EnrollmentDiscoveryView discovery)
    {
        ArgumentNullException.ThrowIfNull(discovery);
        if (!_disposed)
        {
            _discovery = discovery;
        }
    }

    internal void PrepareForShow()
    {
        if (!_disposed)
        {
            _discovery?.Activate();
        }
    }

    internal void CancelDiscovery()
    {
        if (!_disposed)
        {
            _discovery?.CancelDiscovery();
        }
    }

    internal void FreezeForSubmission() => CancelDiscovery();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _discovery?.Detach();
        _discovery = null;
        foreach (var textBox in _textBoxes)
        {
            textBox.TextChanged -= OnTextChanged;
            textBox.Text = string.Empty;
        }

        _textBoxes.Clear();
        foreach (var passwordBox in _passwordBoxes)
        {
            passwordBox.PasswordChanged -= OnPasswordChanged;
            passwordBox.Password = string.Empty;
        }

        _passwordBoxes.Clear();
        _consentInvalidatingPasswords.Clear();
        _consentCheckBox.Checked -= OnConsentChanged;
        _consentCheckBox.Unchecked -= OnConsentChanged;
        _consentCheckBox.IsChecked = false;
        _clearExtra?.Invoke();
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) => _inputChanged();

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox passwordBox && _consentInvalidatingPasswords.Contains(passwordBox))
        {
            if (_consentCheckBox.IsChecked == true)
            {
                _consentCheckBox.IsChecked = false;
            }
        }

        _inputChanged();
    }

    private void OnConsentChanged(object sender, RoutedEventArgs e) => _inputChanged();
}
