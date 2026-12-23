using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

internal static class AddAccountResultMapper
{
    internal static AddAccountSubmissionResult Map(
        AccountOperationResult result,
        ProviderId providerId)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsSuccess)
        {
            return result.AccountId is { } committedId
                ? AddAccountSubmissionResult.Committed(committedId)
                : AddAccountSubmissionResult.CommittedWithoutAccountId();
        }

        var message = AccountOperationFeedback.Describe(result, providerId);
        return result.IsCleanupIncomplete
            ? AddAccountSubmissionResult.CleanupIncomplete(message)
            : AddAccountSubmissionResult.Failed(message);
    }
}
