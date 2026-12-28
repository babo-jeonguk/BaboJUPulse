using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Enrollment;

public partial class CodexAccountDialog : Window, IDisposable
{
    private readonly ContentControl _editorHost;
    private readonly CodexEnrollmentEditor _editor;
    private bool _disposed;

    internal CodexAccountDialog()
    {
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        DialogFocusCues.Attach(this);
        _editor = new CodexEnrollmentEditor(isRebind: true);
        _editorHost = new ContentControl
        {
            Focusable = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        Shell.SetBody(_editorHost);
        _editorHost.Content = _editor.View;
        EnrollmentShellPresenter.SetHeader(Shell,
            "Rebind Codex account",
            "Rebind Codex account",
            "Close Rebind Codex account",
            "EnrollmentIcon.Codex");
        Shell.Attach(this, () => _editor.FocusInitial());
        EnrollmentShellPresenter.SetDetails(Shell, _editor.Presentation);
        EnrollmentShellPresenter.ConfigurePrimary(Shell, "Rebind", "Rebind account");
        Shell.CloseRequested += OnCancelRequested;
        Shell.CancelRequested += OnCancelRequested;
        Shell.ConfirmRequested += OnConfirmRequested;
        _editor.InputChanged += OnEditorInputChanged;
        Closed += OnClosed;
        UpdateFooter();
    }

    internal void Prefill(string executablePath, string? codexHome, string alias) =>
        _editor.Prefill(executablePath, codexHome, alias);

    internal void PrepareForShow()
    {
        Shell.ClearError();
        _editor.PrepareForShow();
        UpdateFooter();
    }

    private void OnEditorInputChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        Shell.ClearError();
        UpdateFooter();
    }

    private void OnConfirmRequested(object? sender, EventArgs e)
    {
        Shell.ClearError();
        if (!EnrollmentDialogInput.Validate(_editor, Shell))
        {
            UpdateFooter();
            return;
        }

        Shell.ClearError();
        DialogResult = true;
    }

    private void OnCancelRequested(object? sender, EventArgs e)
    {
        _editor.CancelDiscovery();
        if (IsVisible)
        {
            DialogResult = false;
        }
        else
        {
            Close();
        }
    }

    private void UpdateFooter() =>
        EnrollmentShellPresenter.ApplyReadiness(
            Shell,
            Shell.HasError,
            _editor.HasRequiredFields,
            _editor.HasConsent,
            isRebind: true,
            canSubmit: true);

    private void OnClosed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed || !disposing)
        {
            return;
        }

        _disposed = true;
        Closed -= OnClosed;
        _editor.InputChanged -= OnEditorInputChanged;
        _editor.Dispose();
    }
}
