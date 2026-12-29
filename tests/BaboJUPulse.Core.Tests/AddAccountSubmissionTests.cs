using System.ComponentModel;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AddAccountSubmissionTests : IDisposable
{
    private const string StorageText =
        "The local account configuration or protected credential could not be updated.";

    private readonly KeyAccountTestContext _context = new();

    [Fact]
    public async Task ACommittedAccountIsReturnedAndTheFormIsKept()
    {
        var form = new SubmissionTestForm();

        var result = await form.SubmitAsync(_context);

        var saved = Assert.Single(await _context.SavedAsync());
        Assert.Equal(AddAccountSubmissionResult.Committed(new QuotaAccountId(saved.AccountId)), result);
        Assert.Equal("Work", saved.Alias);
        Assert.Equal(["new-key"], _context.Provider.Keys);
        AssertEnded(form, resets: 0);
    }

    [Fact]
    public async Task AProviderFailureGivesItsSentenceAndSavesNothing()
    {
        var form = new SubmissionTestForm();
        _context.Provider.Fail();

        Assert.Equal(
            AddAccountSubmissionResult.Failed("The provider did not respond. Try again later."),
            await form.SubmitAsync(_context));
        AssertEnded(form, resets: 1);
        Assert.Empty(await _context.SavedAsync());
    }

    [Fact]
    public async Task EveryExpectedExceptionHasItsResultWithoutTheDetail()
    {
        await AssertResultAsync(new OperationCanceledException("secret"), AddAccountSubmissionResult.Cancelled());
        await AssertResultAsync(
            new AccountCleanupException("secret"),
            AddAccountSubmissionResult.CleanupIncomplete(
                "The account operation did not clean up all local or protected state. Retry removal before re-enrolling, and follow the provider guidance if retry cannot complete."));
        await AssertResultAsync(new IOException("secret"), AddAccountSubmissionResult.Failed(StorageText));
        await AssertResultAsync(new UnauthorizedAccessException("secret"), AddAccountSubmissionResult.Failed(StorageText));
        await AssertResultAsync(new Win32Exception("secret"), AddAccountSubmissionResult.Failed(StorageText));
    }

    [Fact]
    public async Task AnUnexpectedExceptionPropagatesAfterTheKeyIsZeroed()
    {
        var form = new SubmissionTestForm();
        _context.Provider.Throw(new InvalidOperationException());

        await Assert.ThrowsAsync<InvalidOperationException>(() => form.SubmitAsync(_context));

        AssertEnded(form, resets: 0);
    }

    [Fact]
    public async Task AnInvalidRequestIsAFailureAndTheKeyIsZeroed()
    {
        var form = new SubmissionTestForm { Alias = string.Empty };

        Assert.Equal(AddAccountSubmissionResult.Failed(StorageText), await form.SubmitAsync(_context));
        Assert.Empty(_context.Provider.Keys);
        AssertEnded(form, resets: 1);
    }

    [Fact]
    public async Task AKeyThatLeftItsControlIsZeroedWhenClearingTheControlFails()
    {
        var form = new SubmissionTestForm { ClearingFails = true };

        await Assert.ThrowsAsync<InvalidOperationException>(() => form.SubmitAsync(_context));

        Assert.Empty(_context.Provider.Keys);
        AssertEnded(form, resets: 0);
    }

    [Fact]
    public async Task TheKeyIsKeptUntilAPendingEnrollmentEnds()
    {
        var form = new SubmissionTestForm();
        var settle = _context.Provider.Hold();

        var submission = form.SubmitAsync(_context);
        await _context.Provider.Entered;
        Assert.False(form.KeyIsZeroed);
        settle.SetCanceled(CancellationToken.None);

        Assert.Equal(AddAccountSubmissionResult.Cancelled(), await submission);
        Assert.Equal(["new-key"], _context.Provider.Keys);
        AssertEnded(form, resets: 1);
    }

    [Fact]
    public async Task AMissingKeyStartsNoEnrollment()
    {
        var form = new SubmissionTestForm { HasKey = false };

        Assert.Equal(AddAccountSubmissionResult.Failed("Enter the key."), await form.SubmitAsync(_context));
        Assert.Equal(1, form.Resets);
        Assert.Empty(_context.Provider.Keys);
    }

    [Fact]
    public async Task TheCancellationOfTheWindowReachesTheEnrollment()
    {
        var form = new SubmissionTestForm();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        Assert.Equal(AddAccountSubmissionResult.Cancelled(), await form.SubmitAsync(_context, cancellation.Token));
        Assert.Empty(await _context.SavedAsync());
        AssertEnded(form, resets: 1);
    }

    public void Dispose() => _context.Dispose();

    private async Task AssertResultAsync(Exception exception, AddAccountSubmissionResult expected)
    {
        var form = new SubmissionTestForm();
        _context.Provider.Throw(exception);

        Assert.Equal(expected, await form.SubmitAsync(_context));
        AssertEnded(form, resets: 1);
    }

    private static void AssertEnded(SubmissionTestForm form, int resets)
    {
        Assert.Equal(resets, form.Resets);
        Assert.True(form.KeyIsZeroed);
    }
}
