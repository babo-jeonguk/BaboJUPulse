using YamlDotNet.RepresentationModel;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class CiWorkflowTests
{
    [Fact]
    public void CiWorkflowRunsMandatoryGatesUnconditionally()
    {
        var root = LoadWorkflow();
        var jobs = RequireMapping(root, "jobs");
        var permissions = RequireMapping(root, "permissions");
        Assert.Equal("read", StringValue(permissions, "contents"));
        AssertReadOnlyPermissions(permissions, "workflow");
        Assert.True(HasPullRequestTrigger(root), "CI must run on pull requests");

        var runs = new List<string>();
        foreach (var name in GateJobNames(jobs))
        {
            var job = RequireMapping(jobs, name);
            Assert.True(Child(job, "if") is null, $"Mandatory job is conditional: {name}");
            runs.AddRange(UnconditionalRuns(job, name));
        }

        Assert.True(
            HasRun(runs, "dotnet restore BaboJUPulse.slnx"),
            "Missing mandatory restore command");
        Assert.True(
            HasRun(runs, "dotnet format BaboJUPulse.slnx --verify-no-changes"),
            "Missing mandatory format command");
        Assert.True(
            HasRun(runs, "dotnet build BaboJUPulse.slnx -c Release --no-restore -warnaserror"),
            "Missing mandatory warnings-as-errors build");
        Assert.True(
            HasRun(runs, "dotnet test BaboJUPulse.slnx -c Release --no-build"),
            "Missing mandatory test command");
        Assert.True(
            HasRun(
                runs,
                "dotnet test tests/BaboJUPulse.ArchitectureTests/BaboJUPulse.ArchitectureTests.csproj -c Release --no-build --filter \"Category=RepositoryPolicy\""),
            "Missing mandatory repository-policy test command");
        Assert.True(
            runs.Any(run => run.Contains("bash scripts/check-public-content.sh", StringComparison.Ordinal)),
            "Missing public-content check");
        Assert.True(
            runs.Any(run => run.Contains("bash scripts/test-public-content.sh", StringComparison.Ordinal)),
            "Missing public-content checker tests");
        Assert.True(
            runs.Any(run => run.Contains("RunConfiguration.TreatNoTestsAsError=true", StringComparison.Ordinal)),
            "No-test runs must not pass silently");
        Assert.True(
            runs.Any(run => run.Contains(
                "dotnet publish src/BaboJUPulse.ClaudeCode.StatusLine/BaboJUPulse.ClaudeCode.StatusLine.csproj",
                StringComparison.Ordinal)),
            "Missing self-contained Claude Code helper publish");
        Assert.True(
            runs.Any(run => run.Contains(
                "dotnet publish src/BaboJUPulse.Antigravity.StatusLine/BaboJUPulse.Antigravity.StatusLine.csproj",
                StringComparison.Ordinal)),
            "Missing self-contained Antigravity helper publish");

        var publicContentJob = RequireMapping(jobs, "checks");
        var publicContentSteps = RequireSequence(publicContentJob, "steps");
        var publicContentStep = publicContentSteps.Children
            .Select(node => (YamlMappingNode)node)
            .Single(step => StringValue(step, "name") == "Check public content");
        var publicContentRun = StringValue(publicContentStep, "run");
        Assert.NotNull(publicContentRun);
        Assert.Contains(
            "bash scripts/check-public-content.sh --tracked",
            publicContentRun,
            StringComparison.Ordinal);
        Assert.Contains(
            "bash scripts/test-public-content.sh",
            publicContentRun,
            StringComparison.Ordinal);
        Assert.Contains(
            "git log --format=%B \"$BASE_SHA..$HEAD_SHA\" | bash scripts/check-public-content.sh",
            publicContentRun,
            StringComparison.Ordinal);

        var checkout = publicContentSteps.Children
            .Select(node => (YamlMappingNode)node)
            .Single(step => StringValue(step, "uses")?.StartsWith("actions/checkout@", StringComparison.Ordinal) == true);
        Assert.Equal("0", StringValue(RequireMapping(checkout, "with"), "fetch-depth"));
    }

    [Fact]
    public void RequiredBuildCheckNeedsEveryJobToSucceed()
    {
        var jobs = RequireMapping(LoadWorkflow(), "jobs");
        var build = RequireMapping(jobs, "build");
        var gates = GateJobNames(jobs);

        Assert.Equal("build", StringValue(build, "name"));
        // GitHub skips a job whose dependency failed, and a skipped check does not block a merge.
        Assert.Equal("always()", StringValue(build, "if"));
        var needs = RequireSequence(build, "needs")
            .Children
            .Select(node => ((YamlScalarNode)node).Value);
        Assert.Equal(gates.Order(StringComparer.Ordinal), needs.Order(StringComparer.Ordinal));

        var run = Assert.Single(UnconditionalRuns(build, "build"));
        var step = (YamlMappingNode)Assert.Single(RequireSequence(build, "steps").Children);
        Assert.Equal("${{ join(needs.*.result, ' ') }}", StringValue(RequireMapping(step, "env"), "RESULTS"));
        Assert.Equal($"test \"$RESULTS\" = \"{string.Join(' ', gates.Select(_ => "success"))}\"", run);
    }

    [Fact]
    public void PullRequestTextEditsDoNotRestartTheBuild()
    {
        var root = LoadWorkflow();
        var trigger = Assert.IsType<YamlMappingNode>(Child(root, "on") ?? Child(root, "true"));
        Assert.True(
            Child(trigger, "pull_request") is YamlScalarNode { Value: null or "" },
            "CI must use the default pull request activity types");
        Assert.Null(Child(trigger, "pull_request_target"));
    }

    [Fact]
    public void PublicContentChecksRerunWhenPullRequestTextChanges()
    {
        var root = LoadWorkflow("pr-text.yml");
        var trigger = Child(root, "on") ?? Child(root, "true");
        var triggerMapping = Assert.IsType<YamlMappingNode>(trigger);
        Assert.Null(Child(triggerMapping, "pull_request_target"));
        var pullRequest = Assert.IsType<YamlMappingNode>(Child(triggerMapping, "pull_request"));
        var types = Assert.IsType<YamlSequenceNode>(Child(pullRequest, "types"));
        var configured = types.Children
            .OfType<YamlScalarNode>()
            .Select(node => node.Value)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var required in new[] { "opened", "synchronize", "reopened", "edited" })
        {
            Assert.True(
                configured.Contains(required),
                $"Public-content validation must run when a pull request is '{required}'");
        }

        Assert.Null(Child(pullRequest, "paths"));
        Assert.Null(Child(pullRequest, "paths-ignore"));
        var permissions = RequireMapping(root, "permissions");
        Assert.Equal("read", StringValue(permissions, "contents"));
        AssertReadOnlyPermissions(permissions, "pull request text workflow");

        var job = RequireMapping(RequireMapping(root, "jobs"), "pr-text");
        Assert.Equal("pr-text", StringValue(job, "name"));
        Assert.Null(Child(job, "if"));
        var run = Assert.Single(UnconditionalRuns(job, "pr-text"));
        Assert.Equal(
            "printf '%s\\n\\n%s\\n' \"$PR_TITLE\" \"$PR_BODY\" | bash scripts/check-public-content.sh",
            run);
        var step = RequireSequence(job, "steps").Children
            .Select(node => (YamlMappingNode)node)
            .Single(candidate => Child(candidate, "run") is not null);
        var environment = RequireMapping(step, "env");
        Assert.Equal("${{ github.event.pull_request.title }}", StringValue(environment, "PR_TITLE"));
        Assert.Equal("${{ github.event.pull_request.body }}", StringValue(environment, "PR_BODY"));
    }

    [Fact]
    public void DocumentationWorkflowRunsOnEveryPullRequest()
    {
        var root = LoadWorkflow("docs.yml");
        var trigger = Child(root, "on") ?? Child(root, "true");
        var triggerMapping = Assert.IsType<YamlMappingNode>(trigger);
        Assert.Null(Child(triggerMapping, "pull_request_target"));

        var pullRequest = Child(triggerMapping, "pull_request");
        Assert.NotNull(pullRequest);
        if (pullRequest is YamlMappingNode pullRequestMapping)
        {
            Assert.Null(Child(pullRequestMapping, "paths"));
            Assert.Null(Child(pullRequestMapping, "paths-ignore"));
        }

        var permissions = RequireMapping(root, "permissions");
        Assert.Equal("read", StringValue(permissions, "contents"));
        AssertReadOnlyPermissions(permissions, "documentation workflow");

        var job = RequireMapping(RequireMapping(root, "jobs"), "documentation");
        Assert.Equal("documentation", StringValue(job, "name"));
        Assert.Null(Child(job, "if"));
        Assert.Null(Child(job, "continue-on-error"));

        var runs = RequireSequence(job, "steps")
            .Children
            .OfType<YamlMappingNode>()
            .Select(step => StringValue(step, "run"))
            .OfType<string>()
            .ToList();

        Assert.True(
            runs.Any(run => run.Contains("bash scripts/check-documentation.sh", StringComparison.Ordinal)),
            "Missing documentation validation command");
        Assert.True(
            runs.Any(run => run.Contains("bash scripts/test-check-documentation.sh", StringComparison.Ordinal)),
            "Missing documentation validation tests");
        Assert.True(
            runs.Any(run => run.Contains("bash scripts/check-public-content.sh --tracked", StringComparison.Ordinal)),
            "Missing public-content check in the documentation workflow");
    }

    [Fact]
    public void SecurityWorkflowsExist()
    {
        string[] workflows = ["codeql.yml", "dependency-review.yml"];
        foreach (var workflow in workflows)
        {
            Assert.True(
                File.Exists(Path.Combine(RepositoryPaths.Root, ".github", "workflows", workflow)),
                $"Missing .github/workflows/{workflow}");
        }
    }

    private static string WorkflowPath(string name) =>
        Path.Combine(RepositoryPaths.Root, ".github", "workflows", name);

    private static YamlMappingNode LoadWorkflow(string name = "ci.yml")
    {
        using var reader = File.OpenText(WorkflowPath(name));
        var stream = new YamlStream();
        stream.Load(reader);
        return (YamlMappingNode)stream.Documents[0].RootNode;
    }

    private static List<string> GateJobNames(YamlMappingNode jobs) =>
        jobs.Children.Keys
            .Select(key => ((YamlScalarNode)key).Value ?? "<unnamed>")
            .Where(name => name != "build")
            .ToList();

    private static List<string> UnconditionalRuns(YamlMappingNode job, string jobName)
    {
        Assert.True(Child(job, "continue-on-error") is null, $"Mandatory job allows failure: {jobName}");
        if (Child(job, "permissions") is YamlMappingNode jobPermissions)
        {
            AssertReadOnlyPermissions(jobPermissions, $"{jobName} job");
        }

        var runs = new List<string>();
        foreach (var node in RequireSequence(job, "steps").Children)
        {
            var step = (YamlMappingNode)node;
            var name = StringValue(step, "name") ?? "<unnamed>";
            var run = StringValue(step, "run");

            if (run is not null)
            {
                Assert.True(Child(step, "if") is null, $"Mandatory step is conditional: {name}");
                var continueOnError = StringValue(step, "continue-on-error");
                Assert.True(
                    continueOnError is null || string.Equals(continueOnError, "false", StringComparison.OrdinalIgnoreCase),
                    $"Mandatory step allows failure: {name}");

                foreach (var forbidden in new[] { "|| true", "|| exit 0", "set +e", "exit 0" })
                {
                    Assert.False(
                        run.Contains(forbidden, StringComparison.Ordinal),
                        $"Mandatory step contains '{forbidden}': {name}");
                }

                runs.Add(run);
            }
        }

        return runs;
    }

    private static bool HasPullRequestTrigger(YamlMappingNode root)
    {
        var trigger = Child(root, "on") ?? Child(root, "true");
        return trigger switch
        {
            YamlMappingNode mapping => Child(mapping, "pull_request") is not null,
            YamlScalarNode scalar => scalar.Value?.Contains("pull_request", StringComparison.Ordinal) == true,
            _ => false,
        };
    }

    private static void AssertReadOnlyPermissions(YamlMappingNode permissions, string scope)
    {
        foreach (var permission in permissions.Children)
        {
            var name = ((YamlScalarNode)permission.Key).Value ?? "<unnamed>";
            var value = (permission.Value as YamlScalarNode)?.Value;
            Assert.False(
                value?.Contains("write", StringComparison.OrdinalIgnoreCase) == true,
                $"{scope} permission '{name}' must remain read-only");
        }
    }

    private static bool HasRun(IEnumerable<string> runs, string prefix) =>
        runs.Any(run => run.TrimStart().StartsWith(prefix, StringComparison.Ordinal));

    private static YamlNode? Child(YamlMappingNode node, string key) =>
        node.Children
            .FirstOrDefault(pair => pair.Key is YamlScalarNode scalar && scalar.Value == key)
            .Value;

    private static YamlMappingNode RequireMapping(YamlMappingNode node, string key) =>
        Child(node, key) as YamlMappingNode
        ?? throw new InvalidOperationException($"Missing mapping key: {key}");

    private static YamlSequenceNode RequireSequence(YamlMappingNode node, string key) =>
        Child(node, key) as YamlSequenceNode
        ?? throw new InvalidOperationException($"Missing sequence key: {key}");

    private static string? StringValue(YamlMappingNode node, string key) =>
        (Child(node, key) as YamlScalarNode)?.Value;
}
