using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class StartupRegistrationCommandTests
{
    [Fact]
    public void CreatesExactQuotedCommandForTheAbsoluteAppHost()
    {
        var result = StartupRegistrationCommand.Create(@"C:\Apps\BaboJUPulse\BaboJUPulse.exe");

        Assert.True(result.IsValid);
        var command = Assert.IsType<StartupRegistrationCommand>(result.Command);
        Assert.Equal(@"C:\Apps\BaboJUPulse\BaboJUPulse.exe", command.ExecutablePath);
        Assert.Equal("\"C:\\Apps\\BaboJUPulse\\BaboJUPulse.exe\"", command.CommandLine);
        Assert.Null(result.Failure);
    }

    [Fact]
    public void KeepsSpacesAndUnicodeVerbatimInsideTheQuotes()
    {
        var path = @"C:\Program Files\BaboJUPulse 日本語\BaboJUPulse.exe";

        var result = StartupRegistrationCommand.Create(path);

        Assert.True(result.IsValid);
        var command = Assert.IsType<StartupRegistrationCommand>(result.Command);
        Assert.Equal($"\"{path}\"", command.CommandLine);
    }

    [Fact]
    public void AcceptsTheDocumentedMaximumCommandLineLength()
    {
        var path = CreatePathOfLength(StartupRegistrationCommand.MaximumCommandLineLength - 2);

        var result = StartupRegistrationCommand.Create(path);

        Assert.True(result.IsValid);
        var command = Assert.IsType<StartupRegistrationCommand>(result.Command);
        Assert.Equal(StartupRegistrationCommand.MaximumCommandLineLength, command.CommandLine.Length);
    }

    [Fact]
    public void RejectsOneCharacterOverTheDocumentedMaximumWithoutTruncating()
    {
        var path = CreatePathOfLength(StartupRegistrationCommand.MaximumCommandLineLength - 1);

        var result = StartupRegistrationCommand.Create(path);

        Assert.False(result.IsValid);
        Assert.Equal(StartupRegistrationCommandFailure.TooLong, result.Failure);
        Assert.Null(result.Command);
    }

    [Theory]
    [InlineData(null, StartupRegistrationCommandFailure.MissingExecutable)]
    [InlineData("", StartupRegistrationCommandFailure.MissingExecutable)]
    [InlineData("   ", StartupRegistrationCommandFailure.MissingExecutable)]
    [InlineData(@"BaboJUPulse.exe", StartupRegistrationCommandFailure.NotAbsolute)]
    [InlineData(@".\BaboJUPulse.exe", StartupRegistrationCommandFailure.NotAbsolute)]
    [InlineData(@"C:\Apps\BaboJUPulse\dotnet.exe", StartupRegistrationCommandFailure.UnsupportedExecutable)]
    [InlineData(@"C:\Apps\BaboJUPulse\BaboJUPulse.dll", StartupRegistrationCommandFailure.UnsupportedExecutable)]
    [InlineData(@"C:\Apps\BaboJUPulse\BaboJUPulse.exe" + " ", StartupRegistrationCommandFailure.NotCanonical)]
    [InlineData(@"C:\Apps\BaboJUPulse\BaboJUPulse.exe.", StartupRegistrationCommandFailure.NotCanonical)]
    [InlineData(@"C:\Apps\BaboJUPulse\BaboJUPulse.exe\..\BaboJUPulse.exe", StartupRegistrationCommandFailure.NotCanonical)]
    [InlineData(@"C:\Apps\BaboJUPulse\\BaboJUPulse.exe", StartupRegistrationCommandFailure.NotCanonical)]
    [InlineData(@"C:\Apps\BaboJUPulse\.\BaboJUPulse.exe", StartupRegistrationCommandFailure.NotCanonical)]
    [InlineData(@"C:\Apps\BaboJUPulse\BaboJUPulse.exe\", StartupRegistrationCommandFailure.NotCanonical)]
    [InlineData(@"C:\Apps \BaboJUPulse.exe", StartupRegistrationCommandFailure.NotCanonical)]
    [InlineData("C:\\Apps\\BaboJUPulse\\Babo\"JUPulse.exe", StartupRegistrationCommandFailure.InvalidCharacters)]
    [InlineData(@"C:\Apps\BaboJUPulse|.exe", StartupRegistrationCommandFailure.InvalidCharacters)]
    [InlineData(@"C:\Apps\BaboJUPulse<.exe", StartupRegistrationCommandFailure.InvalidCharacters)]
    [InlineData(@"C:\Apps\BaboJUPulse.exe:stream", StartupRegistrationCommandFailure.InvalidCharacters)]
    [InlineData(@"\\?\C:\Apps\BaboJUPulse.exe", StartupRegistrationCommandFailure.UnsupportedPathForm)]
    [InlineData(@"\\.\C:\Apps\BaboJUPulse.exe", StartupRegistrationCommandFailure.UnsupportedPathForm)]
    [InlineData(@"\\server\share\BaboJUPulse.exe", StartupRegistrationCommandFailure.UnsupportedPathForm)]
    [InlineData(@"C:/Apps/BaboJUPulse.exe", StartupRegistrationCommandFailure.UnsupportedPathForm)]
    [InlineData(@"C:Apps\BaboJUPulse.exe", StartupRegistrationCommandFailure.UnsupportedPathForm)]
    [InlineData(@"C:\CON\BaboJUPulse.exe", StartupRegistrationCommandFailure.UnsupportedPathForm)]
    [InlineData(@"C:\Apps\NUL.txt\BaboJUPulse.exe", StartupRegistrationCommandFailure.UnsupportedPathForm)]
    public void RejectsMissingUnsupportedAmbiguousOrUnsafeTargets(
        string? path,
        StartupRegistrationCommandFailure expectedFailure)
    {
        var result = StartupRegistrationCommand.Create(path);

        Assert.False(result.IsValid);
        Assert.Equal(expectedFailure, result.Failure);
        Assert.Null(result.Command);
    }

    [Fact]
    public void MalformedPathFormsAreNeverRecognizedAsAppOwned()
    {
        Assert.False(StartupRegistrationCommand.TryParseOwned(
            "\"\\\\?\\C:\\Apps\\BaboJUPulse.exe\"", out _));
        Assert.False(StartupRegistrationCommand.TryParseOwned(
            "\"C:\\CON\\BaboJUPulse.exe\"", out _));
        Assert.False(StartupRegistrationCommand.TryParseOwned(
            "\"C:\\Apps\\BaboJUPulse.exe:stream\"", out _));
        Assert.False(StartupRegistrationCommand.TryParseOwned(
            "\"C:\\Apps\\BaboJUPulse.exe.\"", out _));
        Assert.False(StartupRegistrationCommand.TryParseOwned(
            "\"C:\\Apps\\BaboJUPulse.exe\\\\\"", out _));
    }

    [Fact]
    public void RecognizesOnlyAnExactQuotedAppOwnedCommand()
    {
        var current = Assert.IsType<StartupRegistrationCommand>(
            StartupRegistrationCommand.Create(@"C:\Apps\BaboJUPulse\BaboJUPulse.exe").Command);

        Assert.True(StartupRegistrationCommand.TryParseOwned(current.CommandLine, out var parsed));
        Assert.Equal(current, parsed);
        Assert.False(StartupRegistrationCommand.TryParseOwned(current.ExecutablePath, out _));
        Assert.False(StartupRegistrationCommand.TryParseOwned($"\"{current.ExecutablePath}\" --background", out _));
        Assert.True(StartupRegistrationCommand.TryParseOwned("\"C:\\Apps\\Other\\BaboJUPulse.exe\"", out var stale));
        Assert.Equal(@"C:\Apps\Other\BaboJUPulse.exe", stale?.ExecutablePath);
        Assert.False(StartupRegistrationCommand.TryParseOwned("\"C:\\Apps\\Other\\Other.exe\"", out _));
        Assert.False(StartupRegistrationCommand.TryParseOwned(null, out _));
    }

    private static string CreatePathOfLength(int totalLength)
    {
        const string prefix = @"C:\";
        const string suffix = @"\BaboJUPulse.exe";
        return prefix + new string('a', totalLength - prefix.Length - suffix.Length) + suffix;
    }
}
