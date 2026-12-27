using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

internal static class AddAccountResultMapper
{
    internal static AddAccountSubmissionResult Map(
        AccountOperationResult result,
        ProviderDescription provider)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsSuccess)
        {
            return result.AccountId is { } committedId
                ? AddAccountSubmissionResult.Committed(committedId)
                : AddAccountSubmissionResult.CommittedWithoutAccountId();
        }

        var message = AccountOperationFeedback.Describe(result, provider);
        return result.IsCleanupIncomplete
            ? AddAccountSubmissionResult.CleanupIncomplete(message)
            : AddAccountSubmissionResult.Failed(message);
    }
}
