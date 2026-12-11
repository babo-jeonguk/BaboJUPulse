using System.Buffers.Binary;
using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Infrastructure.Antigravity;

namespace BaboJUPulse.Antigravity.NativeTests;

public sealed class WindowsAntigravityCliExecutableProbeTests
{
    private const string ExecutablePath = @"C:\Antigravity\antigravity.exe";
    private const string WrongDigest =
        "0000000000000000000000000000000000000000000000000000000000000000";
    private const string ChildName = "BaboJUPulse.Antigravity.TestChild";
    private static readonly WindowsAntigravityCliExecutableProbe.VersionMetadata AbsentVersion =
        new(IsReadable: true, Value: null);

    [Fact]
    public void AbsentVersionResourceWithExactOfficialDigestUsesThePinnedRelease()
    {
        var check = Evaluate(
            WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
            AntigravityCliRejection.None,
            AbsentVersion,
            AntigravityManualCliConfiguration.OfficialExecutableSha256);

        Assert.True(check.IsAccepted);
        Assert.Equal(
            AntigravityManualCliConfiguration.SupportedVersion,
            check.ReleaseVersion);
        Assert.Equal(
            AntigravityManualCliConfiguration.OfficialExecutableSha256,
            check.Sha256);
    }

    [Fact]
    public void AbsentVersionResourceWithAnUnknownDigestIsRejected()
    {
        Assert.Equal(
            AntigravityCliRejection.DigestChanged,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                AntigravityCliRejection.None,
                AbsentVersion,
                WrongDigest).Rejection);
    }

    [Fact]
    public void MatchingVersionResourceWithAnUnknownDigestIsRejected()
    {
        Assert.Equal(
            AntigravityCliRejection.DigestChanged,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                AntigravityCliRejection.None,
                new WindowsAntigravityCliExecutableProbe.VersionMetadata(
                    IsReadable: true,
                    AntigravityManualCliConfiguration.SupportedVersion),
                WrongDigest).Rejection);
    }

    [Fact]
    public void ContradictoryVersionResourceFailsClosedEvenForTheOfficialDigest()
    {
        Assert.Equal(
            AntigravityCliRejection.VersionUnsupported,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                AntigravityCliRejection.None,
                new WindowsAntigravityCliExecutableProbe.VersionMetadata(
                    IsReadable: true,
                    "1.5.24"),
                AntigravityManualCliConfiguration.OfficialExecutableSha256).Rejection);
    }

    [Theory]
    [InlineData(AntigravityCliRejection.SignatureInvalid)]
    [InlineData(AntigravityCliRejection.PublisherUntrusted)]
    [InlineData(AntigravityCliRejection.MetadataUnavailable)]
    public void UntrustedSignatureOrSignerMetadataIsRejectedForTheOfficialDigest(
        AntigravityCliRejection signatureRejection)
    {
        Assert.Equal(
            signatureRejection,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                signatureRejection,
                AbsentVersion,
                AntigravityManualCliConfiguration.OfficialExecutableSha256).Rejection);
    }

    [Fact]
    public void NonAmd64OrUnreadableImageIsRejectedForTheOfficialDigest()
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
                    AntigravityManualCliConfiguration.OfficialExecutableSha256).Rejection);
        }
    }

    [Fact]
    public void UnreadableVersionMetadataIsRejectedForTheOfficialDigest()
    {
        Assert.Equal(
            AntigravityCliRejection.MetadataUnavailable,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                AntigravityCliRejection.None,
                new WindowsAntigravityCliExecutableProbe.VersionMetadata(
                    IsReadable: false,
                    Value: null),
                AntigravityManualCliConfiguration.OfficialExecutableSha256).Rejection);
    }

    [Fact]
    public void UnreadableDigestIsRejected()
    {
        Assert.Equal(
            AntigravityCliRejection.MetadataUnavailable,
            Evaluate(
                WindowsAntigravityCliExecutableProbe.ImageInspection.NativeAmd64,
                AntigravityCliRejection.None,
                AbsentVersion,
                sha256: null).Rejection);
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
