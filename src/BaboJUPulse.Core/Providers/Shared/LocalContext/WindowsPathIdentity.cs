using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Core.Providers.Shared.LocalContext;

/// <summary>
/// Resolves an existing Windows directory through an OS handle. The final normalized path
/// includes the volume GUID and long component names, so drive substitution, junctions,
/// symbolic links, and short-name aliases that the managed path API cannot canonicalize
/// either resolve to the same physical directory or fail closed.
/// </summary>
internal static class WindowsPathIdentity
{
    private const uint FileReadAttributes = 0x80;
    private const uint ShareReadWriteDelete = 0x7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint VolumeNameGuid = 0x1;

    internal static string ResolveExistingDirectory(string path)
    {
        using var handle = CreateFile(
            path,
            FileReadAttributes,
            ShareReadWriteDelete,
            IntPtr.Zero,
            OpenExisting,
            BackupSemantics,
            IntPtr.Zero);
        if (handle.IsInvalid)
        {
            throw new IOException(
                "The local context directory could not be opened for identity resolution.",
                CreateWin32Exception());
        }

        return ReadFinalPath(handle);
    }

    private static string ReadFinalPath(SafeFileHandle handle)
    {
        var buffer = new char[32768];
        var written = GetFinalPathName(
            handle,
            buffer,
            (uint)buffer.Length,
            VolumeNameGuid);
        if (written == 0)
        {
            throw new IOException(
                "The local context directory identity could not be read.",
                CreateWin32Exception());
        }

        if (written > buffer.Length)
        {
            throw new IOException("The local context directory path is too long.");
        }

        if (written == buffer.Length)
        {
            throw new IOException("The local context directory path could not be terminated.");
        }

        return new string(buffer, 0, (int)written);
    }

    private static Win32Exception CreateWin32Exception() =>
        new(Marshal.GetLastWin32Error());

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport(
        "kernel32.dll",
        EntryPoint = "GetFinalPathNameByHandleW",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    private static extern uint GetFinalPathName(
        SafeFileHandle file,
        [Out] char[] path,
        uint pathLength,
        uint flags);
}
