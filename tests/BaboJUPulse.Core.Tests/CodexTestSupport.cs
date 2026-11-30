using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using BaboJUPulse.Codex.TestChild;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Core.Tests;

internal static class CodexTestSupport
{
    internal static readonly ProviderId Codex = CodexQuotaProvider.CodexProviderId;

    static CodexTestSupport()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_ROOT")))
        {
            return;
        }

        var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);
        if (runtimeDirectory is null)
        {
            return;
        }

        Environment.SetEnvironmentVariable(
            "DOTNET_ROOT",
            Path.GetFullPath(Path.Combine(runtimeDirectory, "..", "..", "..")));
    }

    internal static async Task<QuotaEnrollmentResult> EnrollAsync(TempCodexHome home)
    {
        var provider = new CodexQuotaProvider(CreateOptions(home), TimeProvider.System);
        return await provider.EnrollAsync(CancellationToken.None);
    }

    internal static async Task<QuotaEnrollment> RequireEnrollmentAsync(TempCodexHome home)
    {
        var result = await EnrollAsync(home);
        return result.Enrollment ?? throw new InvalidOperationException(
            string.Create(CultureInfo.InvariantCulture, $"Enrollment failed: {result.Failure?.Kind}."));
    }

    internal static Task<QuotaReadResult> ReadAsync(TempCodexHome home, QuotaEnrollment enrollment) =>
        ReadAsync(home, enrollment, CancellationToken.None);

    internal static async Task<QuotaReadResult> ReadAsync(
        TempCodexHome home,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken)
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var fingerprint = QuotaBindingFingerprint.Create(key, enrollment.BindingMaterial);
        using var verifier = new HmacQuotaBindingVerifier(key, fingerprint);
        var provider = new CodexQuotaProvider(CreateOptions(home), TimeProvider.System, verifier);
        var account = new QuotaAccount(
            QuotaAccountId.New(),
            Codex,
            "Codex account",
            QuotaAuthorizationKind.DelegatedProviderLogin);
        return await provider.ReadQuotaAsync(account, cancellationToken);
    }

    internal static CodexEnrollmentInput CreateInput(TempCodexHome home, bool consentGranted) =>
        new(ChildExecutablePath(), home.Path, "Codex account", consentGranted);

    internal static CodexProviderOptions CreateOptions(
        TempCodexHome home,
        TimeSpan? operationTimeout = null) =>
        new(
            ChildExecutablePath(),
            home.Path,
            operationTimeout ?? TimeSpan.FromSeconds(10),
            maximumMessageChars: 4096,
            shutdownGrace: TimeSpan.FromSeconds(1));

    internal static async Task AssertProcessGoneAsync(string homePath)
    {
        var pidPath = Path.Combine(homePath, "pid.txt");
        Assert.True(File.Exists(pidPath), "The child did not record its process identifier.");
        var pid = int.Parse(await File.ReadAllTextAsync(pidPath), CultureInfo.InvariantCulture);

        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (!IsProcessAlive(pid))
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail("The owned Codex child process was still alive after the timeout.");
    }

    private static string ChildExecutablePath()
    {
        var assemblyPath = typeof(TestChildMarker).Assembly.Location;
        var directory = Path.GetDirectoryName(assemblyPath) ??
            throw new InvalidOperationException("The test child directory is unavailable.");
        var fileName = OperatingSystem.IsWindows()
            ? "BaboJUPulse.Codex.TestChild.exe"
            : "BaboJUPulse.Codex.TestChild";
        return Path.Combine(directory, fileName);
    }

    private static bool IsProcessAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    internal sealed class TempCodexHome : IDisposable
    {
        internal TempCodexHome(string mode)
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "BaboJUPulseCodexTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
            File.WriteAllText(System.IO.Path.Combine(Path, "mode.txt"), mode);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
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
