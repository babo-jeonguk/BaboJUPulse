using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeHelperCommandTests
{
    [Theory]
    [InlineData(@"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe", "C:/Tools/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    [InlineData(@"C:\My Tools\BaboJUPulse.ClaudeCode.StatusLine.exe", "powershell -NoProfile -Command \"& 'C:/My Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"")]
    [InlineData(@"D:\도구\BaboJUPulse.ClaudeCode.StatusLine.exe", "powershell -NoProfile -Command \"& 'D:/도구/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"")]
    [InlineData(@"c:\It's\babojupulse.claudecode.statusline.EXE", "powershell -NoProfile -Command \"& 'c:/It''s/babojupulse.claudecode.statusline.EXE' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"")]
    [InlineData("C:\\It\u2019s\\BaboJUPulse.ClaudeCode.StatusLine.exe", "powershell -NoProfile -Command \"& 'C:/It\u2019\u2019s/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"")]
    [InlineData(@"Z:\Mapped\BaboJUPulse.ClaudeCode.StatusLine.exe", "Z:/Mapped/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    public void InvokesTheHelperInEitherShell(string path, string expected) =>
        Assert.Equal(expected, ClaudeCodeHelperCommand.TryCreate(path, "11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222"));

    [Theory]
    [InlineData("")]
    [InlineData("BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\Tools\Other.exe")]
    [InlineData(@"C:\Tools\NotBaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"\\server\share\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\$HOME\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\a`b\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData("C:\\a\"b\\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData("C:\\a\u201Db\\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    public void RejectsPathsThatAreNotTheHelperOrCannotBeQuotedSafely(string path) =>
        Assert.Null(ClaudeCodeHelperCommand.TryCreate(path, "11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222"));

    [Theory]
    [InlineData("generation", "22222222-2222-4222-8222-222222222222")]
    [InlineData("11111111-1111-4111-8111-111111111111", "{22222222-2222-4222-8222-222222222222}")]
    [InlineData("11111111-1111-4111-8111-111111111111\r\n", "22222222-2222-4222-8222-222222222222")]
    [InlineData("11111111-1111-4111-8111-111111111111", " 22222222-2222-4222-8222-222222222222")]
    [InlineData("11111111-1111-4111-8111-111111111111 & x", "22222222-2222-4222-8222-222222222222")]
    public void RejectsIdentifiersThatAreNotCanonicalGuids(string generation, string context) =>
        Assert.Null(ClaudeCodeHelperCommand.TryCreate(
            @"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe",
            generation,
            context));
}
