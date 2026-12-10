using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Infrastructure.Antigravity;

/// <summary>
/// Inspects an explicitly selected executable without starting it. The gate requires a
/// rooted existing file, a native AMD64 PE32+ image, an embedded 1.5.27 file version, a
/// valid Authenticode signature whose signer is Google and chains to a trusted root, and
/// a readable SHA-256 digest. Any unavailable or ambiguous metadata fails closed.
/// </summary>
internal sealed class WindowsAntigravityCliExecutableProbe : IAntigravityCliExecutableProbe
{
    private const ushort Amd64Machine = 0x8664;
    private const ushort Pe32PlusMagic = 0x20B;

    public AntigravityCliExecutableCheck Inspect(string executablePath)
    {
        if (!OperatingSystem.IsWindows() ||
            string.IsNullOrWhiteSpace(executablePath) ||
            !Path.IsPathRooted(executablePath) ||
            AntigravityManualCliConfiguration.IsRejectedExtension(executablePath))
        {
            return AntigravityCliExecutableCheck.Rejected(AntigravityCliRejection.PathInvalid);
        }

        string canonicalPath;
        try
        {
            canonicalPath = new FileInfo(Path.GetFullPath(executablePath)).FullName;
            if (!File.Exists(canonicalPath))
            {
                return AntigravityCliExecutableCheck.Rejected(AntigravityCliRejection.PathInvalid);
            }
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return AntigravityCliExecutableCheck.Rejected(AntigravityCliRejection.PathInvalid);
        }

        if (!IsNativeAmd64Image(canonicalPath, out var rejection))
        {
            return AntigravityCliExecutableCheck.Rejected(rejection);
        }

        var version = ReadFileVersion(canonicalPath);
        if (version is null ||
            !string.Equals(
                version,
                AntigravityManualCliConfiguration.SupportedVersion,
                StringComparison.Ordinal))
        {
            return AntigravityCliExecutableCheck.Rejected(AntigravityCliRejection.VersionUnsupported);
        }

        if (!WindowsAuthenticode.HasTrustedGoogleSigner(canonicalPath, out rejection))
        {
            return AntigravityCliExecutableCheck.Rejected(rejection);
        }

        var digest = TryComputeSha256(canonicalPath);
        if (digest is null)
        {
            return AntigravityCliExecutableCheck.Rejected(
                AntigravityCliRejection.MetadataUnavailable);
        }

        return string.Equals(
            digest,
            AntigravityManualCliConfiguration.OfficialExecutableSha256,
            StringComparison.OrdinalIgnoreCase)
            ? new AntigravityCliExecutableCheck(
                AntigravityCliRejection.None,
                canonicalPath,
                version,
                digest)
            : AntigravityCliExecutableCheck.Rejected(AntigravityCliRejection.DigestChanged);
    }

    private static bool IsNativeAmd64Image(
        string path,
        out AntigravityCliRejection rejection)
    {
        rejection = AntigravityCliRejection.MetadataUnavailable;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 0x40 || reader.ReadUInt16() != 0x5A4D)
            {
                rejection = AntigravityCliRejection.NotNative;
                return false;
            }

            stream.Position = 0x3C;
            var peOffset = reader.ReadInt32();
            if (peOffset < 0x40 || peOffset > stream.Length - 24)
            {
                rejection = AntigravityCliRejection.NotNative;
                return false;
            }

            stream.Position = peOffset;
            if (reader.ReadUInt32() != 0x00004550)
            {
                rejection = AntigravityCliRejection.NotNative;
                return false;
            }

            var machine = reader.ReadUInt16();
            stream.Position = peOffset + 24;
            var magic = reader.ReadUInt16();
            if (machine != Amd64Machine || magic != Pe32PlusMagic)
            {
                rejection = AntigravityCliRejection.WrongArchitecture;
                return false;
            }

            rejection = AntigravityCliRejection.None;
            return true;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            rejection = AntigravityCliRejection.MetadataUnavailable;
            return false;
        }
    }

    private static string? ReadFileVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var value = info.FileVersion ?? info.ProductVersion;
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var parts = value.Trim().Split('.');
            return parts.Length >= 3
                ? string.Join('.', parts.Take(3))
                : value.Trim();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? TryComputeSha256(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
