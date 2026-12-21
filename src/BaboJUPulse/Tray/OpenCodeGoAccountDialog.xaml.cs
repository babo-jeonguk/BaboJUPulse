using System.Windows;
using System.Windows.Controls;

namespace BaboJUPulse.Tray;

public partial class OpenCodeGoAccountDialog : Window, IDisposable
{
    private readonly ContentControl _editorHost;
    private readonly OpenCodeGoEnrollmentEditor _editor;
    private bool _disposed;

    internal OpenCodeGoAccountDialog()
    {
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        SettingsFocusCues.Attach(this);
        _editor = new OpenCodeGoEnrollmentEditor();
        _editorHost = new ContentControl
        {
            Focusable = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        Shell.SetBody(_editorHost);
        _editorHost.Content = _editor.View;
        EnrollmentShellPresenter.SetHeader(Shell,
            "Add OpenCode Go account",
            "Add OpenCode Go account",
            "Close Add OpenCode Go account",
            "EnrollmentIcon.OpenCode");
        Shell.Attach(this, () => _editor.FocusInitial());
        EnrollmentShellPresenter.SetDetails(Shell, _editor.Presentation);
        EnrollmentShellPresenter.ConfigurePrimary(Shell, "Add account", "Add account");
        Shell.CloseRequested += OnCancelRequested;
        Shell.CancelRequested += OnCancelRequested;
        Shell.ConfirmRequested += OnConfirmRequested;
        _editor.InputChanged += OnEditorInputChanged;
        Closed += OnClosed;
        UpdateFooter();
    }

    internal string Alias => _editor.Alias;

    internal bool TryCopyKey(out byte[] key) => _editor.TryCopyKey(out key);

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
        if (!_editor.Validate(Shell))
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
            isRebind: false,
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
