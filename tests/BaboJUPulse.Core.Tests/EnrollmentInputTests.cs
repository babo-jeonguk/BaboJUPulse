using System.Globalization;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Core.Tests;

public sealed class EnrollmentInputTests : IDisposable
{
    private const string CodexPath = "Select an existing absolute path to the Windows-native Codex executable.";
    private const string CodexHome = "The Codex home must be an existing absolute directory, or blank.";
    private const string ClaudeDirectory =
        "Select an existing absolute Claude Code configuration directory for this account.";
    private const string AntigravityPath = "Select the existing Antigravity CLI executable.";
    private const string KeyCharacters =
        "The API key contains whitespace or control characters. Paste only the key value.";

    // Under the current directory, because a relative path cannot cross Windows drives.
    private readonly string _folder = Path.Combine(
        Directory.GetCurrentDirectory(),
        "BaboJUPulseInput",
        Guid.NewGuid().ToString("N"));

    private readonly string _executable;

    public EnrollmentInputTests()
    {
        Directory.CreateDirectory(_folder);
        _executable = Path.Combine(_folder, "codex.EXE");
        File.WriteAllText(_executable, string.Empty);
    }

    [Fact]
    public void EveryProviderChecksTheAliasThenItsValuesThenTheConsent()
    {
        var consents = new (Func<string, bool, EnrollmentInput> Create, string Consent)[]
        {
            (
                (alias, valid) => new CodexEnrollmentInput(alias, valid ? _executable : string.Empty, null),
                "Consent is required before BaboJUPulse can start the Codex app server."),
            (
                (alias, valid) => new ClaudeCodeEnrollmentInput(alias, valid ? _folder : string.Empty),
                "Consent is required before BaboJUPulse can start Claude Code."),
            (
                (alias, valid) => new OpenCodeGoEnrollmentInput(alias, () => valid ? "key" : string.Empty),
                "Consent is required before BaboJUPulse can store and use the key."),
            (
                (alias, valid) => new AntigravityEnrollmentInput(alias, valid ? _executable : string.Empty),
                "Consent is required before BaboJUPulse can enroll the manual CLI source."),
        };

        foreach (var (create, consent) in consents)
        {
            foreach (var empty in new[] { string.Empty, "  " })
            {
                Assert.Equal(
                    new EnrollmentInputError(EnrollmentInputField.Alias, "Enter an account alias."),
                    create(empty, false).Check(consentGranted: false));
            }

            Assert.Equal(
                new EnrollmentInputError(EnrollmentInputField.Alias, "The account alias is too long."),
                create(new string('a', 81), false).Check(consentGranted: false));
            var value = create("Work", false).Check(consentGranted: false);
            Assert.NotNull(value);
            Assert.NotEqual(EnrollmentInputField.Alias, value.Field);
            Assert.NotEqual(EnrollmentInputField.Consent, value.Field);
            Assert.Equal(
                new EnrollmentInputError(EnrollmentInputField.Consent, consent),
                create("Work", true).Check(consentGranted: false));
            Assert.Null(create(new string('a', 80), true).Check(consentGranted: true));
        }
    }

    [Fact]
    public void CodexNeedsAnExistingAbsoluteExecutableWithTheExeExtension()
    {
        var script = Path.Combine(_folder, "codex.cmd");
        File.WriteAllText(script, string.Empty);

        foreach (var path in new[] { string.Empty, " ", "codex.exe", RelativeToHere(_executable), Path.Combine(_folder, "none.exe"), _folder })
        {
            AssertRejected(new CodexEnrollmentInput("Work", path, null), EnrollmentInputField.ExecutablePath, CodexPath);
        }

        AssertRejected(
            new CodexEnrollmentInput("Work", script, null),
            EnrollmentInputField.ExecutablePath,
            "Select a Windows-native .exe Codex executable.");
    }

    [Fact]
    public void CodexReportsTheExecutableBeforeTheHome()
    {
        var script = Path.Combine(_folder, "codex.cmd");
        File.WriteAllText(script, string.Empty);

        AssertRejected(new CodexEnrollmentInput("Work", "none.exe", "none"), EnrollmentInputField.ExecutablePath, CodexPath);
        AssertRejected(
            new CodexEnrollmentInput("Work", script, "none"),
            EnrollmentInputField.ExecutablePath,
            "Select a Windows-native .exe Codex executable.");
    }

    [Fact]
    public void ACodexHomeIsAnExistingAbsoluteDirectoryOrIsLeftOut()
    {
        foreach (var home in new[] { string.Empty, RelativeToHere(_folder), Path.Combine(_folder, "none"), _executable })
        {
            AssertRejected(
                new CodexEnrollmentInput("Work", _executable, home),
                EnrollmentInputField.ContextDirectory,
                CodexHome);
        }

        Assert.Null(new CodexEnrollmentInput("Work", _executable, _folder).Check(consentGranted: true));
    }

    [Fact]
    public void ClaudeCodeNeedsAnExistingAbsoluteDirectory()
    {
        foreach (var directory in new[] { string.Empty, " ", RelativeToHere(_folder), Path.Combine(_folder, "none"), _executable })
        {
            AssertRejected(
                new ClaudeCodeEnrollmentInput("Work", directory),
                EnrollmentInputField.ContextDirectory,
                ClaudeDirectory);
        }
    }

    [Fact]
    public void AntigravityNeedsARootedPathAndLeavesTheFileToTheEnrollment()
    {
        foreach (var path in new[] { string.Empty, " ", "agy.exe" })
        {
            AssertRejected(
                new AntigravityEnrollmentInput("Work", path),
                EnrollmentInputField.ExecutablePath,
                AntigravityPath);
        }

        Assert.Null(new AntigravityEnrollmentInput("Work", Path.Combine(_folder, "none.exe")).Check(consentGranted: true));
    }

    [Fact]
    public void AnOpenCodeGoKeyIsPresentShortAndFreeOfWhitespace()
    {
        AssertKeyRejected(string.Empty, "Enter the OpenCode Go API key.");
        foreach (var key in new[] { "a b", "key\n", "\u0007key", "\u00a0key" })
        {
            AssertKeyRejected(key, KeyCharacters);
        }

        // The limit counts UTF-8 bytes: this letter has two.
        Assert.Null(new OpenCodeGoEnrollmentInput("Work", () => new string('\u00e9', 1280)).Check(consentGranted: true));
        AssertKeyRejected(new string('\u00e9', 1280) + "a", "The API key is too long.");
        AssertKeyRejected(new string(' ', 2561), "The API key is too long.");
    }

    [Fact]
    public void TheRequestHoldsTheConsentAndOnlyTheSettingsOfTheProvider()
    {
        AssertRequest(new CodexEnrollmentInput("Work", "exe", "home"), "codexHome=home, executablePath=exe");
        AssertRequest(new CodexEnrollmentInput("Work", "exe", null), "executablePath=exe");
        AssertRequest(new CodexEnrollmentInput("Work", "exe", " "), "executablePath=exe");
        AssertRequest(new ClaudeCodeEnrollmentInput("Work", "folder"), ClaudeCodeProviderComposition.ConfigDirectoryKey + "=folder");
        AssertRequest(
            new AntigravityEnrollmentInput("Work", "exe"),
            $"{AntigravityManualCliConfiguration.AcquisitionModeKey}={AntigravityManualCliConfiguration.ManualMode}, cliExecutablePath=exe");
        AssertRequest(
            new OpenCodeGoEnrollmentInput("Work", () => throw new InvalidOperationException("The request read the key.")),
            string.Empty);
    }

    [Fact]
    public void ARebindKeepsTheSavedCodexValues()
    {
        var configuration = ProviderAgnosticActivationData.CreateConfiguration(
            ProviderAgnosticActivationData.CreateAccount(),
            new byte[32]);
        Assert.Null(CodexEnrollmentInput.GetExecutablePath(configuration));
        Assert.Null(CodexEnrollmentInput.GetCodexHome(configuration));

        var saved = configuration with
        {
            ProviderSettings = new CodexEnrollmentInput("Work", "exe", "home").CreateRequest().ProviderSettings,
        };
        var request = CodexEnrollmentInput.FromConfiguration(saved);

        Assert.Equal("exe", CodexEnrollmentInput.GetExecutablePath(saved));
        Assert.Equal("home", CodexEnrollmentInput.GetCodexHome(saved));
        Assert.Equal(("Fake account", true), (request.Alias, request.ConsentGranted));
        Assert.Equal(saved.ProviderSettings, request.ProviderSettings);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string RelativeToHere(string path)
    {
        var relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), path);
        Assert.False(Path.IsPathRooted(relative));
        return relative;
    }

    private static void AssertKeyRejected(string key, string message) =>
        AssertRejected(new OpenCodeGoEnrollmentInput("Work", () => key), EnrollmentInputField.Key, message);

    private static void AssertRejected(EnrollmentInput input, EnrollmentInputField field, string message) =>
        Assert.Equal(new EnrollmentInputError(field, message), input.Check(consentGranted: true));

    private static void AssertRequest(EnrollmentInput input, string settings)
    {
        var request = input.CreateRequest();

        Assert.Equal(("Work", true), (request.Alias, request.ConsentGranted));
        Assert.Equal(
            settings,
            string.Join(", ", request.ProviderSettings
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}={pair.Value}"))));
    }
}
