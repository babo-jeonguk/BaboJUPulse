using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace BaboJUPulse.ArchitectureTests;

internal static partial class CommentScanner
{
    private const int MaximumLines = 3;

    // The formatter does not wrap comments, so a long line counts once for each of these widths.
    private const int LineWidth = 120;

    private const string Repository = "babo-jeonguk/BaboJUPulse";

    // In .NET, \w and \b also cover Korean letters, so a number next to a Korean word would be missed.
    private const string Word = "A-Za-z0-9_";

    public static IEnumerable<string> FindProblems(string path, string source)
    {
        var comments = CommentsIn(source, firstLine: 1).ToList();
        return comments
            .Where(comment => WorkHistory().IsMatch(string.Join('\n', comment.Lines)))
            .Select(comment => $"{path}:{comment.Line}: work history")
            .Concat(Runs(comments)
                .Where(run => run.Count > MaximumLines)
                .Select(run => $"{path}:{run.Start}: {run.Count} comment lines, at most {MaximumLines}"));
    }

    private static List<(int Start, int End, int Count)> Runs(IEnumerable<Comment> comments)
    {
        var runs = new List<(int Start, int End, int Count)>();
        foreach (var comment in comments)
        {
            var count = comment.Lines.Sum(line => CountOf(line, comment.IsDocumentation));
            var end = comment.Line + comment.Lines.Length - 1;
            if (runs.Count > 0 && comment.Line <= runs[^1].End + 1)
            {
                runs[^1] = (runs[^1].Start, end, runs[^1].Count + count);
            }
            else
            {
                runs.Add((comment.Line, end, count));
            }
        }

        return runs;
    }

    private static int CountOf(string line, bool isDocumentation) =>
        isDocumentation && Tag().Replace(line, "").Trim().Length == 0
            ? 0
            : (line.Trim().Length + LineWidth - 1) / LineWidth;

    private static IEnumerable<Comment> CommentsIn(string source, int firstLine) =>
        CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))
            .GetRoot()
            .DescendantTrivia(descendIntoTrivia: true)
            .SelectMany(trivia => Read(
                trivia.Kind(),
                trivia.ToFullString(),
                firstLine + trivia.GetLocation().GetLineSpan().StartLinePosition.Line));

    private static IEnumerable<Comment> Read(SyntaxKind kind, string text, int line) => kind switch
    {
        SyntaxKind.SingleLineCommentTrivia => [new(line, [text[2..]], false)],
        SyntaxKind.MultiLineCommentTrivia => [new(line, BlockLines(text), false)],
        SyntaxKind.SingleLineDocumentationCommentTrivia =>
            [new(line, DocumentationMarker().Replace(text.TrimEnd(), "").Split('\n'), true)],
        SyntaxKind.MultiLineDocumentationCommentTrivia => [new(line, BlockLines(text), true)],
        SyntaxKind.DisabledTextTrivia => CommentsIn(text, line),
        _ => [],
    };

    private static string[] BlockLines(string text)
    {
        var inner = text[2..];
        return BlockDecoration()
            .Replace(inner.EndsWith("*/", StringComparison.Ordinal) ? inner[..^2] : inner, "")
            .Split('\n');
    }

    [GeneratedRegex("^[^\\S\\n]*///", RegexOptions.Multiline)]
    private static partial Regex DocumentationMarker();

    [GeneratedRegex(@"\A[*!]|(?<=\n)[^\S\n]*\*")]
    private static partial Regex BlockDecoration();

    [GeneratedRegex("""</?[\w:.-]+(?:\s+[\w:.-]+\s*=\s*(?:"[^"]*"|'[^']*'))*\s*/?>""")]
    private static partial Regex Tag();

    // An issue of another repository, a fragment of a URL, and a color with letters are not work history.
    [GeneratedRegex(
        "(?<![" + Word + "/])#[0-9]+(?![" + Word + "])"
            + "|(?<![" + Word + "])PR ?#?[0-9]"
            + "|[0-9]+ ?회차"
            + "|(?<![" + Word + "])round [0-9]+"
            + "|(?<![" + Word + ".-])" + Repository + "#[0-9]+(?![" + Word + "])"
            + @"|github\.com/" + Repository + "/(?:issues|pull)/[0-9]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WorkHistory();

    private sealed record Comment(int Line, string[] Lines, bool IsDocumentation);
}
