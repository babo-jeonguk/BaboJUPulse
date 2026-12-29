using BaboJUPulse.SharedPlatform;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Tray;

/// <summary>Only for a handle from <c>ExtractIconEx</c>.</summary>
internal sealed class IconHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public IconHandle(IntPtr handle)
        : base(ownsHandle: true)
    {
        SetHandle(handle);
    }

    protected override bool ReleaseHandle() => NativeMethods.DestroyIcon(handle);
}
