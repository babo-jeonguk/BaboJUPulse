using System.Globalization;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Core.Tests;

internal sealed class AccountBindingTestContext : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal AccountBindingTestContext()
    {
        Directory = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseBindingTests",
            Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        Store = new LocalAccountStore(Path.Combine(Directory, "accounts.json"));
        Keys = new InMemoryAccountKeyStore();
        Activation = new RecordingAccountActivation();
        Binding = new AccountBindingService(Keys, new ManualTimeProvider(Start));
        Workflow = new AccountBindingWorkflow(Store, Binding, Activation);
    }

    internal string Directory { get; }

    internal LocalAccountStore Store { get; }

    internal InMemoryAccountKeyStore Keys { get; }

    internal RecordingAccountActivation Activation { get; }

    internal AccountBindingService Binding { get; }

    internal AccountBindingWorkflow Workflow { get; }

    internal CodexEnrollmentInput Input => new(
        Path.Combine(Directory, "codex.exe"),
        Directory,
        "Work account",
        ConsentGranted: true);

    internal static QuotaEnrollment Enrollment(string suffix) =>
        new(
            CodexQuotaProvider.CodexProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Codex app-server", "test", QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts(
                "codex.chatgpt",
                string.Create(CultureInfo.InvariantCulture, $"user-{suffix}"),
                string.Create(CultureInfo.InvariantCulture, $"account-{suffix}")),
            "Plus");

    internal async Task<AccountConfiguration?> LoadAsync()
    {
        var result = await Store.LoadAsync(CancellationToken.None);
        return result.Configuration;
    }

    public void Dispose()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
