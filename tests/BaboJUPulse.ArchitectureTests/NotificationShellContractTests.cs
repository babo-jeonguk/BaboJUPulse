using BaboJUPulse.Core.SharedDomain.Notifications;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// A source-contract regression test for the Windows shell submission adapter. The WPF
/// application assembly cannot run in the portable test process, so this verifies the
/// documented NOTIFYICONDATAW flag values, the composition that reaches submission, and
/// the native info-buffer limits. It is not proof of Windows display or quiet-time
/// behavior; those remain a Windows runtime gate.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class NotificationShellContractTests
{
    [Fact]
    public void TimeSensitiveSubmissionsUseImmediateOnlyAndQuietTimeFlags()
    {
        var native = Compact(TrackedFiles.ReadText("src/BaboJUPulse/SharedPlatform/NativeMethods.cs"));
        Assert.Contains(
            "internalconstuintNotifyIconFlagInfo=0x00000010;",
            native,
            StringComparison.Ordinal);
        Assert.Contains(
            "internalconstuintNotifyIconFlagRealtime=0x00000040;",
            native,
            StringComparison.Ordinal);
        Assert.Contains(
            "internalconstuintNotifyIconInfoFlagRespectQuietTime=0x00000080;",
            native,
            StringComparison.Ordinal);

        var host = Compact(TrackedFiles.ReadText("src/BaboJUPulse/Tray/TrayIconHost.cs"));
        Assert.Contains(
            "CreateData(NativeMethods.NotifyIconFlagInfo|NativeMethods.NotifyIconFlagRealtime)",
            host,
            StringComparison.Ordinal);
        Assert.Contains(
            "data.InfoFlags=(message.Severity==NotificationSeverity.Warning"
                + "?NativeMethods.NotifyIconInfoFlagWarning"
                + ":NativeMethods.NotifyIconInfoFlagInfo)"
                + "|NativeMethods.NotifyIconInfoFlagRespectQuietTime;",
            host,
            StringComparison.Ordinal);
    }

    [Fact]
    public void NativeInfoBuffersFitTheBoundedMessageContract()
    {
        var native = Compact(TrackedFiles.ReadText("src/BaboJUPulse/SharedPlatform/NativeMethods.cs"));
        Assert.Contains("publicfixedcharInfo[256];", native, StringComparison.Ordinal);
        Assert.Contains("publicfixedcharInfoTitle[64];", native, StringComparison.Ordinal);
        Assert.Equal(255, NotificationMessage.MaximumBodyLength);
        Assert.Equal(63, NotificationMessage.MaximumTitleLength);

        var host = Compact(TrackedFiles.ReadText("src/BaboJUPulse/Tray/TrayIconHost.cs"));
        Assert.Contains(
            "WriteText(data.InfoTitle,NotificationMessage.MaximumTitleLength+1,message.Title);",
            host,
            StringComparison.Ordinal);
        Assert.Contains(
            "WriteText(data.Info,NotificationMessage.MaximumBodyLength+1,message.Body);",
            host,
            StringComparison.Ordinal);
    }

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}
