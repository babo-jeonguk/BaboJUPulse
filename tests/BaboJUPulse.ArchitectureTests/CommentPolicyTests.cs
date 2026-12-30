namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class CommentPolicyTests
{
    private const string Path = "synthetic.cs";
    private const string Code = "internal sealed class A;";

    public static TheoryData<string> WorkHistory => new(
        "The value is 30 seconds (#270).",
        "#286 introduced this shape.",
        "이슈#270",
        "배경은 #000이다.",
        "Moved in PR 5b.",
        "Changed in PR #12.",
        "외부 리뷰 2회차 지적.",
        "fixed in review round 2",
        "The limit is 30 seconds (babo-jeonguk/BaboJUPulse#270).",
        "See Babo-Jeonguk/babojupulse#270.",
        "See https://github.com/babo-jeonguk/BaboJUPulse/issues/270.",
        "Changed in github.com/babo-jeonguk/BaboJUPulse/pull/12.",
        "<see href=\"https://github.com/babo-jeonguk/BaboJUPulse/issues/270\"/>");

    public static TheoryData<string> NoWorkHistory => new(
        "The background is #fff and the text is #1e1e1e.",
        "openat is missing (nodejs/node#31110).",
        "See https://github.com/nodejs/node/issues/31110.",
        "<see href=\"https://github.com/nodejs/node/issues/31110\"/>",
        "See https://example.com/guide#3.",
        "Uses 2 PRNG 2 seeds.",
        "ADR-0015 owns the rule.");

    public static TheoryData<int, string> LongRuns => new()
    {
        { 4, Lines("// 1", "// 2", "// 3", "// 4") },
        { 4, Lines("/// <summary>", "/// 1", "/// 2", "/// 3", "/// 4", "/// </summary>") },
        { 4, Lines("/*", " * 1", " * 2", " * 3", " * 4", " */") },
        { 4, Lines("// 1", "// 2", "/// 3", "/// 4") },
        { 4, Lines("/* 1", "", "2", "3", "4 */") },
        { 4, Lines("/* 1", "//", "//", "4 */") },
        { 4, "//" + new string('a', 359) + "*/" },
        { 4, "// " + new string('a', 400) },
        { 4, Lines("// short", "// " + new string('a', 250)) },
    };

    public static TheoryData<string> ShortRuns => new(
        Lines("// 1", "// 2", "// 3"),
        Lines("// 1", "// 2", "// 3", Code, "// 1", "// 2", "// 3"),
        Lines("// 1", "// 2", "", "// 1", "// 2"),
        Lines("/// 1", "/// 2", Code, "// 1", "// 2"),
        Lines("/// <summary>", "/// 1", "/// 2", "/// 3", "/// </summary>", "/// <inheritdoc cref=\"A\"/>"),
        Lines("/// 1", "/// 2", "/// 3", "/// <seealso cref = 'A'/>"),
        Lines("// 1", "//", "// 2", "//", "// 3"),
        Lines([.. Enumerable.Repeat("// " + new string('a', 120), 3)]),
        "/*!" + new string('a', 360) + "*/",
        "// " + new string('a', 360),
        "var text = \"// #270\";");

    [Fact]
    public void TrackedSourceKeepsCommentsShortAndFreeOfWorkHistory()
    {
        var files = TrackedFiles.All().Where(path => path.EndsWith(".cs", StringComparison.Ordinal)).ToList();
        var failures = files.SelectMany(path => CommentScanner.FindProblems(path, TrackedFiles.ReadText(path))).ToList();

        Assert.NotEmpty(files);
        Assert.True(
            failures.Count == 0,
            "Comments break the rules in CODING_STANDARDS.md#comments:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, failures));
    }

    [Theory]
    [MemberData(nameof(WorkHistory))]
    public void WorkHistoryIsRejectedInEveryKindOfComment(string text) =>
        Assert.All(Comments(text), source =>
            Assert.Equal([$"{Path}:2: work history"], CommentScanner.FindProblems(Path, source)));

    [Theory]
    [MemberData(nameof(NoWorkHistory))]
    public void TextThatOnlyLooksLikeWorkHistoryIsAccepted(string text) =>
        Assert.All(Comments(text), source => Assert.Empty(CommentScanner.FindProblems(Path, source)));

    [Theory]
    [MemberData(nameof(LongRuns))]
    public void ARunOverThreeLinesIsRejected(int count, string source) =>
        Assert.Equal([$"{Path}:1: {count} comment lines, at most 3"], CommentScanner.FindProblems(Path, source));

    [Theory]
    [MemberData(nameof(ShortRuns))]
    public void ARunOfUpToThreeLinesIsAccepted(string source) =>
        Assert.Empty(CommentScanner.FindProblems(Path, source));

    [Fact]
    public void WorkHistoryIsReportedOnceAtTheStartOfItsComment() =>
        Assert.Equal(
            [$"{Path}:1: work history"],
            CommentScanner.FindProblems(Path, Lines("/*", " * PR 5", " * round 2", " */")));

    [Fact]
    public void InactivePreprocessorBranchesAreRead()
    {
        var source = Lines("#if DEBUG", Code, "// round 2", "#if NESTED", "// 1", "// 2", "// 3", "// 4", "#endif", "#endif");

        Assert.Equal(
            [$"{Path}:3: work history", $"{Path}:5: 4 comment lines, at most 3"],
            CommentScanner.FindProblems(Path, source));
    }

    [Fact]
    public void AStringInAnInactiveBranchIsNotAComment()
    {
        var source = Lines("#if DEBUG", "var text = \"\"\"", "#if TEXT", "#endif", "// round 2", "\"\"\";", "#endif");

        Assert.Empty(CommentScanner.FindProblems(Path, source));
    }

    [Fact]
    public void ABlockCommentInAnInactiveBranchStaysWhole()
    {
        var source = Lines("#if DEBUG", "/*", "#if TEXT", "#endif", "round 2", "*/", "#endif");

        Assert.Equal([$"{Path}:2: work history"], CommentScanner.FindProblems(Path, source));
    }

    private static string[] Comments(string text) =>
    [
        Lines(Code, $"// {text}"),
        Lines(Code, $"/// {text}", Code),
        Lines(Code, $"/* {text} */"),
        Lines("", $"{Code} // {text}"),
    ];

    private static string Lines(params string[] lines) => string.Join('\n', lines);
}
