using System.Windows;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

internal interface IEnrollmentDialog
{
    EnrollmentExit Exit { get; }

    void PrepareForShow();
}

/// <summary>
/// Thin WPF wrapper for one retained enrollment dialog. The coordinator owns the draft
/// cache and calls Show and Cleanup once per lifecycle phase; the dialog controls remain
/// the draft storage, and WPF modal/PasswordBox behavior stays in the dialog itself.
/// </summary>
internal sealed class WpfEnrollmentDraft : IAddAccountEnrollmentDraft
{
    private readonly Window _window;
    private readonly IEnrollmentDialog _dialog;
    private bool _closed;
    private bool _cleaned;

    internal WpfEnrollmentDraft(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window is not IEnrollmentDialog dialog)
        {
            throw new ArgumentException("The enrollment window must implement IEnrollmentDialog.", nameof(window));
        }

        _window = window;
        _dialog = dialog;
        _window.Closed += OnClosed;
    }

    internal Window Window => _window;

    public EnrollmentExit Show()
    {
        _dialog.PrepareForShow();
        var accepted = _window.ShowDialog() == true;
        if (accepted)
        {
            return EnrollmentExit.Confirm;
        }

        return _dialog.Exit == EnrollmentExit.Back
            ? EnrollmentExit.Back
            : EnrollmentExit.Cancel;
    }

    public void Cleanup()
    {
        if (_cleaned)
        {
            return;
        }

        _cleaned = true;
        if (!_closed && _window.IsLoaded)
        {
            _window.Close();
        }

        _window.Closed -= OnClosed;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _window.Closed -= OnClosed;
    }
}
