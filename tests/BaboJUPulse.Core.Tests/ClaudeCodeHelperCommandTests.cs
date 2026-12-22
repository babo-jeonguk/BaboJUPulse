using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeHelperCommandTests
{
    [Theory]
    [InlineData(@"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe", "C:/Tools/BaboJUPulse.ClaudeCode.StatusLine.exe --capture generation-1 --context context-1")]
    [InlineData(@"C:\My Tools\BaboJUPulse.ClaudeCode.StatusLine.exe", "powershell -NoProfile -Command \"& 'C:/My Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture generation-1 --context context-1\"")]
    [InlineData(@"D:\도구\BaboJUPulse.ClaudeCode.StatusLine.exe", "powershell -NoProfile -Command \"& 'D:/도구/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture generation-1 --context context-1\"")]
    [InlineData(@"c:\It's\babojupulse.claudecode.statusline.EXE", "powershell -NoProfile -Command \"& 'c:/It''s/babojupulse.claudecode.statusline.EXE' --capture generation-1 --context context-1\"")]
    [InlineData("C:\\It\u2019s\\BaboJUPulse.ClaudeCode.StatusLine.exe", "powershell -NoProfile -Command \"& 'C:/It\u2019\u2019s/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture generation-1 --context context-1\"")]
    [InlineData(@"Z:\Mapped\BaboJUPulse.ClaudeCode.StatusLine.exe", "Z:/Mapped/BaboJUPulse.ClaudeCode.StatusLine.exe --capture generation-1 --context context-1")]
    public void InvokesTheHelperInEitherShell(string path, string expected) =>
        Assert.Equal(expected, ClaudeCodeHelperCommand.TryCreate(path, "generation-1", "context-1"));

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
        Assert.Null(ClaudeCodeHelperCommand.TryCreate(path, "generation-1", "context-1"));
}
