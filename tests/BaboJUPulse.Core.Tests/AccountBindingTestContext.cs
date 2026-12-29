using System.Globalization;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class AccountBindingTestContext : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal AccountBindingTestContext(IAccountKeyStore? keyStore = null)
    {
        Directory = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseBindingTests",
            Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        Store = new LocalAccountStore(Path.Combine(Directory, "accounts.json"), TestProviders.Catalog);
        KeyStore = keyStore ?? new InMemoryAccountKeyStore();
        Keys = KeyStore as InMemoryAccountKeyStore ?? new InMemoryAccountKeyStore();
        Activation = new RecordingAccountActivation();
        Binding = new AccountBindingService(KeyStore, new ManualTimeProvider(Start));
        Workflow = new AccountBindingWorkflow(Store, Binding, Activation);
    }

    internal string Directory { get; }

    internal LocalAccountStore Store { get; }

    internal IAccountKeyStore KeyStore { get; }

    internal InMemoryAccountKeyStore Keys { get; }

    internal void WriteUnreadableStore() =>
        File.WriteAllText(Path.Combine(Directory, "accounts.json"), "{");

    internal void BreakStore()
    {
        var backup = Directory + ".broken";
        System.IO.Directory.Move(Directory, backup);
        File.WriteAllText(Directory, "blocked");
    }

    internal void RestoreStore()
    {
        File.Delete(Directory);
        System.IO.Directory.Move(Directory + ".broken", Directory);
    }

    internal RecordingAccountActivation Activation { get; }

    internal AccountBindingService Binding { get; }

    internal AccountBindingWorkflow Workflow { get; }

    internal static AccountEnrollmentRequest Input { get; } = new(
        "Work account",
        consentGranted: true,
        new Dictionary<string, string>(StringComparer.Ordinal));

    internal static QuotaEnrollment Enrollment(string suffix) =>
        new(
            new ProviderId("fake"),
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Fake provider", "test", QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts(
                "fake",
                string.Create(CultureInfo.InvariantCulture, $"user-{suffix}"),
                string.Create(CultureInfo.InvariantCulture, $"account-{suffix}")),
            "Fake plan");

    internal async Task<AccountConfiguration?> LoadAsync()
    {
        var result = await Store.LoadAsync(CancellationToken.None);
        return result.Configuration;
    }

    public void Dispose()
    {
        Store.Dispose();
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
