using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class StartupRegistrationStoreTests
{
    private const string ValueName = "BaboJUPulse";
    private const string CommandLine = "\"C:\\Apps\\BaboJUPulse\\BaboJUPulse.exe\"";

    [Fact]
    public async Task AnExistingRunKeyWithNoProductValueReadsAsMissingAndDoesNotWrite()
    {
        var registry = new FakeStartupRegistrationRegistry();
        var store = CreateStore(registry);

        var result = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStoreReadStatus.Missing, result.Status);
        Assert.Equal(1, registry.OpenReadCount);
        Assert.Equal(0, registry.WriteCount);
        Assert.Equal(0, registry.DeleteCount);
        Assert.False(registry.KeyCreated);
    }

    [Fact]
    public async Task AMissingRunKeyReadsAsMissing()
    {
        var registry = new FakeStartupRegistrationRegistry { KeyExists = false };
        var store = CreateStore(registry);

        var result = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStoreReadStatus.Missing, result.Status);
        Assert.False(registry.KeyCreated);
    }

    [Fact]
    public async Task APresentStringValueIsReadVerbatim()
    {
        var registry = new FakeStartupRegistrationRegistry();
        registry.Values[ValueName] = CommandLine;
        var store = CreateStore(registry);

        var result = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStoreReadStatus.Present, result.Status);
        Assert.Equal(CommandLine, result.Value);
        Assert.Equal(0, registry.WriteCount);
        Assert.Equal(0, registry.DeleteCount);
    }

    [Fact]
    public async Task AnUnsupportedValueKindReadsAsMalformed()
    {
        var registry = new FakeStartupRegistrationRegistry { ValueKindIsString = false };
        registry.Values[ValueName] = CommandLine;
        var store = CreateStore(registry);

        var result = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStoreReadStatus.Malformed, result.Status);
        Assert.Equal(0, registry.WriteCount);
        Assert.Equal(0, registry.DeleteCount);
    }

    [Fact]
    public async Task AccessDeniedReadIsUnavailableAndDoesNotWrite()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            OpenReadFailure = new UnauthorizedAccessException("synthetic access denial"),
        };
        var store = CreateStore(registry);

        var result = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStoreReadStatus.Unavailable, result.Status);
        Assert.Equal(StartupRegistrationFailure.AccessDenied, result.Failure);
        Assert.Equal(0, registry.WriteCount);
        Assert.Equal(0, registry.DeleteCount);
    }

    [Fact]
    public async Task AnUnsupportedPlatformIsReportedExplicitly()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            OpenReadFailure = new PlatformNotSupportedException("synthetic platform"),
        };
        var store = CreateStore(registry);

        var result = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStoreReadStatus.Unavailable, result.Status);
        Assert.Equal(StartupRegistrationFailure.UnsupportedPlatform, result.Failure);
    }

    [Fact]
    public async Task AValueKindReadFailureWithTheValueStillPresentIsUnavailableAndDoesNotWrite()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            GetValueKindFailure = new IOException("synthetic kind read failure"),
        };
        registry.Values[ValueName] = CommandLine;
        var store = CreateStore(registry);

        var result = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStoreReadStatus.Unavailable, result.Status);
        Assert.Equal(StartupRegistrationFailure.StorageFailure, result.Failure);
        Assert.Equal(CommandLine, registry.Values[ValueName]);
        Assert.Equal(0, registry.WriteCount);
        Assert.Equal(0, registry.DeleteCount);
    }

    [Fact]
    public async Task AValueThatDisappearsDuringTheKindReadIsReobservedAsMissing()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            RemoveValueBeforeKindRead = true,
        };
        registry.Values[ValueName] = CommandLine;
        var store = CreateStore(registry);

        var result = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(StartupRegistrationStoreReadStatus.Missing, result.Status);
        Assert.False(registry.Values.ContainsKey(ValueName));
        Assert.Equal(0, registry.WriteCount);
        Assert.Equal(0, registry.DeleteCount);
    }

    [Fact]
    public async Task WriteOpensOrCreatesTheKeyAndSetsOneStringValue()
    {
        var registry = new FakeStartupRegistrationRegistry { KeyExists = false };
        var store = CreateStore(registry);

        var result = await store.WriteAsync(CommandLine, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(CommandLine, registry.Values[ValueName]);
        Assert.True(registry.KeyCreated);
        Assert.Equal(1, registry.OpenOrCreateWriteCount);
        Assert.Equal(0, registry.OpenExistingWriteCount);
        Assert.Equal(1, registry.WriteCount);
    }

    [Fact]
    public async Task DeleteDoesNotCreateTheRunKeyWhenItIsAbsent()
    {
        var registry = new FakeStartupRegistrationRegistry { KeyExists = false };
        var store = CreateStore(registry);

        var result = await store.DeleteAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(registry.KeyCreated);
        Assert.Equal(0, registry.OpenOrCreateWriteCount);
        Assert.Equal(0, registry.WriteCount);
        Assert.Equal(0, registry.DeleteCount);
    }

    [Fact]
    public async Task DeleteRemovesTheProductValueFromAnExistingKey()
    {
        var registry = new FakeStartupRegistrationRegistry();
        registry.Values[ValueName] = CommandLine;
        var store = CreateStore(registry);

        var result = await store.DeleteAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(registry.Values.ContainsKey(ValueName));
        Assert.Equal(1, registry.DeleteCount);
        Assert.Equal(0, registry.WriteCount);
    }

    [Fact]
    public async Task AWriteFailureIsTypedAndDoesNotClaimSuccess()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            SetValueFailure = new IOException("synthetic write failure"),
        };
        var store = CreateStore(registry);

        var result = await store.WriteAsync(CommandLine, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(StartupRegistrationFailure.StorageFailure, result.Failure);
        Assert.Empty(registry.Values);
    }

    [Fact]
    public async Task AnOpenWriteAccessFailureIsTypedAndDoesNotClaimSuccess()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            OpenOrCreateWriteFailure = new UnauthorizedAccessException("synthetic access denial"),
        };
        var store = CreateStore(registry);

        var result = await store.WriteAsync(CommandLine, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(StartupRegistrationFailure.AccessDenied, result.Failure);
        Assert.Empty(registry.Values);
        Assert.Equal(0, registry.WriteCount);
    }

    [Fact]
    public async Task ANullOpenWriteResultIsTypedAndDoesNotClaimSuccess()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            OpenOrCreateWriteReturnsNull = true,
        };
        var store = CreateStore(registry);

        var result = await store.WriteAsync(CommandLine, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(StartupRegistrationFailure.AccessDenied, result.Failure);
        Assert.Empty(registry.Values);
        Assert.Equal(0, registry.WriteCount);
    }

    [Fact]
    public async Task AnOpenExistingWriteAccessFailureIsTypedAndDoesNotClaimSuccess()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            OpenExistingWriteFailure = new IOException("synthetic delete open failure"),
        };
        registry.Values[ValueName] = CommandLine;
        var store = CreateStore(registry);

        var result = await store.DeleteAsync(CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(StartupRegistrationFailure.StorageFailure, result.Failure);
        Assert.Equal(CommandLine, registry.Values[ValueName]);
        Assert.Equal(0, registry.DeleteCount);
    }

    [Fact]
    public async Task ANullOpenExistingWriteResultIsTreatedAsAnAbsentKey()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            KeyExists = false,
            OpenExistingWriteReturnsNull = true,
        };
        var store = CreateStore(registry);

        var result = await store.DeleteAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, registry.WriteCount);
        Assert.Equal(0, registry.DeleteCount);
    }

    [Fact]
    public async Task ADeleteFailureIsTypedAndDoesNotClaimSuccess()
    {
        var registry = new FakeStartupRegistrationRegistry
        {
            DeleteValueFailure = new IOException("synthetic delete failure"),
        };
        registry.Values[ValueName] = CommandLine;
        var store = CreateStore(registry);

        var result = await store.DeleteAsync(CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(StartupRegistrationFailure.StorageFailure, result.Failure);
        Assert.True(registry.Values.ContainsKey(ValueName));
    }

    [Fact]
    public async Task ReadOnlyInspectionDoesNotOpenAWriteOrCreateTheKey()
    {
        var registry = new FakeStartupRegistrationRegistry { KeyExists = false };
        var store = CreateStore(registry);

        _ = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(1, registry.OpenReadCount);
        Assert.Equal(0, registry.OpenExistingWriteCount);
        Assert.Equal(0, registry.OpenOrCreateWriteCount);
        Assert.False(registry.KeyCreated);
    }

    private static StartupRegistrationStore CreateStore(FakeStartupRegistrationRegistry registry) =>
        new(registry, ValueName);
}
