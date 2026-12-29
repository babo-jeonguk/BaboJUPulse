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

    public static IEnumerable<string> FindProblems(string path, string source)
    {
        var comments = CommentLines(source).ToList();
        return comments
            .Where(comment => WorkHistory().IsMatch(comment.Text))
            .Select(comment => $"{path}:{comment.Line}: work history")
            .Concat(Runs(comments)
                .Where(run => run.Count > MaximumLines)
                .Select(run => $"{path}:{run.Start}: {run.Count} comment lines, at most {MaximumLines}"));
    }

    private static List<(int Start, int End, int Count)> Runs(IEnumerable<(int Line, string Text)> comments)
    {
        var runs = new List<(int Start, int End, int Count)>();
        foreach (var (line, text) in comments)
        {
            var count = (text.Length + LineWidth - 1) / LineWidth;
            if (runs.Count > 0 && line <= runs[^1].End + 1)
            {
                runs[^1] = (runs[^1].Start, line, runs[^1].Count + count);
            }
            else
            {
                runs.Add((line, line, count));
            }
        }

        return runs;
    }

    private static IEnumerable<(int Line, string Text)> CommentLines(string source) =>
        CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))
            .GetRoot()
            .DescendantTrivia(descendIntoTrivia: true)
            .Where(IsComment)
            .SelectMany(LinesOf);

    private static IEnumerable<(int Line, string Text)> LinesOf(SyntaxTrivia comment)
    {
        var line = comment.GetLocation().GetLineSpan().StartLinePosition.Line;
        foreach (var written in comment.ToFullString().TrimEnd().Split('\n'))
        {
            line++;
            var text = Markers().Replace(written, "").Trim();
            var isOnlyTags = IsDocumentation(comment) && Tag().Replace(text, "").Trim().Length == 0;
            yield return (line, isOnlyTags ? "" : text);
        }
    }

    private static bool IsComment(SyntaxTrivia trivia) =>
        IsDocumentation(trivia)
        || trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)
        || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia);

    private static bool IsDocumentation(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
        || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);

    [GeneratedRegex(@"^\s*(?:///?|/\*\*?|\*(?!/))|\*/$")]
    private static partial Regex Markers();

    [GeneratedRegex("""</?\w+(?:\s+\w+="[^"]*")*\s*/?>""")]
    private static partial Regex Tag();

    // An issue of another repository, a fragment of a URL, and a color with letters are not work history.
    // ECMAScript limits \w to ASCII, so a number right after a Korean word is found.
    [GeneratedRegex(
        @"(?<![\w/])#\d+(?!\w)|\bPR ?#?\d|\d+ ?회차|\bround \d+"
            + @"|(?<![\w.-])" + Repository + @"#\d+(?!\w)"
            + @"|github\.com/" + Repository + @"/(?:issues|pull)/\d+",
        RegexOptions.IgnoreCase | RegexOptions.ECMAScript)]
    private static partial Regex WorkHistory();
}
