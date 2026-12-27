using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Core.Tests;

/// <summary>An open Add account form with an entered key.</summary>
internal sealed class SubmissionTestForm
{
    private readonly byte[] _key = Encoding.UTF8.GetBytes("new-key");

    internal string Alias { get; init; } = "Work";

    internal bool HasKey { get; init; } = true;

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
            OpenCodeGoProvider.ProviderId,
            new OpenCodeGoEnrollmentInput(Alias, () => string.Empty),
            new EnrollmentKeySource(() => HasKey ? _key : null, "Enter the key."),
            Reset,
            cancellationToken);
}
