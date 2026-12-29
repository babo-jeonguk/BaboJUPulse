using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Enrollment;

public partial class OpenCodeGoAccountDialog : Window, IDisposable
{
    private readonly ContentControl _editorHost;
    private readonly OpenCodeGoEnrollmentEditor _editor;
    private KeyReplacementSubmission? _confirmedSubmission;
    private bool _confirmedAccepted;
    private bool _disposed;

    internal OpenCodeGoAccountDialog()
    {
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        DialogFocusCues.Attach(this);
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

    internal KeyReplacementSubmission? TakeConfirmedSubmission()
    {
        var submission = _confirmedSubmission;
        _confirmedSubmission = null;
        return submission;
    }

    internal void DiscardConfirmedSubmission()
    {
        _confirmedSubmission?.Dispose();
        _confirmedSubmission = null;
    }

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
        var request = _editor.Input.CreateRequest();
        if (!_editor.TryCopyKey(out var key))
        {
            Shell.ShowError(
                OpenCodeGoEnrollmentInput.MissingKeyMessage,
                _editor.KeyPasswordBoxAccess);
            UpdateFooter();
            return;
        }

        _confirmedSubmission?.Dispose();
        _confirmedSubmission = new KeyReplacementSubmission(request, key);
        _confirmedAccepted = true;
        try
        {
            DialogResult = true;
        }
        catch (InvalidOperationException)
        {
            _confirmedAccepted = false;
            DiscardConfirmedSubmission();
            throw;
        }
    }

    private void OnCancelRequested(object? sender, EventArgs e)
    {
        DiscardConfirmedSubmission();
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
        if (!_confirmedAccepted && _confirmedSubmission is not null)
        {
            _confirmedSubmission.Dispose();
            _confirmedSubmission = null;
        }

        _editor.Dispose();
    }
}
