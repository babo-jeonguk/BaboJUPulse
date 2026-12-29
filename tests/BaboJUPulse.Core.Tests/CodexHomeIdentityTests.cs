using System.Diagnostics;
using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class CodexHomeIdentityTests
{
    [Fact]
    public void TrailingSeparatorsDoNotCreateADistinctIdentity()
    {
        using var temp = new TempDirectory();
        var withSeparator = temp.Root + Path.DirectorySeparatorChar;

        Assert.True(CodexHomeIdentity.TryGetIdentity(temp.Root, out var first, out _));
        Assert.True(CodexHomeIdentity.TryGetIdentity(withSeparator, out var second, out _));
        Assert.Equal(first, second);
        Assert.True(CodexHomeIdentity.AreSame(first, second));
    }

    [Fact]
    public void WindowsCaseDifferencesAreTheSameIdentity()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.True(CodexHomeIdentity.AreSame(@"C:\CodexHomes\One", @"c:\codexhomes\one\"));
    }

    [Fact]
    public void SymbolicLinkResolvesToTheSameDirectoryIdentity()
    {
        if (OperatingSystem.IsWindows())
        {
            // Windows junction and case-sensitive alias acceptance is a separate
            // environment gate; the Linux run exercises the managed link resolver.
            return;
        }

        using var temp = new TempDirectory();
        var target = Path.Combine(temp.Root, "home");
        var link = Path.Combine(temp.Root, "alias");
        Directory.CreateDirectory(target);
        Directory.CreateSymbolicLink(link, target);

        Assert.True(CodexHomeIdentity.TryGetIdentity(target, out var targetIdentity, out _));
        Assert.True(CodexHomeIdentity.TryGetIdentity(link, out var linkIdentity, out _));
        Assert.True(CodexHomeIdentity.AreSame(targetIdentity, linkIdentity));
    }

    [Fact]
    public void RepeatedResolutionIsStableForExplicitAndDefaultHomes()
    {
        using var temp = new TempDirectory();
        var explicitHome = Path.Combine(temp.Root, "explicit-home");
        var defaultHome = Path.Combine(temp.Root, ".codex");
        Directory.CreateDirectory(explicitHome);
        Directory.CreateDirectory(defaultHome);

        Assert.True(CodexHomeIdentity.TryGetEffectiveHome(
            explicitHome,
            out var firstExplicit,
            out _));
        Assert.True(CodexHomeIdentity.TryGetEffectiveHome(
            explicitHome,
            out var secondExplicit,
            out _));
        Assert.Equal(firstExplicit, secondExplicit);
        Assert.True(CodexHomeIdentity.AreSame(firstExplicit, secondExplicit));

        Assert.True(CodexHomeIdentity.TryGetEffectiveHome(
            configuredHome: null,
            userProfile: temp.Root,
            out var firstDefault,
            out _));
        Assert.True(CodexHomeIdentity.TryGetEffectiveHome(
            configuredHome: null,
            userProfile: temp.Root,
            out var secondDefault,
            out _));
        Assert.Equal(firstDefault, secondDefault);
        Assert.False(CodexHomeIdentity.AreSame(firstExplicit, firstDefault));
    }

    [Fact]
    public async Task WindowsAliasesResolveToTheSamePhysicalIdentity()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TempDirectory();
        var home = Path.Combine(temp.Root, "home");
        Directory.CreateDirectory(home);
        Assert.True(CodexHomeIdentity.TryGetIdentity(home, out _, out _));

        var junction = Path.Combine(temp.Root, "junction-home");
        Assert.True(
            await TryRunAsync("cmd.exe", $"/c mklink /J \"{junction}\" \"{home}\""),
            "The Windows junction could not be created.");
        AssertAliasIdentity(home, junction);

        var drive = FindAvailableDrive();
        if (drive is not { } availableDrive)
        {
            throw new InvalidOperationException("No free drive letter is available for the substitution test.");
        }

        var substitution = availableDrive + ":";
        Assert.True(
            await TryRunAsync("subst.exe", $"{substitution} \"{temp.Root}\""),
            "The Windows drive substitution could not be created.");
        try
        {
            AssertAliasIdentity(
                home,
                Path.Combine(substitution + Path.DirectorySeparatorChar, "home"));
        }
        finally
        {
            _ = await TryRunAsync("subst.exe", $"{substitution} /D");
        }
    }

    private static void AssertAliasIdentity(string original, string alias)
    {
        Assert.True(CodexHomeIdentity.TryGetIdentity(alias, out var aliasIdentity, out _));
        Assert.True(CodexHomeIdentity.TryGetIdentity(original, out var originalIdentity, out _));
        Assert.True(CodexHomeIdentity.AreSame(originalIdentity, aliasIdentity));
    }

    private static char? FindAvailableDrive()
    {
        foreach (var candidate in "QRSTUVWXYZ")
        {
            if (!Directory.Exists(candidate + ":\\"))
            {
                return candidate;
            }
        }

        return null;
    }

    private static async Task<bool> TryRunAsync(string fileName, string arguments)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(startInfo);
        if (process is null)
        {
            return false;
        }

        await process.WaitForExitAsync(CancellationToken.None);
        return process.ExitCode == 0;
    }

    [Fact]
    public void DefaultHomeUsesTheSanitizedProfileAndCollidesWithAnExplicitSamePath()
    {
        using var temp = new TempDirectory();
        var defaultHome = Path.Combine(temp.Root, ".codex");
        Directory.CreateDirectory(defaultHome);

        Assert.True(CodexHomeIdentity.TryGetEffectiveHome(
            configuredHome: null,
            userProfile: temp.Root,
            out var implicitHome,
            out _));
        Assert.True(CodexHomeIdentity.TryGetEffectiveHome(
            configuredHome: defaultHome,
            userProfile: temp.Root,
            out var explicitHome,
            out _));
        Assert.True(CodexHomeIdentity.AreSame(implicitHome, explicitHome));
    }

    [Fact]
    public void ExistingDefaultHomeCollidesWithAnExplicitSamePath()
    {
        using var temp = new TempDirectory();
        var defaultHome = Path.Combine(temp.Root, ".codex");
        Directory.CreateDirectory(defaultHome);
        var executable = CreateFile(temp.Root, "codex.exe");
        var existing = CreateConfigurationWithoutHome(executable);

        var failure = CodexProviderComposition.ValidateEnrollmentContext(
            CreateRequest(executable, defaultHome),
            [existing],
            rebindAccountId: null,
            userProfile: temp.Root);

        Assert.NotNull(failure);
        Assert.Equal(QuotaFailureKind.DuplicateContext, failure.Kind);
    }

    [Fact]
    public void AdditionalCodexAccountRequiresAnExplicitHome()
    {
        using var temp = new TempDirectory();
        var existingHome = Path.Combine(temp.Root, "existing-home");
        Directory.CreateDirectory(existingHome);
        var executable = CreateFile(temp.Root, "codex.exe");
        var composition = new CodexProviderComposition(TimeProvider.System);
        var existing = CreateConfiguration("codex", executable, existingHome);
        var requestWithoutHome = new AccountEnrollmentRequest(
            "Codex",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CodexProviderComposition.ExecutablePathKey] = executable,
            });

        var failure = composition.ValidateEnrollmentContext(
            requestWithoutHome,
            [existing],
            rebindAccountId: null);

        Assert.NotNull(failure);
        Assert.Equal(QuotaFailureKind.ContextRequired, failure.Kind);
    }

    [Fact]
    public void ExplicitHomeMustExist()
    {
        using var temp = new TempDirectory();
        var missing = Path.Combine(temp.Root, "missing");

        Assert.False(CodexHomeIdentity.TryGetEffectiveHome(missing, out _, out var reason));
        Assert.NotNull(reason);
    }

    [Fact]
    public void InvalidExecutableWithAnUnavailableHomeStaysUnsupported()
    {
        using var temp = new TempDirectory();
        var invalidExecutable = CreateFile(temp.Root, "cmd.exe");
        var missingHome = Path.Combine(temp.Root, "missing-home");

        var failure = CodexProviderComposition.ValidateEnrollmentContext(
            CreateRequest(invalidExecutable, missingHome),
            [],
            rebindAccountId: null,
            userProfile: null);

        Assert.NotNull(failure);
        Assert.Equal(QuotaFailureKind.Unsupported, failure.Kind);
    }

    [Fact]
    public void SameEffectiveHomeIsRejectedEvenWhenTheExecutableDiffers()
    {
        using var temp = new TempDirectory();
        var home = Path.Combine(temp.Root, "home");
        Directory.CreateDirectory(home);
        var firstExecutable = CreateFile(temp.Root, "first.exe");
        var secondExecutable = CreateFile(temp.Root, "second.exe");
        var composition = new CodexProviderComposition(TimeProvider.System);
        var existing = CreateConfiguration("codex", firstExecutable, home);

        var failure = composition.ValidateEnrollmentContext(
            CreateRequest(secondExecutable, home + Path.DirectorySeparatorChar),
            [existing],
            rebindAccountId: null);

        Assert.NotNull(failure);
        Assert.Equal(QuotaFailureKind.DuplicateContext, failure.Kind);
    }

    [Fact]
    public void DistinctHomesAreAccepted()
    {
        using var temp = new TempDirectory();
        var firstHome = Path.Combine(temp.Root, "first-home");
        var secondHome = Path.Combine(temp.Root, "second-home");
        Directory.CreateDirectory(firstHome);
        Directory.CreateDirectory(secondHome);
        var executable = CreateFile(temp.Root, "codex.exe");
        var composition = new CodexProviderComposition(TimeProvider.System);
        var existing = CreateConfiguration("codex", executable, firstHome);

        var failure = composition.ValidateEnrollmentContext(
            CreateRequest(executable, secondHome),
            [existing],
            rebindAccountId: null);

        Assert.Null(failure);
    }

    [Fact]
    public void RebindCanKeepItsOwnHomeButNotAConcurrentSiblingHome()
    {
        using var temp = new TempDirectory();
        var firstHome = Path.Combine(temp.Root, "first-home");
        var secondHome = Path.Combine(temp.Root, "second-home");
        Directory.CreateDirectory(firstHome);
        Directory.CreateDirectory(secondHome);
        var executable = CreateFile(temp.Root, "codex.exe");
        var composition = new CodexProviderComposition(TimeProvider.System);
        var first = CreateConfiguration("codex", executable, firstHome);
        var second = CreateConfiguration("codex", executable, secondHome);

        var own = composition.ValidateEnrollmentContext(
            CreateRequest(executable, firstHome),
            [first, second],
            new QuotaAccountId(first.AccountId));
        var sibling = composition.ValidateEnrollmentContext(
            CreateRequest(executable, secondHome),
            [first, second],
            new QuotaAccountId(first.AccountId));

        Assert.Null(own);
        Assert.NotNull(sibling);
        Assert.Equal(QuotaFailureKind.DuplicateContext, sibling.Kind);
    }

    [Fact]
    public void RebindOfADefaultHomeAccountAllowsItsOwnContextBesideAnExplicitSibling()
    {
        using var temp = new TempDirectory();
        var defaultHome = Path.Combine(temp.Root, ".codex");
        var siblingHome = Path.Combine(temp.Root, "sibling-home");
        Directory.CreateDirectory(defaultHome);
        Directory.CreateDirectory(siblingHome);
        var executable = CreateFile(temp.Root, "codex.exe");
        var first = CreateConfigurationWithoutHome(executable);
        var second = CreateConfiguration("codex", executable, siblingHome);
        var requestWithoutHome = new AccountEnrollmentRequest(
            "Default",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CodexProviderComposition.ExecutablePathKey] = executable,
            });

        var own = CodexProviderComposition.ValidateEnrollmentContext(
            requestWithoutHome,
            [first, second],
            new QuotaAccountId(first.AccountId),
            userProfile: temp.Root);
        var sibling = CodexProviderComposition.ValidateEnrollmentContext(
            requestWithoutHome,
            [first, second],
            new QuotaAccountId(second.AccountId),
            userProfile: temp.Root);

        Assert.Null(own);
        Assert.NotNull(sibling);
        Assert.Equal(QuotaFailureKind.DuplicateContext, sibling.Kind);
    }

    [Fact]
    public void UnreadableExistingContextFailsClosed()
    {
        using var temp = new TempDirectory();
        var home = Path.Combine(temp.Root, "home");
        Directory.CreateDirectory(home);
        var executable = CreateFile(temp.Root, "codex.exe");
        var composition = new CodexProviderComposition(TimeProvider.System);
        var existing = CreateConfiguration("codex", executable, Path.Combine(temp.Root, "gone"));

        var failure = composition.ValidateEnrollmentContext(
            CreateRequest(executable, home),
            [existing],
            rebindAccountId: null);

        Assert.NotNull(failure);
        Assert.Equal(QuotaFailureKind.ContextUnavailable, failure.Kind);
    }

    private static AccountEnrollmentRequest CreateRequest(string executable, string home) =>
        new(
            "Codex",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CodexProviderComposition.ExecutablePathKey] = executable,
                [CodexProviderComposition.CodexHomeKey] = home,
            });

    private static AccountConfiguration CreateConfigurationWithoutHome(string executable) =>
        new()
        {
            AccountId = Guid.NewGuid(),
            ProviderId = "codex",
            Alias = "Default",
            Enabled = true,
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CodexProviderComposition.ExecutablePathKey] = executable,
            },
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
            AuthorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
        };

    private static AccountConfiguration CreateConfiguration(
        string providerId,
        string executable,
        string home) =>
        new()
        {
            AccountId = Guid.NewGuid(),
            ProviderId = providerId,
            Alias = "Codex",
            Enabled = true,
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CodexProviderComposition.ExecutablePathKey] = executable,
                [CodexProviderComposition.CodexHomeKey] = home,
            },
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
            AuthorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
        };

    private static string CreateFile(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    private sealed class TempDirectory : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseCodexHomeTests",
            Guid.NewGuid().ToString("N"));

        internal TempDirectory() => Directory.CreateDirectory(_path);

        internal string Root => _path;

        public void Dispose()
        {
            try
            {
                Directory.Delete(_path, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
