using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

/// <summary>Reads the two accounts of <see cref="SettingsTestContext"/>, or fails or waits.</summary>
internal sealed class FakeAccountOrderSource
{
    private readonly TaskCompletionSource _entered =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _holds;

    /// <summary>Thrown by every read while it is set.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Ends when a read waits, or fails if none does.</summary>
    internal Task Entered => _entered.Task.WaitAsync(SettingsTestContext.Timeout);

    /// <summary>Makes reads wait for <see cref="Release"/> and ignore their cancellation.</summary>
    internal void Hold() => _holds = true;

    internal void Release() => _release.TrySetResult();

    internal async Task<AccountOrderSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        if (Failure is { } failure)
        {
            throw failure;
        }

        if (_holds)
        {
            _entered.TrySetResult();
            // An early release must not let the read end on the context of its caller.
            await _release.Task.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }

        return new AccountOrderSnapshot(
            [
                new AccountOrderEntry(SettingsTestContext.First, "Codex", "first", Enabled: true),
                new AccountOrderEntry(SettingsTestContext.Second, "Codex", "second", Enabled: true),
            ],
            IsAuthoritative: true);
    }
}
