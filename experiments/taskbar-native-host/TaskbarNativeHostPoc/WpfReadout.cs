using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace BaboJUPulse.TaskbarNativeHostPoc;

/// <summary>
/// Hosts WPF content in an HwndSource child of the experimental native host.
/// The native host owns the taskbar parenting contract; this class only
/// supplies the visual and keeps it sized to the host's client area.
/// </summary>
internal sealed class WpfReadout : IDisposable
{
    private readonly PocLog _log;
    private HwndSource? _source;
    private TextBlock? _text;
    private bool _isDisposed;

    public WpfReadout(nint host, int width, int height, PocLog log)
    {
        _log = log;
        _source = new HwndSource(CreateParameters(host, width, height));
        _source.AddHook(OnWpfMessage);
        _text = CreateTextBlock();
        _source.RootVisual = CreateRootVisual(_text);

        _log.Write(
            $"wpf:create hwnd=0x{_source.Handle.ToInt64():X} host=0x{host.ToInt64():X} "
            + $"size={width}x{height} dpi={NativeMethods.GetDpiForWindow(_source.Handle)}");
    }

    public nint Handle => _source?.Handle ?? 0;

    private static HwndSourceParameters CreateParameters(nint host, int width, int height) =>
        new("BaboJUPulse Taskbar Native Host PoC WPF content")
        {
            ParentWindow = host,
            WindowStyle = (int)(NativeMethods.WsChild
                | NativeMethods.WsVisible
                | NativeMethods.WsClipSiblings),
            ExtendedWindowStyle = (int)NativeMethods.WsExNoActivate,
            Width = Math.Max(1, width),
            Height = Math.Max(1, height),
            PositionX = 0,
            PositionY = 0,
        };

    private static TextBlock CreateTextBlock() =>
        new()
        {
            Text = "SYNTH  CPU --%  RAM --%",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            IsHitTestVisible = false,
        };

    private static Border CreateRootVisual(TextBlock text) =>
        new()
        {
            Background = new SolidColorBrush(Color.FromRgb(18, 24, 38)),
            Padding = new Thickness(6, 0, 6, 0),
            Child = text,
        };

    private nint OnWpfMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == NativeMethods.WmMouseActivate)
        {
            handled = true;
            return NativeMethods.MaNoActivate;
        }

        return 0;
    }

    public void Update(int cpuPercent, int ramPercent)
    {
        if (_text is not null)
        {
            _text.Text = FormattableString.Invariant(
                $"SYNTH  CPU {cpuPercent}%  RAM {ramPercent}%");
        }
    }

    public void Resize(int width, int height)
    {
        if (_source is not null)
        {
            _ = NativeMethods.SetWindowPos(
                _source.Handle,
                0,
                0,
                0,
                Math.Max(1, width),
                Math.Max(1, height),
                NativeMethods.SwpNoActivate
                    | NativeMethods.SwpNoZOrder
                    | NativeMethods.SwpNoOwnerZOrder);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        if (_source is not null)
        {
            try
            {
                _source.RemoveHook(OnWpfMessage);
                _source.RootVisual = null;
                _source.Dispose();
            }
            catch (ObjectDisposedException exception)
            {
                _log.Write(
                    $"wpf:dispose-failed type={exception.GetType().Name} message={exception.Message}");
            }
            catch (InvalidOperationException exception)
            {
                _log.Write(
                    $"wpf:dispose-failed type={exception.GetType().Name} message={exception.Message}");
            }

            _source = null;
        }

        _text = null;
        _log.Write("wpf:dispose");
        GC.SuppressFinalize(this);
    }
}
