using BaboJUPulse.SharedPlatform;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns one HICON returned by <c>ExtractIconEx</c> and destroys it on release.
/// </summary>
internal sealed class IconHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public IconHandle(IntPtr handle)
        : base(ownsHandle: true)
    {
        SetHandle(handle);
    }

    protected override bool ReleaseHandle() => NativeMethods.DestroyIcon(handle);
}
