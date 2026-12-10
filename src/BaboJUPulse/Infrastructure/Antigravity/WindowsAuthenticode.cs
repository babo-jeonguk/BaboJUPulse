using System.Runtime.InteropServices;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Infrastructure.Antigravity;

/// <summary>
/// Verifies an embedded Authenticode signature with WinVerifyTrust and reads the signer
/// subject from the signed PKCS#7 message. It never loads or executes the image.
/// </summary>
internal static class WindowsAuthenticode
{
    private const uint QueryObjectFile = 1;
    private const uint QueryContentPkcs7SignedEmbedded = 1 << 10;
    private const uint QueryFormatBinary = 2;
    private const uint CertificateCountParameter = 8;
    private const uint CertificateParameter = 12;
    private const uint SimpleDisplayName = 4;

    internal static bool HasTrustedGoogleSigner(
        string path,
        out AntigravityCliRejection rejection)
    {
        rejection = AntigravityCliRejection.SignatureInvalid;
        if (VerifySignature(path) is not 0)
        {
            return false;
        }

        var subject = TryReadSignerSubject(path);
        if (subject is null)
        {
            rejection = AntigravityCliRejection.MetadataUnavailable;
            return false;
        }

        if (!subject.Contains("Google", StringComparison.OrdinalIgnoreCase))
        {
            rejection = AntigravityCliRejection.PublisherUntrusted;
            return false;
        }

        rejection = AntigravityCliRejection.None;
        return true;
    }

    private static int VerifySignature(string path)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        var file = new WinTrustFileInfo
        {
            Size = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
            FilePath = path,
            FileHandle = IntPtr.Zero,
            KnownSubject = IntPtr.Zero,
        };
        var data = new WinTrustData
        {
            Size = (uint)Marshal.SizeOf<WinTrustData>(),
            UiChoice = 2,
            RevocationChecks = 0,
            UnionChoice = 1,
            File = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>()),
            StateAction = 0,
            ProviderFlags = 0x10,
        };

        try
        {
            Marshal.StructureToPtr(file, data.File, fDeleteOld: false);
            return WinVerifyTrust(IntPtr.Zero, ref action, ref data);
        }
        finally
        {
            Marshal.DestroyStructure<WinTrustFileInfo>(data.File);
            Marshal.FreeHGlobal(data.File);
        }
    }

    private static string? TryReadSignerSubject(string path)
    {
        if (!CryptQueryObject(
                QueryObjectFile,
                path,
                QueryContentPkcs7SignedEmbedded,
                QueryFormatBinary,
                0,
                out _,
                out _,
                out _,
                out var store,
                out var message,
                IntPtr.Zero))
        {
            return null;
        }

        try
        {
            return ReadSubject(store, message);
        }
        finally
        {
            if (message != IntPtr.Zero)
            {
                _ = CryptMsgClose(message);
            }

            if (store != IntPtr.Zero)
            {
                _ = CertCloseStore(store, 0);
            }
        }
    }

    private static string? ReadSubject(IntPtr store, IntPtr message)
    {
        _ = store;
        uint size = sizeof(uint);
        var countBuffer = Marshal.AllocHGlobal(sizeof(uint));
        try
        {
            if (!CryptMsgGetParam(
                    message,
                    CertificateCountParameter,
                    0,
                    countBuffer,
                    ref size))
            {
                return null;
            }

            var count = (uint)Marshal.ReadInt32(countBuffer);
            for (uint index = 0; index < count; index++)
            {
                var subject = ReadCertificateSubject(message, index);
                if (subject is not null)
                {
                    return subject;
                }
            }

            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(countBuffer);
        }
    }

    private static string? ReadCertificateSubject(IntPtr message, uint index)
    {
        var size = (uint)IntPtr.Size;
        var contextBuffer = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            if (!CryptMsgGetParam(
                    message,
                    CertificateParameter,
                    index,
                    contextBuffer,
                    ref size))
            {
                return null;
            }

            var certificate = Marshal.ReadIntPtr(contextBuffer);
            if (certificate == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var length = CertGetNameString(
                    certificate,
                    SimpleDisplayName,
                    0,
                    IntPtr.Zero,
                    null,
                    0);
                if (length <= 1)
                {
                    return null;
                }

                var name = new char[length];
                var written = CertGetNameString(
                    certificate,
                    SimpleDisplayName,
                    0,
                    IntPtr.Zero,
                    name,
                    length);
                return written <= 1 ? null : new string(name, 0, (int)written - 1);
            }
            finally
            {
                _ = CertFreeCertificateContext(certificate);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(contextBuffer);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        internal uint Size;
        [MarshalAs(UnmanagedType.LPWStr)]
        internal string FilePath;
        internal IntPtr FileHandle;
        internal IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        internal uint Size;
        internal IntPtr PolicyCallbackData;
        internal IntPtr SipClientData;
        internal uint UiChoice;
        internal uint RevocationChecks;
        internal uint UnionChoice;
        internal IntPtr File;
        internal uint StateAction;
        internal IntPtr StateData;
        internal IntPtr UrlReference;
        internal uint ProviderFlags;
        internal uint UiContext;
        internal IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll", EntryPoint = "WinVerifyTrust", ExactSpelling = true, SetLastError = true)]
    private static extern int WinVerifyTrust(
        IntPtr window,
        ref Guid action,
        ref WinTrustData data);

    [DllImport("crypt32.dll", EntryPoint = "CryptQueryObject", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptQueryObject(
        uint objectType,
        string objectValue,
        uint expectedContentTypeFlags,
        uint expectedFormatTypeFlags,
        uint flags,
        out uint messageAndCertificateEncodingType,
        out uint contentType,
        out uint formatType,
        out IntPtr certificateStore,
        out IntPtr message,
        IntPtr context);

    [DllImport("crypt32.dll", EntryPoint = "CryptMsgGetParam", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptMsgGetParam(
        IntPtr message,
        uint parameterType,
        uint index,
        IntPtr output,
        ref uint outputSize);

    [DllImport("crypt32.dll", EntryPoint = "CertGetNameStringW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint CertGetNameString(
        IntPtr certificate,
        uint nameType,
        uint flags,
        IntPtr typeParameter,
        [Out] char[]? name,
        uint nameLength);

    [DllImport("crypt32.dll", EntryPoint = "CertFreeCertificateContext", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CertFreeCertificateContext(IntPtr certificate);

    [DllImport("crypt32.dll", EntryPoint = "CertCloseStore", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CertCloseStore(IntPtr store, uint flags);

    [DllImport("crypt32.dll", EntryPoint = "CryptMsgClose", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptMsgClose(IntPtr message);
}
