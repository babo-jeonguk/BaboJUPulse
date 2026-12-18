using System.Windows;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

internal enum EnrollmentExit
{
    Cancel,
    Back,
    Confirm,
}

internal interface IEnrollmentDialog
{
    EnrollmentExit Exit { get; }

    void PrepareForShow();
}

/// <summary>
/// Owns the lifetime of one Add account invocation: navigation state, at most one hidden
/// enrollment window per visited provider, and cleanup of every retained window. Draft
/// values remain in their dialog controls, so the OpenCode Go key never leaves the
/// PasswordBox secure boundary.
/// </summary>
internal sealed class AddAccountSession : IDisposable
{
    private readonly Window _owner;
    private readonly AddAccountSessionState _state = new();
    private readonly Dictionary<string, TrackedWindow> _windows = new(StringComparer.Ordinal);
    private bool _disposed;

    internal AddAccountSession(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    internal ProviderId? SelectedProvider => _state.SelectedProvider;

    internal bool IsChoosing => _state.IsChoosing;

    internal void Start()
    {
        ThrowIfDisposed();
        _state.Start();
    }

    internal bool Continue(ProviderId providerId)
    {
        ThrowIfDisposed();
        return _state.Continue(providerId);
    }

    internal bool Back()
    {
        ThrowIfDisposed();
        return _state.Back();
    }

    internal bool Complete()
    {
        ThrowIfDisposed();
        return _state.Complete();
    }

    internal bool Cancel()
    {
        ThrowIfDisposed();
        return _state.Cancel();
    }

    internal T GetOrCreate<T>(ProviderId providerId, Func<T> create)
        where T : Window, IEnrollmentDialog
    {
        ArgumentNullException.ThrowIfNull(create);
        ThrowIfDisposed();
        if (_windows.TryGetValue(providerId.Value, out var existing))
        {
            if (!existing.IsClosed)
            {
                if (existing.Window is T typed)
                {
                    return typed;
                }

                throw new InvalidOperationException(
                    "Only one enrollment dialog type may be retained for a provider.");
            }

            existing.Detach();
            _windows.Remove(providerId.Value);
        }

        var window = create();
        window.Owner = _owner;
        _windows.Add(providerId.Value, new TrackedWindow(window));
        return window;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_state.IsActive)
        {
            _ = _state.Cancel();
        }

        foreach (var tracked in _windows.Values)
        {
            tracked.CloseAndDetach();
        }

        _windows.Clear();
    }

    private void ThrowIfDisposed() =>
        ObjectDisposedException.ThrowIf(_disposed, this);

    private sealed class TrackedWindow
    {
        private readonly Window _window;
        private bool _closed;

        internal TrackedWindow(Window window)
        {
            _window = window;
            _window.Closed += OnClosed;
        }

        internal Window Window => _window;

        internal bool IsClosed => _closed;

        internal void CloseAndDetach()
        {
            if (!_closed && _window.IsLoaded)
            {
                _window.Close();
            }

            Detach();
        }

        internal void Detach() => _window.Closed -= OnClosed;

        private void OnClosed(object? sender, EventArgs e)
        {
            _closed = true;
            _window.Closed -= OnClosed;
        }
    }
}
