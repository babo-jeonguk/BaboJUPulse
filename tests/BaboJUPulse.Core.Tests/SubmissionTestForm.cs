using System.Text;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Tests;

/// <summary>An open Add account form with an entered key.</summary>
internal sealed class SubmissionTestForm
{
    private readonly byte[] _key = Encoding.UTF8.GetBytes("new-key");

    internal string Alias { get; init; } = "Work";

    internal bool HasKey { get; init; } = true;

    /// <summary>The control throws after the key is already in its new buffer.</summary>
    internal bool ClearingFails { get; init; }

    internal int Resets { get; private set; }

    internal SynchronizationContext? ResetContext { get; private set; }

    internal bool KeyIsZeroed => _key.All(value => value == 0);

    internal void Reset()
    {
        Resets++;
        ResetContext = SynchronizationContext.Current;
    }

    internal Task<AddAccountSubmissionResult> SubmitAsync(
        KeyAccountTestContext context,
        CancellationToken cancellationToken = default) =>
        AddAccountSubmission.RunAsync(
            context.Manager,
            context.Provider.ProviderId,
            new OpenCodeGoEnrollmentInput(Alias, () => string.Empty),
            new EnrollmentKeySource(TryTakeKey, "Enter the key."),
            Reset,
            cancellationToken);

    private bool TryTakeKey(out byte[] key)
    {
        key = HasKey ? _key : [];
        return ClearingFails ? throw new InvalidOperationException("The control was not cleared.") : HasKey;
    }
}
