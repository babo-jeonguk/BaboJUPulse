using System.IO;
using System.Runtime.InteropServices;
using BaboJUPulse.Core.Presentation.Enrollment.Discovery;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Tray.Enrollment.Discovery;

/// <summary>
/// Reads a local directory's physical identity from Windows directory-handle FileIdInfo
/// metadata: the 64-bit volume serial number plus the full 128-bit file ID (two 64-bit
/// values). It opens the directory without reading contents or following reparse points,
/// validates the directory/reparse attributes on the same handle, and fails closed when
/// FileIdInfo metadata is unavailable without falling back to a 64-bit index.
/// </summary>
internal static class WindowsDirectoryIdentity
{
    private const uint FileReadAttributes = 0x80;
    private const uint ShareReadWriteDelete = 0x7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint DirectoryAttribute = 0x10;
    private const uint ReparsePointAttribute = 0x400;
    private const int FileIdInfoClass = 18;

    internal static bool TryGetDirectoryIdentity(
        string path,
        out EnrollmentDiscoveryDirectoryIdentity identity)
    {
        identity = default;
        using var handle = CreateFile(
            path,
            FileReadAttributes,
            ShareReadWriteDelete,
            IntPtr.Zero,
            OpenExisting,
            BackupSemantics | OpenReparsePoint,
            IntPtr.Zero);
        if (handle.IsInvalid ||
            !GetFileInformationByHandle(handle, out var information) ||
            (information.FileAttributes & DirectoryAttribute) == 0 ||
            (information.FileAttributes & ReparsePointAttribute) != 0 ||
            !GetFileInformationByHandleEx(
                handle,
                FileIdInfoClass,
                out var fileIdInformation,
                (uint)Marshal.SizeOf<FileIdInfo>()))
        {
            return false;
        }

        identity = new EnrollmentDiscoveryDirectoryIdentity(
            fileIdInformation.VolumeSerialNumber,
            fileIdInformation.FileId.Low,
            fileIdInformation.FileId.High);
        return true;
    }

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
        EntryPoint = "GetFileInformationByHandle",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle file,
        out ByHandleFileInformation information);

    [DllImport(
        "kernel32.dll",
        EntryPoint = "GetFileInformationByHandleEx",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle file,
        int fileInformationClass,
        out FileIdInfo information,
        uint bufferSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileId
    {
        public ulong Low;
        public ulong High;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInfo
    {
        public ulong VolumeSerialNumber;
        public FileId FileId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public FileTime CreationTime;
        public FileTime LastAccessTime;
        public FileTime LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }
}
