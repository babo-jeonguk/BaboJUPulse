using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Infrastructure.Antigravity;

/// <summary>
/// Inspects an explicitly selected executable without starting it. The gate requires a
/// rooted existing file, a native AMD64 PE32+ image, a valid Authenticode signature whose
/// signer is Google and chains to a trusted root, and a readable SHA-256 digest. The
/// supported release version comes from the compiled-in digest mapping after those checks.
/// An absent Win32 version resource is allowed for the pinned target; a present
/// contradictory version resource fails closed. Any unavailable metadata fails closed.
/// </summary>
internal sealed class WindowsAntigravityCliExecutableProbe : IAntigravityCliExecutableProbe
{
    private const ushort Amd64Machine = 0x8664;
    private const ushort Pe32PlusMagic = 0x20B;

    internal enum ImageInspection
    {
        NativeAmd64,
        NotNative,
        WrongArchitecture,
        Unavailable,
    }

    internal readonly record struct VersionMetadata(bool IsReadable, string? Value);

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

        var image = InspectImage(canonicalPath);
        var version = ReadVersionMetadata(canonicalPath);
        var signatureRejection = WindowsAuthenticode.HasTrustedGoogleSigner(
            canonicalPath,
            out var rejection)
            ? AntigravityCliRejection.None
            : rejection;
        var digest = TryComputeSha256(canonicalPath);

        return Evaluate(canonicalPath, image, signatureRejection, version, digest);
    }

    internal static AntigravityCliExecutableCheck Evaluate(
        string canonicalPath,
        ImageInspection image,
        AntigravityCliRejection signatureRejection,
        VersionMetadata version,
        string? sha256)
    {
        if (image == ImageInspection.Unavailable)
        {
            return AntigravityCliExecutableCheck.Rejected(
                AntigravityCliRejection.MetadataUnavailable);
        }

        if (image != ImageInspection.NativeAmd64)
        {
            return AntigravityCliExecutableCheck.Rejected(
                image == ImageInspection.WrongArchitecture
                    ? AntigravityCliRejection.WrongArchitecture
                    : AntigravityCliRejection.NotNative);
        }

        if (signatureRejection != AntigravityCliRejection.None)
        {
            return AntigravityCliExecutableCheck.Rejected(signatureRejection);
        }

        if (!version.IsReadable || sha256 is null)
        {
            return AntigravityCliExecutableCheck.Rejected(
                AntigravityCliRejection.MetadataUnavailable);
        }

        if (!AntigravityManualCliConfiguration.TryResolveSupportedVersion(
                sha256,
                out var releaseVersion))
        {
            return AntigravityCliExecutableCheck.Rejected(
                AntigravityCliRejection.DigestChanged);
        }

        if (version.Value is { } embeddedVersion &&
            !string.Equals(embeddedVersion, releaseVersion, StringComparison.Ordinal))
        {
            return AntigravityCliExecutableCheck.Rejected(
                AntigravityCliRejection.VersionUnsupported);
        }

        return new AntigravityCliExecutableCheck(
            AntigravityCliRejection.None,
            canonicalPath,
            releaseVersion,
            sha256);
    }

    private static ImageInspection InspectImage(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 0x40 || reader.ReadUInt16() != 0x5A4D)
            {
                return ImageInspection.NotNative;
            }

            stream.Position = 0x3C;
            var peOffset = reader.ReadInt32();
            if (peOffset < 0x40 || peOffset > stream.Length - 24)
            {
                return ImageInspection.NotNative;
            }

            stream.Position = peOffset;
            if (reader.ReadUInt32() != 0x00004550)
            {
                return ImageInspection.NotNative;
            }

            var machine = reader.ReadUInt16();
            stream.Position = peOffset + 24;
            var magic = reader.ReadUInt16();
            return machine == Amd64Machine && magic == Pe32PlusMagic
                ? ImageInspection.NativeAmd64
                : ImageInspection.WrongArchitecture;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return ImageInspection.Unavailable;
        }
    }

    private static VersionMetadata ReadVersionMetadata(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var value = info.FileVersion ?? info.ProductVersion;
            if (string.IsNullOrWhiteSpace(value))
            {
                return new VersionMetadata(true, null);
            }

            var parts = value.Trim().Split('.');
            return new VersionMetadata(
                true,
                parts.Length >= 3
                    ? string.Join('.', parts.Take(3))
                    : value.Trim());
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return new VersionMetadata(false, null);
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
