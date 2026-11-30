using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace BaboJUPulse.Infrastructure;

/// <summary>
/// Owns namespaced Windows Credential Manager generic entries used for per-account
/// binding keys. Entries are local-machine persistent for the current Windows user,
/// not roaming. The store never scans unrelated credential targets.
/// </summary>
internal static class WindowsCredentialStore
{
    internal const string TargetNamespace = "BaboJUPulse/Codex/";
    private const int MaximumSecretBytes = 4096;

    internal static string CreateTargetName(Guid accountId, Guid keyId) =>
        string.Create(CultureInfo.InvariantCulture, $"{TargetNamespace}{accountId:D}/{keyId:D}");

    internal static void Write(string targetName, ReadOnlySpan<byte> secret)
    {
        ValidateTarget(targetName);
        if (secret.IsEmpty || secret.Length > MaximumSecretBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(secret), "The credential blob length is outside the supported range.");
        }

        var unmanaged = Marshal.AllocHGlobal(secret.Length);
        try
        {
            var managed = secret.ToArray();
            try
            {
                Marshal.Copy(managed, 0, unmanaged, managed.Length);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(managed);
            }

            var credential = new CredentialNativeMethods.NativeCredentialWrite
            {
                Type = CredentialNativeMethods.CredentialTypeGeneric,
                TargetName = targetName,
                Comment = "BaboJUPulse account binding key",
                CredentialBlobSize = (uint)secret.Length,
                CredentialBlob = unmanaged,
                Persist = CredentialNativeMethods.CredentialPersistLocalMachine,
                UserName = "BaboJUPulse",
            };

            if (!CredentialNativeMethods.CredWrite(ref credential, CredentialNativeMethods.CredentialNoFlags))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "The account binding key could not be written to Windows Credential Manager.");
            }
        }
        finally
        {
            if (secret.Length > 0)
            {
                Marshal.Copy(new byte[secret.Length], 0, unmanaged, secret.Length);
            }

            Marshal.FreeHGlobal(unmanaged);
        }
    }

    internal static byte[]? Read(string targetName)
    {
        ValidateTarget(targetName);
        if (!CredentialNativeMethods.CredRead(
            targetName,
            CredentialNativeMethods.CredentialTypeGeneric,
            CredentialNativeMethods.CredentialNoFlags,
            out var buffer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == CredentialNativeMethods.ErrorNotFound)
            {
                return null;
            }

            throw new Win32Exception(
                error,
                "The account binding key could not be read from Windows Credential Manager.");
        }

        try
        {
            var credential = Marshal.PtrToStructure<CredentialNativeMethods.NativeCredentialRead>(buffer);
            if (credential.Type != CredentialNativeMethods.CredentialTypeGeneric ||
                credential.CredentialBlobSize == 0 ||
                credential.CredentialBlobSize > MaximumSecretBytes ||
                credential.CredentialBlob == IntPtr.Zero)
            {
                return null;
            }

            var secret = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, secret, 0, secret.Length);
            return secret;
        }
        finally
        {
            CredentialNativeMethods.CredFree(buffer);
        }
    }

    internal static bool Delete(string targetName)
    {
        ValidateTarget(targetName);
        if (CredentialNativeMethods.CredDelete(
            targetName,
            CredentialNativeMethods.CredentialTypeGeneric,
            CredentialNativeMethods.CredentialNoFlags))
        {
            return true;
        }

        var error = Marshal.GetLastWin32Error();
        if (error == CredentialNativeMethods.ErrorNotFound)
        {
            return true;
        }

        throw new Win32Exception(
            error,
            "The account binding key could not be deleted from Windows Credential Manager.");
    }

    private static void ValidateTarget(string targetName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetName);
        if (!targetName.StartsWith(TargetNamespace, StringComparison.Ordinal))
        {
            throw new ArgumentException("The credential target is outside the BaboJUPulse namespace.", nameof(targetName));
        }
    }
}
