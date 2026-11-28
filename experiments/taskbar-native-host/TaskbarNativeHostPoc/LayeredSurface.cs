using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace BaboJUPulse.TaskbarNativeHostPoc;

/// <summary>
/// An opaque per-pixel layered surface updated with UpdateLayeredWindow.
/// Ordinary child painting is composited below the Windows 11 taskbar's XAML
/// content in the tested session; a layered surface updated with this API is
/// composited above it, which is also how the TrafficMonitor control draws.
/// </summary>
internal sealed class LayeredSurface : IDisposable
{
    private readonly int _width;
    private readonly int _height;
    private readonly nint _memoryDeviceContext;
    private readonly nint _bitmap;
    private readonly nint _previousBitmap;
    private nint _bits;
    private int _cpuPercent;
    private int _ramPercent;
    private bool _isDisposed;

    public LayeredSurface(int width, int height)
    {
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);

        var bitmapInfo = new NativeMethods.BitmapInfo
        {
            Header = new NativeMethods.BitmapInfoHeader
            {
                Size = (uint)Marshal.SizeOf<NativeMethods.BitmapInfoHeader>(),
                Width = _width,
                Height = -_height,
                Planes = 1,
                BitCount = 32,
                Compression = 0,
                SizeImage = (uint)(_width * _height * 4),
            },
        };

        var screenDeviceContext = NativeMethods.GetDC(0);
        try
        {
            _bitmap = NativeMethods.CreateDIBSection(
                screenDeviceContext,
                ref bitmapInfo,
                0,
                out _bits,
                0,
                0);
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(0, screenDeviceContext);
        }

        if (_bitmap == 0)
        {
            throw new InvalidOperationException("Could not create the layered DIB section.");
        }

        _memoryDeviceContext = NativeMethods.CreateCompatibleDC(0);
        if (_memoryDeviceContext == 0)
        {
            NativeMethods.DeleteObject(_bitmap);
            throw new InvalidOperationException("Could not create the layered memory DC.");
        }

        _previousBitmap = NativeMethods.SelectObject(_memoryDeviceContext, _bitmap);
    }

    public int Width => _width;

    public int Height => _height;

    public void SetMetrics(int cpuPercent, int ramPercent)
    {
        _cpuPercent = cpuPercent;
        _ramPercent = ramPercent;
    }

    public void RenderNative(uint dpi)
    {
        using (var graphics = Graphics.FromHdc(_memoryDeviceContext))
        {
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            graphics.Clear(Color.FromArgb(18, 24, 38));

            var pixelSize = Math.Max(1f, 11f * dpi / 96f);
            using var font = new Font("Segoe UI", pixelSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(Color.White);
            var text = FormattableString.Invariant(
                $"SYNTH  CPU {_cpuPercent}%  RAM {_ramPercent}%");
            var size = graphics.MeasureString(text, font);
            graphics.DrawString(
                text,
                font,
                brush,
                (_width - size.Width) / 2f,
                (_height - size.Height) / 2f);
        }
    }



    public void WritePixels(byte[] pixels, int stride)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, _width * 4);

        Marshal.Copy(pixels, 0, _bits, Math.Min(pixels.Length, _height * stride));
    }

    public bool Update(nint window)
    {
        if (_isDisposed || window == 0)
        {
            return false;
        }

        var sourcePoint = new NativeMethods.NativePoint();
        var blend = new NativeMethods.BlendFunction();

        return NativeMethods.UpdateLayeredWindow(
            window,
            0,
            0,
            0,
            _memoryDeviceContext,
            ref sourcePoint,
            NativeMethods.LayeredColorKey,
            ref blend,
            NativeMethods.UlwColorKey);
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        if (_previousBitmap != 0)
        {
            NativeMethods.SelectObject(_memoryDeviceContext, _previousBitmap);
        }

        if (_bitmap != 0)
        {
            NativeMethods.DeleteObject(_bitmap);
        }

        if (_memoryDeviceContext != 0)
        {
            NativeMethods.DeleteDC(_memoryDeviceContext);
        }

        _bits = 0;
        GC.SuppressFinalize(this);
    }
}
