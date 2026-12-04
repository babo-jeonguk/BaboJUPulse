using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeEnrollmentCleanupTests
{
    [Fact]
    public async Task EnrollmentAllocatesReferencesBeforeAnyLocalStateExists()
    {
        using var fixture = new ClaudeCodeEnrollmentCleanupFixture();
        var services = fixture.Services;
        var enrollment = await services.Composition.EnrollAsync(
            ClaudeCodeEnrollmentCleanupFixture.EnrollmentRequest(fixture.Services.Store.Directory),
            CancellationToken.None);

        Assert.True(enrollment.IsSuccess);
        var settings = enrollment.Enrollment?.ProviderSettings;
        Assert.NotNull(settings);
        Assert.Equal(
            0,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));

        Assert.True(await services.Composition.CreateLocalStateAsync(
            settings,
            CancellationToken.None));
        Assert.Equal(
            1,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));
    }

    [Fact]
    public async Task ConfigurationSaveFailureDoesNotCreateAnOrphanMarker()
    {
        using var fixture = new ClaudeCodeEnrollmentCleanupFixture();
        var services = fixture.Services;
        ClaudeCodeEnrollmentCleanupFiles.BreakConfigurationStore(services.Store.Store);

        var failed = await services.EnrollAsync();

        Assert.True(failed.IsStorageFailure);
        Assert.Null(await services.LoadConfigurationAsync());
        Assert.Equal(
            0,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));

        ClaudeCodeEnrollmentCleanupFiles.RepairConfigurationStore(services.Store.Store);
        var succeeded = await services.EnrollAsync();
        var configuration = await services.LoadConfigurationAsync();

        Assert.True(succeeded.IsSuccess);
        Assert.NotNull(configuration);
        Assert.Equal(
            1,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));
        Assert.True(ClaudeCodeEnrollmentCleanupFiles.MarkerExists(
            services.CaptureRoot,
            configuration));
        Assert.True((await services.Settings.RemoveAsync(CancellationToken.None)).IsSuccess);
        Assert.Equal(
            0,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));
    }

    [Fact]
    public async Task FailedLocalStateCreationWithFailedCleanupRetainsTheRecoveryReference()
    {
        using var fixture = new ClaudeCodeEnrollmentCleanupFixture();
        var services = fixture.Services;
        services.Faults.FailCreationAfterCreating = true;
        services.Faults.FailCleanup = true;

        var result = await services.EnrollAsync();
        var configuration = await services.LoadConfigurationAsync();

        Assert.True(result.IsCleanupIncomplete);
        Assert.NotNull(configuration);
        Assert.True(services.Runtime.HasAccount);
        Assert.True(ClaudeCodeEnrollmentCleanupFiles.MarkerExists(
            services.CaptureRoot,
            configuration));
        Assert.Equal(
            1,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));

        var reenrollment = await services.EnrollAsync();
        var unchanged = await services.LoadConfigurationAsync();
        Assert.False(reenrollment.IsSuccess);
        Assert.Equal(configuration.AccountId, unchanged?.AccountId);

        var failedRemoval = await services.Settings.RemoveAsync(CancellationToken.None);
        Assert.True(failedRemoval.IsCleanupIncomplete);
        Assert.NotNull(await services.LoadConfigurationAsync());
        Assert.True(ClaudeCodeEnrollmentCleanupFiles.MarkerExists(
            services.CaptureRoot,
            configuration));

        services.Faults.FailCleanup = false;
        await services.RestartAsync();
        var removal = await services.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Null(await services.LoadConfigurationAsync());
        Assert.Equal(0, services.Keys.Count);
        Assert.Equal(
            0,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));
    }

    [Fact]
    public async Task DirectoryOnlyPartialCreationIsRecoverable()
    {
        using var fixture = new ClaudeCodeEnrollmentCleanupFixture();
        var services = fixture.Services;
        services.Faults.CreateDirectoryOnly = true;
        services.Faults.FailCleanup = true;

        var result = await services.EnrollAsync();
        var configuration = await services.LoadConfigurationAsync();

        Assert.True(result.IsCleanupIncomplete);
        Assert.NotNull(configuration);
        Assert.False(ClaudeCodeEnrollmentCleanupFiles.MarkerExists(
            services.CaptureRoot,
            configuration));
        Assert.Equal(
            1,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));

        services.Faults.FailCleanup = false;
        await services.RestartAsync();
        var removal = await services.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Null(await services.LoadConfigurationAsync());
        Assert.Equal(
            0,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));
    }

    [Fact]
    public async Task CancellationAfterLocalStateCreationRemovesTheSavedReferenceAndMarker()
    {
        using var fixture = new ClaudeCodeEnrollmentCleanupFixture();
        var services = fixture.Services;
        services.Faults.CancelCreationAfterCreating = true;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => services.EnrollAsync());

        Assert.Null(await services.LoadConfigurationAsync());
        Assert.Equal(0, services.Keys.Count);
        Assert.Equal(
            0,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));
    }

    [Fact]
    public async Task CancellationWithFailedCleanupKeepsARecoverableReference()
    {
        using var fixture = new ClaudeCodeEnrollmentCleanupFixture();
        var services = fixture.Services;
        services.Faults.CancelCreationAfterCreating = true;
        services.Faults.FailCleanup = true;

        await Assert.ThrowsAsync<AccountCleanupException>(() => services.EnrollAsync());
        var configuration = await services.LoadConfigurationAsync();

        Assert.NotNull(configuration);
        Assert.True(ClaudeCodeEnrollmentCleanupFiles.MarkerExists(
            services.CaptureRoot,
            configuration));

        services.Faults.FailCleanup = false;
        await services.RestartAsync();
        var removal = await services.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Null(await services.LoadConfigurationAsync());
        Assert.Equal(
            0,
            ClaudeCodeEnrollmentCleanupFiles.GenerationDirectoryCount(services.CaptureRoot));
    }
}
