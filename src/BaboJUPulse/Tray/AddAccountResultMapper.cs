using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Tray;

internal sealed class AddAccountResultMapper
{
    private readonly AccountManager _accountManager;

    internal AddAccountResultMapper(AccountManager accountManager)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        _accountManager = accountManager;
    }

    internal AddAccountSubmissionResult Map(
        AccountOperationResult result,
        ProviderId providerId)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsSuccess)
        {
            if (providerId == ClaudeCodeQuotaProvider.ClaudeCodeProviderId)
            {
                var configuration = result.AccountId is { } accountId
                    ? _accountManager.GetConfiguration(accountId)
                    : null;
                var setup = ClaudeCodeAccountEnrollmentRequests.CreateSetupPresentation(
                    result.AccountId,
                    configuration);
                return result.AccountId is { } committedAccountId
                    ? AddAccountSubmissionResult.Committed(committedAccountId, setup)
                    : AddAccountSubmissionResult.CommittedWithoutAccountId(setup);
            }

            return result.AccountId is { } committedId
                ? AddAccountSubmissionResult.Committed(committedId)
                : AddAccountSubmissionResult.CommittedWithoutAccountId();
        }

        if (result.IsCleanupIncomplete)
        {
            return AddAccountSubmissionResult.CleanupIncomplete(
                AccountOperationFeedback.Describe(result));
        }

        return AddAccountSubmissionResult.Failed(AccountOperationFeedback.Describe(result));
    }
}
