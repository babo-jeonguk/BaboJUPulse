using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray;

/// <summary>
/// Shows the notice of an account operation in the shared prompt.
/// </summary>
internal sealed class AccountOperationFeedback
{
    private readonly TrayPopup _popup;
    private readonly PulsePromptHost _promptHost;

    internal AccountOperationFeedback(TrayPopup popup, PulsePromptHost promptHost)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(promptHost);
        _popup = popup;
        _promptHost = promptHost;
    }

    internal Task RunAsync(
        Func<Task<AccountOperationResult>> operation,
        ProviderDescription? provider = null) =>
        AccountOperationNotice.RunAsync(operation, Show, provider);

    internal void Show(AccountOperationNotice notice) =>
        _promptHost.ShowNotice(
            _popup,
            new PulsePromptMessage(
                "Account operation",
                notice.Text,
                notice.IsInformation
                    ? PulsePromptTone.Information
                    : PulsePromptTone.Caution));
}
