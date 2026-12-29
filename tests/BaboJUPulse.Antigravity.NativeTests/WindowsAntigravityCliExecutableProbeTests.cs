using System.Buffers.Binary;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Tray.AccountComposition.Antigravity;

namespace BaboJUPulse.Antigravity.NativeTests;

public sealed class WindowsAntigravityCliExecutableProbeTests
{
    private const string ExecutablePath = @"C:\Antigravity\antigravity.exe";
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
                observedVersion));

        Assert.True(check.IsAccepted);
        Assert.Equal(observedVersion, check.ObservedVersion);
    }

    [Fact]
    public void UnreadableVersionMetadataDoesNotBlockATrustedNativeImage()
    {
        var check = Evaluate(
            WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
            AntigravityCliRejection.None,
            new WindowsAntigravityCliExecutableProbe.VersionMetadata(
                IsReadable: false,
                Value: "9.9.9"));

        Assert.True(check.IsAccepted);
        Assert.Null(check.ObservedVersion);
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
                AbsentVersion).Rejection);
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
                    AbsentVersion).Rejection);
        }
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
        WindowsAntigravityCliExecutableProbe.VersionMetadata version) =>
        WindowsAntigravityCliExecutableProbe.Evaluate(
            ExecutablePath,
            image,
            signatureRejection,
            version);
}
