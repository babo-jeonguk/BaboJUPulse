using System.Windows;

namespace BaboJUPulse.Tray.Settings;

/// <summary>
/// Owns one Settings turn's modal discard prompt. It attaches the current dialog theme
/// before showing, tracks the active child for focus and shutdown, and releases its lock
/// while ShowDialog is modal.
/// </summary>
internal sealed class SettingsDiscardPromptHost
{
    private readonly Action<Window> _attachDialogTheme;
    private readonly Func<bool> _isStopping;
    private readonly object _gate = new();
    private SettingsDiscardDialog? _activePrompt;

    internal SettingsDiscardPromptHost(
        Action<Window> attachDialogTheme,
        Func<bool> isStopping)
    {
        ArgumentNullException.ThrowIfNull(attachDialogTheme);
        ArgumentNullException.ThrowIfNull(isStopping);
        _attachDialogTheme = attachDialogTheme;
        _isStopping = isStopping;
    }

    internal bool IsStopping => _isStopping();

    internal bool? TryShow(SettingsDialog owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        lock (_gate)
        {
            if (_isStopping() || _activePrompt is not null)
            {
                return null;
            }
        }

        var prompt = new SettingsDiscardDialog
        {
            Owner = owner,
        };
        _attachDialogTheme(prompt);
        lock (_gate)
        {
            if (_isStopping() || _activePrompt is not null)
            {
                return null;
            }

            _activePrompt = prompt;
        }

        try
        {
            return prompt.ShowDialog();
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_activePrompt, prompt))
                {
                    _activePrompt = null;
                }
            }
        }
    }

    internal bool FocusActivePrompt()
    {
        SettingsDiscardDialog? prompt;
        lock (_gate)
        {
            prompt = _activePrompt;
        }

        if (prompt is null || !prompt.IsVisible || prompt.Dispatcher.HasShutdownStarted)
        {
            return false;
        }

        if (prompt.WindowState == WindowState.Minimized)
        {
            prompt.WindowState = WindowState.Normal;
        }

        prompt.Activate();
        _ = prompt.FocusDefaultAction();
        return true;
    }

    internal void DismissWithoutConsent()
    {
        SettingsDiscardDialog? prompt;
        lock (_gate)
        {
            prompt = _activePrompt;
        }

        if (prompt is null)
        {
            return;
        }

        if (!prompt.Dispatcher.CheckAccess())
        {
            _ = prompt.Dispatcher.InvokeAsync(new Action(() => ClosePrompt(prompt)));
            return;
        }

        ClosePrompt(prompt);
    }

    private static void ClosePrompt(SettingsDiscardDialog prompt)
    {
        try
        {
            prompt.Close();
        }
        catch (InvalidOperationException)
        {
        }
    }
}
