using System.Text;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSettingsInspectorTests : IDisposable
{
    private const string Generation = "11111111-1111-4111-8111-111111111111";
    private const string Context = "22222222-2222-4222-8222-222222222222";
    private const int MaximumBytes = 256 * 1024;
    private const string ExpectedPlain =
        "C:/App/helpers/claude-code/BaboJUPulse.ClaudeCode.StatusLine.exe " +
        "--capture 11111111-1111-4111-8111-111111111111 " +
        "--context 22222222-2222-4222-8222-222222222222";
    private const string ExpectedPowerShell =
        "powershell -NoProfile -Command \"& 'C:/My Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' " +
        "--capture " + Generation + " --context " + Context + "\"";

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("babojupulse-settings-");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void MissingFileInAnExistingFolderIsNoFile()
    {
        Assert.Equal(ClaudeCodeSettingsState.NoFile, Inspect());
        Assert.Equal(
            ClaudeCodeSettingsState.Unreadable,
            ClaudeCodeSettingsInspector.Inspect(
                Path.Combine(_directory.FullName, "missing", "settings.json"),
                ExpectedPlain));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n\t")]
    [InlineData("\uFEFF")]
    [InlineData("\uFEFF  \n")]
    public void EmptyOrWhitespaceOnlyFileIsNoFile(string content)
    {
        File.WriteAllBytes(SettingsPath, Encoding.UTF8.GetBytes(content));

        Assert.Equal(ClaudeCodeSettingsState.NoFile, Inspect());
    }

    [Theory]
    [InlineData("{}", ClaudeCodeSettingsState.EmptyObject)]
    [InlineData("{ }", ClaudeCodeSettingsState.EmptyObject)]
    [InlineData("{\r\n\r\n}", ClaudeCodeSettingsState.EmptyObject)]
    [InlineData("{\"theme\":\"dark\"}", ClaudeCodeSettingsState.NoStatusLine)]
    [InlineData("{\"theme\":\"dark\",\"theme\":\"light\"}", ClaudeCodeSettingsState.NoStatusLine)]
    [InlineData("{\"other\":{\"statusLine\":{\"type\":\"command\",\"command\":\"C:/App/helpers/claude-code/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"}}}", ClaudeCodeSettingsState.NoStatusLine)]
    [InlineData("[]", ClaudeCodeSettingsState.Invalid)]
    [InlineData("\"text\"", ClaudeCodeSettingsState.Invalid)]
    [InlineData("42", ClaudeCodeSettingsState.Invalid)]
    [InlineData("null", ClaudeCodeSettingsState.Invalid)]
    public void RootShapeDecidesEmptyNoStatusLineOrInvalid(string content, ClaudeCodeSettingsState expected)
    {
        WriteText(content);

        Assert.Equal(expected, Inspect());
    }

    [Theory]
    [InlineData("{/*comment*/\"theme\":\"dark\"}", ClaudeCodeSettingsState.Invalid)]
    [InlineData("{\"theme\":\"dark\",}", ClaudeCodeSettingsState.Invalid)]
    [InlineData("{\"theme\":\"dark\"} trailing", ClaudeCodeSettingsState.Invalid)]
    [InlineData("{\"theme\":\"dark\"}{\"other\":1}", ClaudeCodeSettingsState.Invalid)]
    [InlineData("{\"theme\":\"dark\",,}", ClaudeCodeSettingsState.Invalid)]
    [InlineData("{\"theme\":\"\\uD800\"}", ClaudeCodeSettingsState.Invalid)]
    [InlineData("{\"theme\":\"dark\"", ClaudeCodeSettingsState.Invalid)]
    public void StrictJsonRejectsCommentsTrailingDataAndMalformedEscapes(string content, ClaudeCodeSettingsState expected)
    {
        WriteText(content);

        Assert.Equal(expected, Inspect());
    }

    [Fact]
    public void InvalidUtf8AndUtf16AreInvalid()
    {
        File.WriteAllBytes(SettingsPath, [0x7B, 0x22, 0x78, 0x22, 0x3A, 0x31, 0xFF, 0x7D]);
        Assert.Equal(ClaudeCodeSettingsState.Invalid, Inspect());

        File.WriteAllBytes(SettingsPath, Encoding.Unicode.GetBytes("{\"theme\":\"dark\"}"));
        Assert.Equal(ClaudeCodeSettingsState.Invalid, Inspect());

        File.WriteAllBytes(SettingsPath, Encoding.BigEndianUnicode.GetBytes("{\"theme\":\"dark\"}"));
        Assert.Equal(ClaudeCodeSettingsState.Invalid, Inspect());
    }

    [Fact]
    public void OneUtf8BomIsAccepted()
    {
        var bytes = Encoding.UTF8.GetBytes(CurrentDocument);
        byte[] withBom = [0xEF, 0xBB, 0xBF, .. bytes];
        File.WriteAllBytes(SettingsPath, withBom);

        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, Inspect());
    }

    [Fact]
    public void TwoBomsAreInvalid()
    {
        var bytes = Encoding.UTF8.GetBytes(CurrentDocument);
        byte[] withTwoBoms = [0xEF, 0xBB, 0xBF, 0xEF, 0xBB, 0xBF, .. bytes];
        File.WriteAllBytes(SettingsPath, withTwoBoms);

        Assert.Equal(ClaudeCodeSettingsState.Invalid, Inspect());
    }

    [Fact]
    public void TheByteLimitAcceptsTheLimitAndRejectsOneByteMore()
    {
        File.WriteAllBytes(SettingsPath, SizedOtherDocument(MaximumBytes - 1));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, Inspect());

        File.WriteAllBytes(SettingsPath, SizedOtherDocument(MaximumBytes));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, Inspect());

        File.WriteAllBytes(SettingsPath, SizedOtherDocument(MaximumBytes + 1));
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, Inspect());
    }

    [Fact]
    public void MatchingPlainAndPowerShellCommandsAreCurrent()
    {
        WriteText(Entry(ExpectedPlain));
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, Inspect());

        WriteText(Entry(ExpectedPowerShell));
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, InspectPowerShell());
    }

    [Theory]
    [InlineData(@"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\My Tools\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"D:\도구\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\It's\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData("C:\\It\u2019s\\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    public void HelperCommandPathsRoundTripThroughTheSettingsFile(string helperPath)
    {
        var command = ClaudeCodeHelperCommand.TryCreate(helperPath, Generation, Context);
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, InspectFor(command));
    }

    [Fact]
    public void ExtraStatusLineMembersDoNotHideTheMatchingCommand()
    {
        var document =
            "{\"statusLine\":{\"type\":\"command\",\"command\":\"" + ExpectedPlain +
            "\",\"padding\":\"unrelated\",\"link\":\"C:/missing/never-opened\",\"padding\":\"ignored\"}}";
        WriteText(document);

        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, Inspect());
    }

    [Fact]
    public void EscapedStatusLineNameIsRecognizedAndDuplicatesAreInvalid()
    {
        WriteText(
            "{\"\\u0073tatusLine\":{\"type\":\"command\",\"command\":\"" + ExpectedPlain + "\"}}");
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, Inspect());

        WriteText(
            "{\"statusLine\":{\"type\":\"command\",\"command\":\"" + ExpectedPlain +
            "\"},\"\\u0073tatusLine\":{\"type\":\"command\",\"command\":\"" + ExpectedPlain + "\"}}");
        Assert.Equal(ClaudeCodeSettingsState.Invalid, Inspect());
    }

    [Fact]
    public void EscapedCommandCharactersAreDecodedBeforeMatching()
    {
        var escaped = ExpectedPlain
            .Replace("/", "\\u002f", StringComparison.Ordinal)
            .Replace(":", "\\u003a", StringComparison.Ordinal);
        WriteText("{\"statusLine\":{\"type\":\"command\",\"command\":\"" + escaped + "\"}}");

        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, Inspect());
    }

    [Fact]
    public void OtherEnrollmentOrAnotherPathIsOld()
    {
        WriteText(Entry(
            "C:/App/helpers/claude-code/BaboJUPulse.ClaudeCode.StatusLine.exe " +
            "--capture 33333333-3333-4333-8333-333333333333 " +
            "--context " + Context));
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, Inspect());

        WriteText(Entry(
            "\"C:/Old/BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture " +
            Generation + " --context " + Context));
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, Inspect());
    }

    [Theory]
    [InlineData("\"C:/App/scripts/status.py\"")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"padding\":1}")]
    [InlineData("{\"type\":\"command\"}")]
    [InlineData("{\"type\":\"command\",\"command\":\"echo hi\"}")]
    public void AnotherStatusLineOrCommandShapeIsOther(string statusLine)
    {
        WriteText("{\"statusLine\":" + statusLine + "}");

        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, Inspect());
    }

    [Theory]
    [InlineData("{\"statusLine\":{\"command\":\"" + ExpectedPlain + "\"}}")]
    [InlineData("{\"statusLine\":{\"command\":\"C:/Old/BaboJUPulse.ClaudeCode.StatusLine.exe --capture " + Generation + " --context " + Context + "\"}}")]
    [InlineData("{\"statusLine\":{\"command\":\"echo hi\"}}")]
    [InlineData("{\"statusLine\":{\"command\":\"" + ExpectedPowerShell + "\"}}")]
    public void AStatusLineWithACommandButNoTypeIsInvalid(string content)
    {
        WriteText(content);

        Assert.Equal(ClaudeCodeSettingsState.Invalid, InspectPowerShell());
    }

    [Theory]
    [InlineData("{\"statusLine\":{\"type\":\"command\",\"command\":1}}")]
    [InlineData("{\"statusLine\":{\"type\":\"command\",\"command\":null}}")]
    [InlineData("{\"statusLine\":{\"type\":\"command\",\"command\":[\"x\"]}}")]
    [InlineData("{\"statusLine\":{\"type\":\"shell\",\"command\":\"" + ExpectedPlain + "\"}}")]
    [InlineData("{\"statusLine\":{\"type\":1,\"command\":\"" + ExpectedPlain + "\"}}")]
    [InlineData("{\"statusLine\":{\"type\":\"command\",\"type\":\"command\",\"command\":\"" + ExpectedPlain + "\"}}")]
    [InlineData("{\"statusLine\":{\"command\":\"" + ExpectedPlain + "\",\"command\":\"" + ExpectedPlain + "\"}}")]
    [InlineData("{\"statusLine\":{\"command\":\"cat status-script\",\"command\":\"" + ExpectedPlain + "\"}}")]
    public void DuplicateOrWrongTypedKnownMembersAreInvalid(string content)
    {
        WriteText(content);

        Assert.Equal(ClaudeCodeSettingsState.Invalid, Inspect());
    }

    [Fact]
    public void UnrelatedDuplicateMembersInsideStatusLineAreIgnored()
    {
        var document =
            "{\"statusLine\":{\"padding\":1,\"padding\":2,\"type\":\"command\",\"command\":\"" +
            ExpectedPlain + "\"}}";
        WriteText(document);

        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, Inspect());
    }

    [Fact]
    public void WrappersAndLookAlikeSubstringsAreOther()
    {
        WriteText(Entry("echo " + ExpectedPlain));
        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, Inspect());

        WriteText(Entry(ExpectedPlain + " | cat"));
        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, Inspect());

        WriteText(Entry("bash -c '" + ExpectedPlain + "'"));
        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, Inspect());
    }

    [Fact]
    public void TooDeepJsonIsInvalid()
    {
        const string nested = "[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[0]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]";
        WriteText("{\"x\":" + nested + "}");

        Assert.Equal(ClaudeCodeSettingsState.Invalid, Inspect());
    }

    [Fact]
    public void DirectoryIsUnreadable()
    {
        Directory.CreateDirectory(SettingsPath);

        Assert.Equal(ClaudeCodeSettingsState.Unreadable, Inspect());
    }

    [Fact]
    public void InspectOpenRejectsAPathThatBecameADirectoryAfterOpening()
    {
        WriteText(CurrentDocument);
        using var stream = new FileStream(
            SettingsPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        File.Delete(SettingsPath);
        Directory.CreateDirectory(SettingsPath);

        Assert.Equal(
            ClaudeCodeSettingsState.Unreadable,
            ClaudeCodeSettingsInspector.InspectOpen(SettingsPath, stream, ExpectedPlain));
    }

    [Fact]
    public void ALinkIsUnreadable()
    {
        var target = Path.Combine(_directory.FullName, "target.json");
        WriteText(CurrentDocument, target);
        try
        {
            File.CreateSymbolicLink(SettingsPath, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Windows allows links only with Developer Mode or elevation.
            return;
        }

        Assert.Equal(ClaudeCodeSettingsState.Unreadable, Inspect());
    }

    [Fact]
    public void ALinkedParentFolderIsRead()
    {
        WriteText(CurrentDocument);
        var link = $"{_directory.FullName}-link";
        try
        {
            Directory.CreateSymbolicLink(link, _directory.FullName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Windows allows links only with Developer Mode or elevation.
            return;
        }

        try
        {
            Assert.Equal(
                ClaudeCodeSettingsState.CurrentCommand,
                ClaudeCodeSettingsInspector.Inspect(Path.Combine(link, "settings.json"), ExpectedPlain));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public void AWriterSharingTheFileDoesNotBlockReading()
    {
        using var writer = new FileStream(
            SettingsPath,
            FileMode.Create,
            FileAccess.ReadWrite,
            FileShare.ReadWrite | FileShare.Delete);
        writer.Write(Encoding.UTF8.GetBytes(CurrentDocument));
        writer.Flush();

        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, Inspect());
    }

    [Fact]
    public void AnExclusivelyLockedFileIsUnreadable()
    {
        WriteText(CurrentDocument);
        using var writer = new FileStream(
            SettingsPath,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None);

        Assert.Equal(ClaudeCodeSettingsState.Unreadable, Inspect());
    }

    private static string CurrentDocument => Entry(ExpectedPlain);

    private static string Entry(string command) =>
        "{\n  \"statusLine\": {\n    \"type\": \"command\",\n    \"command\": \"" +
        command.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal) +
        "\"\n  }\n}\n";

    private static byte[] SizedOtherDocument(int totalBytes)
    {
        const int overhead = 8;
        var content = $"{{\"p\":\"{new string('a', totalBytes - overhead)}\"}}";
        return Encoding.UTF8.GetBytes(content);
    }

    private string SettingsPath => Path.Combine(_directory.FullName, "settings.json");

    private ClaudeCodeSettingsState Inspect() =>
        ClaudeCodeSettingsInspector.Inspect(SettingsPath, ExpectedPlain);

    private ClaudeCodeSettingsState InspectPowerShell() =>
        ClaudeCodeSettingsInspector.Inspect(SettingsPath, ExpectedPowerShell);

    private ClaudeCodeSettingsState InspectFor(string? command)
    {
        if (command is null)
        {
            throw new InvalidOperationException("No command was created.");
        }

        WriteText(Entry(command));
        return ClaudeCodeSettingsInspector.Inspect(SettingsPath, command);
    }

    private void WriteText(string content, string? path = null) =>
        File.WriteAllText(path ?? SettingsPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
}
