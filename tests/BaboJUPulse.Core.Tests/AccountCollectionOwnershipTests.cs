using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountCollectionOwnershipTests
{
    [Fact]
    public void ASingleOwnerTakesExclusiveOwnershipBeforeTheCollectionIsUsed()
    {
        using var directory = new OwnerTestDirectory();
        using var owner = AccountCollectionOwner.Acquire(directory.CollectionPath);

        Assert.Throws<AccountCollectionOwnershipException>(
            () => AccountCollectionOwner.Acquire(directory.CollectionPath));
    }

    [Fact]
    public void ReleasingOwnershipAllowsAnImmediateRestartWithoutAStaleLockout()
    {
        using var directory = new OwnerTestDirectory();
        var first = AccountCollectionOwner.Acquire(directory.CollectionPath);
        first.Dispose();

        using var second = AccountCollectionOwner.Acquire(directory.CollectionPath);

        Assert.True(File.Exists(directory.OwnerPath));
    }

    [Fact]
    public void AnOwnerFileLeftByProcessTerminationDoesNotBlockTheNextOwner()
    {
        using var directory = new OwnerTestDirectory();
        File.WriteAllText(directory.OwnerPath, "left by an earlier process");

        using var owner = AccountCollectionOwner.Acquire(directory.CollectionPath);

        Assert.True(File.Exists(directory.OwnerPath));
    }

    private sealed class OwnerTestDirectory : IDisposable
    {
        internal OwnerTestDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "BaboJUPulseOwnerTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        internal string CollectionPath => System.IO.Path.Combine(Path, "accounts.json");

        internal string OwnerPath => CollectionPath + AccountCollectionOwner.OwnerFileSuffix;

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
