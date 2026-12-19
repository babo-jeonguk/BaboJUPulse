using System.Buffers.Binary;
using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Infrastructure.Antigravity;

namespace BaboJUPulse.Antigravity.NativeTests;

public sealed class WindowsAntigravityCliExecutableProbeTests
{
    private const string ExecutablePath = @"C:\Antigravity\antigravity.exe";
    private const string Digest =
        "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string ChildName = "BaboJUPulse.Antigravity.TestChild";
    private static readonly WindowsAntigravityCliExecutableProbe.VersionMetadata AbsentVersion =
        new(IsReadable: true, Value: null);

    [Theory]
    [InlineData(null)]
    [InlineData("1.5.24")]
    [InlineData("9.9.9-custom")]
    public void TrustedNativeImageAcceptsUnknownAbsentOrAnyVersionMetadata(string? observedVersion)
    {
        var check = Evaluate(
            WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
            AntigravityCliRejection.None,
            new WindowsAntigravityCliExecutableProbe.VersionMetadata(
                IsReadable: true,
                observedVersion),
            Digest);

        Assert.True(check.IsAccepted);
        Assert.Equal(observedVersion, check.ObservedVersion);
        Assert.Equal(Digest, check.Sha256);
    }

    [Fact]
    public void UnreadableVersionMetadataDoesNotBlockATrustedNativeImage()
    {
        var check = Evaluate(
            WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
            AntigravityCliRejection.None,
            new WindowsAntigravityCliExecutableProbe.VersionMetadata(
                IsReadable: false,
                Value: "9.9.9"),
            Digest);

        Assert.True(check.IsAccepted);
        Assert.Null(check.ObservedVersion);
    }

    [Fact]
    public void ArbitraryFileDigestIsAcceptedForTheSelectionWithoutReleaseCatalog()
    {
        var check = Evaluate(
            WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
            AntigravityCliRejection.None,
            AbsentVersion,
            Digest);

        Assert.True(check.IsAccepted);
        Assert.Equal(Digest, check.Sha256);
    }

    [Theory]
    [InlineData(AntigravityCliRejection.SignatureInvalid)]
    [InlineData(AntigravityCliRejection.PublisherUntrusted)]
    [InlineData(AntigravityCliRejection.MetadataUnavailable)]
    public void UntrustedSignatureOrSignerMetadataIsRejected(
        AntigravityCliRejection signatureRejection)
    {
        Assert.Equal(
            signatureRejection,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                signatureRejection,
                AbsentVersion,
                Digest).Rejection);
    }

    [Fact]
    public void NonAmd64OrUnreadableImageIsRejected()
    {
        var cases = new[]
        {
            (
                Image: WindowsAntigravityCliExecutableProbe.ImageInspection.NotNative,
                Expected: AntigravityCliRejection.NotNative),
            (
                Image: WindowsAntigravityCliExecutableProbe.ImageInspection.WrongArchitecture,
                Expected: AntigravityCliRejection.WrongArchitecture),
            (
                Image: WindowsAntigravityCliExecutableProbe.ImageInspection.Unavailable,
                Expected: AntigravityCliRejection.MetadataUnavailable),
        };

        foreach (var (image, expected) in cases)
        {
            Assert.Equal(
                expected,
                Evaluate(
                    image,
                    AntigravityCliRejection.None,
                    AbsentVersion,
                    Digest).Rejection);
        }
    }

    [Fact]
    public void UnreadableOrMalformedDigestIsRejected()
    {
        Assert.Equal(
            AntigravityCliRejection.MetadataUnavailable,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                AntigravityCliRejection.None,
                AbsentVersion,
                sha256: null).Rejection);
        Assert.Equal(
            AntigravityCliRejection.MetadataUnavailable,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                AntigravityCliRejection.None,
                AbsentVersion,
                sha256: "not-a-digest").Rejection);
    }

    [Fact]
    public void RealProbeRejectsAnAmd64ImageRelabeledAsAnotherArchitecture()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var candidate = Path.Combine(
            Path.GetTempPath(),
            "bju-antigravity-wrong-arch-" + Guid.NewGuid().ToString("N") + ".exe");
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, ChildName + ".exe"),
            candidate);
        try
        {
            var image = File.ReadAllBytes(candidate);
            var peOffset = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(0x3C));
            BinaryPrimitives.WriteUInt16LittleEndian(
                image.AsSpan(peOffset + 4),
                0xAA64);

            File.WriteAllBytes(candidate, image);

            Assert.Equal(
                AntigravityCliRejection.WrongArchitecture,
                new WindowsAntigravityCliExecutableProbe().Inspect(candidate).Rejection);
        }
        finally
        {
            File.Delete(candidate);
        }
    }

    private static AntigravityCliExecutableCheck Evaluate(
        WindowsAntigravityCliExecutableProbe.ImageInspection image,
        AntigravityCliRejection signatureRejection,
        WindowsAntigravityCliExecutableProbe.VersionMetadata version,
        string? sha256) =>
        WindowsAntigravityCliExecutableProbe.Evaluate(
            ExecutablePath,
            image,
            signatureRejection,
            version,
            sha256);
}
