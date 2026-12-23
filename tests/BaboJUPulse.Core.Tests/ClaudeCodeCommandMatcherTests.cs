using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCommandMatcherTests
{
    private const string Generation = "11111111-1111-4111-8111-111111111111";
    private const string Context = "22222222-2222-4222-8222-222222222222";

    [Theory]
    [InlineData(@"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\My Tools\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"D:\도구\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\It's\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData("C:\\It\u2019s\\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    public void TheCommandBuiltForTheHelperIsCurrent(string helperPath)
    {
        var command = CreateCommand(helperPath);

        Assert.Equal(
            ClaudeCodeSettingsState.CurrentCommand,
            ClaudeCodeCommandMatcher.Match(command, command));
    }

    [Fact]
    public void TheSamePlainPathWithAnotherCaseIsCurrent()
    {
        var expected = CreateCommand(@"C:\App\BaboJUPulse.ClaudeCode.StatusLine.exe");
        var saved =
            "c:/app/babojupulse.claudecode.statusline.EXE " +
            $"--capture {Generation} --context {Context}";

        Assert.Equal(
            ClaudeCodeSettingsState.CurrentCommand,
            ClaudeCodeCommandMatcher.Match(saved, expected));
    }

    [Fact]
    public void APlainBackslashSpellingIsNotCurrent()
    {
        var expected = CreateCommand(@"C:\App\BaboJUPulse.ClaudeCode.StatusLine.exe");
        var saved =
            @"c:\app\babojupulse.claudecode.statusline.EXE " +
            $"--capture {Generation} --context {Context}";

        Assert.Equal(
            ClaudeCodeSettingsState.OldCommand,
            ClaudeCodeCommandMatcher.Match(saved, expected));
    }

    [Theory]
    [InlineData("\"C:/$(echo x)/BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    [InlineData("\"C:/`whoami`/BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    [InlineData("\"C:/$HOME/BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    [InlineData("powershell -NoProfile -Command \"& 'C:/$(echo x)/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"")]
    [InlineData("powershell -NoProfile -Command \"& 'C:/`whoami`/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"")]
    public void ExpandedQuotedPathsAreNotOldLiteralInvocations(string saved)
    {
        var expected = CreateCommand(@"C:\My Tools\BaboJUPulse.ClaudeCode.StatusLine.exe");

        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeCommandMatcher.Match(saved, expected));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("?")]
    [InlineData("[a]")]
    [InlineData("{a,b}")]
    [InlineData("~user")]
    [InlineData("%TEMP%")]
    [InlineData("!x")]
    [InlineData("#x")]
    [InlineData("x=1")]
    public void UnquotedDynamicPathsAreNotOldLiteralInvocations(string dynamicPart)
    {
        var expected = CreateCommand(@"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe");
        var saved =
            $"C:/Tools/{dynamicPart}/BaboJUPulse.ClaudeCode.StatusLine.exe " +
            $"--capture {Generation} --context {Context}";

        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeCommandMatcher.Match(saved, expected));
    }

    [Fact]
    public void QuotedPathsThatOneShellCanRewriteAreOther()
    {
        var expected = CreateCommand(@"C:\My Tools\BaboJUPulse.ClaudeCode.StatusLine.exe");
        var commands = new[]
        {
            $"\"C:/Tools/!x/BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture {Generation} --context {Context}",
            $"\"C:/Tools\\\\x/BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture {Generation} --context {Context}",
            $"\"C:/Tools\\BaboJUPulse.ClaudeCode.StatusLine.exe\\\" --capture {Generation} --context {Context}",
            $"'C:/Tools\u2019x/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture {Generation} --context {Context}",
            $"powershell -NoProfile -Command \"& 'C:/Tools/!x/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture {Generation} --context {Context}\"",
            $"powershell -NoProfile -Command \"& 'C:/Tools\\\\x/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture {Generation} --context {Context}\"",
        };

        foreach (var saved in commands)
        {
            Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeCommandMatcher.Match(saved, expected));
        }
    }

    [Fact]
    public void GenuineBackslashAndQuotedOldPathsRemainOld()
    {
        var expected = CreateCommand(@"C:\App\BaboJUPulse.ClaudeCode.StatusLine.exe");
        var commands = new[]
        {
            $@"C:\Old\BaboJUPulse.ClaudeCode.StatusLine.exe --capture {Generation} --context {Context}",
            $"\"C:/Old Tools/BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture {Generation} --context {Context}",
            $"\"C:\\Old Tools\\BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture {Generation} --context {Context}",
            $"'C:/Old Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture {Generation} --context {Context}",
            $"powershell -NoProfile -Command \"& 'C:\\Old Tools\\BaboJUPulse.ClaudeCode.StatusLine.exe' --capture {Generation} --context {Context}\"",
        };

        foreach (var saved in commands)
        {
            Assert.Equal(ClaudeCodeSettingsState.OldCommand, ClaudeCodeCommandMatcher.Match(saved, expected));
        }
    }

    [Fact]
    public void TheSamePathWithAnotherGuidCaseIsCurrent()
    {
        const string helper = "C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe";
        const string generation = "abcdefab-1111-4111-8111-abcdefabcdef";
        const string context = "fedcbafe-2222-4222-8222-fedcbafedcba";
        var expected = $"{helper} --capture {generation} --context {context}";
        var saved =
            $"{helper} --capture {generation.ToUpperInvariant()} --context {context.ToUpperInvariant()}";
        Assert.NotEqual(expected, saved);

        Assert.Equal(
            ClaudeCodeSettingsState.CurrentCommand,
            ClaudeCodeCommandMatcher.Match(saved, expected));
    }

    [Fact]
    public void AnotherEnrollmentOrAnotherPathIsOld()
    {
        var expected = CreateCommand(@"C:\App\BaboJUPulse.ClaudeCode.StatusLine.exe");
        var otherIds =
            "C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe " +
            "--capture 33333333-3333-4333-8333-333333333333 " +
            $"--context {Context}";
        var otherPath =
            "C:/Other/BaboJUPulse.ClaudeCode.StatusLine.exe " +
            $"--capture {Generation} --context {Context}";

        Assert.Equal(ClaudeCodeSettingsState.OldCommand, ClaudeCodeCommandMatcher.Match(otherIds, expected));
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, ClaudeCodeCommandMatcher.Match(otherPath, expected));
    }

    [Fact]
    public void AnotherQuotingBackslashOrOptionOrderSpellingIsOld()
    {
        var expected = CreateCommand(@"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe");
        var quoted =
            "\"C:/Tools/BaboJUPulse.ClaudeCode.StatusLine.exe\" " +
            $"--capture {Generation} --context {Context}";
        var singleQuoted =
            "'C:/Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' " +
            $"--capture {Generation} --context {Context}";
        var doubledBackslashes =
            "C:\\\\Tools\\\\BaboJUPulse.ClaudeCode.StatusLine.exe " +
            $"--capture {Generation} --context {Context}";
        var reversed =
            "C:/Tools/BaboJUPulse.ClaudeCode.StatusLine.exe " +
            $"--context {Context} --capture {Generation}";
        var powershellForPlainPath =
            "powershell -NoProfile -Command \"& 'C:/Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' " +
            $"--capture {Generation} --context {Context}\"";

        foreach (var saved in new[] { quoted, singleQuoted, doubledBackslashes, reversed, powershellForPlainPath })
        {
            Assert.Equal(ClaudeCodeSettingsState.OldCommand, ClaudeCodeCommandMatcher.Match(saved, expected));
        }
    }

    [Fact]
    public void AnotherPathWithSpacesInAnotherQuotingSpellingIsOld()
    {
        var expected = CreateCommand(@"C:\My Tools\BaboJUPulse.ClaudeCode.StatusLine.exe");

        Assert.Equal(
            ClaudeCodeSettingsState.OldCommand,
            ClaudeCodeCommandMatcher.Match(
                $"'C:/Old Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' " +
                $"--capture {Generation} --context {Context}",
                expected));
        Assert.Equal(
            ClaudeCodeSettingsState.OldCommand,
            ClaudeCodeCommandMatcher.Match(
                $"powershell -NoProfile -Command \"& 'C:/Old Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' " +
                $"--capture {Generation} --context {Context}\"",
                expected));
    }

    [Theory]
    [InlineData("powershell -NoProfile -Command \"")]
    [InlineData("powershell -NoProfile -Command \"\"")]
    public void TruncatedPowerShellCommandsAreOther(string saved)
    {
        var expected = CreateCommand(@"C:\My Tools\BaboJUPulse.ClaudeCode.StatusLine.exe");

        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeCommandMatcher.Match(saved, expected));
    }

    [Theory]
    [InlineData("")]
    [InlineData("echo C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    [InlineData("cmd /c C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    [InlineData("sh -c \"C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"")]
    [InlineData("C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222 | cat")]
    [InlineData("C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222 && echo done")]
    [InlineData("C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222;")]
    [InlineData("C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222 extra")]
    [InlineData("C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222 --capture 11111111-1111-4111-8111-111111111111")]
    [InlineData(" C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    [InlineData("C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222 ")]
    [InlineData("powershell -NoProfile -Command \"& 'C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222; calc\"")]
    [InlineData("powershell -NoProfile -Command \"& 'C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\" ; calc")]
    [InlineData("wrapper C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    [InlineData("C:/App/NotBaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222")]
    public void WrappersExtraTokensAndLookAlikesAreOther(string saved)
    {
        var expected = CreateCommand(@"C:\App\BaboJUPulse.ClaudeCode.StatusLine.exe");

        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeCommandMatcher.Match(saved, expected));
    }

    [Fact]
    public void EmptyOrUnrelatedCommandIsOther()
    {
        var expected = CreateCommand(@"C:\App\BaboJUPulse.ClaudeCode.StatusLine.exe");

        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeCommandMatcher.Match(string.Empty, expected));
        Assert.Equal(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeCommandMatcher.Match("cat status-script", expected));
        Assert.Equal(
            ClaudeCodeSettingsState.OtherStatusLine,
            ClaudeCodeCommandMatcher.Match(
                "C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture not-a-guid --context " + Context,
                expected));
        Assert.Equal(
            ClaudeCodeSettingsState.OtherStatusLine,
            ClaudeCodeCommandMatcher.Match(
                "C:/App/BaboJUPulse.ClaudeCode.StatusLine.exe --capture " + Generation + " --context " + Context + " --extra",
                expected));
    }

    private static string CreateCommand(string helperPath)
    {
        var command = ClaudeCodeHelperCommand.TryCreate(helperPath, Generation, Context);
        Assert.NotNull(command);
        return command;
    }
}
