using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountCollectionOwnershipTests
{
    [Fact]
    public void ASingleOwnerTakesExclusiveOwnershipBeforeTheCollectionIsUsed()
    {
        using var directory = new OwnerTestDirectory();
        using var owner = AccountCollectionOwner.Acquire(directory.CollectionPath);

        Assert.Throws<AccountCollectionContentionException>(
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

    [Fact]
    public void AStoragePathFailureIsNotReportedAsConfirmedContention()
    {
        using var directory = new OwnerTestDirectory();
        var blocker = Path.Combine(directory.Path, "blocker");
        File.WriteAllText(blocker, "not a directory");
        var invalidCollectionPath = Path.Combine(blocker, "accounts.json");

        Assert.Throws<AccountCollectionAccessException>(
            () => AccountCollectionOwner.Acquire(invalidCollectionPath));
    }

    [Theory]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(11)]
    [InlineData(unchecked((int)0x80070020))]
    [InlineData(unchecked((int)0x80070021))]
    public void SharingAndLockFailuresAreConfirmedContention(int hresult)
    {
        var exception = new IOException("synthetic sharing failure", hresult);

        Assert.True(AccountCollectionOwner.IsContention(exception));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(unchecked((int)0x80070005))]
    [InlineData(unchecked((int)0x80070070))]
    public void OtherIoFailuresAreNotMisreportedAsAnotherInstance(int hresult)
    {
        var exception = new IOException("synthetic storage failure", hresult);

        Assert.False(AccountCollectionOwner.IsContention(exception));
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
