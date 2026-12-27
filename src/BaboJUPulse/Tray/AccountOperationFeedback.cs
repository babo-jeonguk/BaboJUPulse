using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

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

    internal async Task RunAsync(
        Func<Task<AccountOperationResult>> operation,
        ProviderDescription? provider = null) =>
        Show(await AccountOperationNotice.RunAsync(operation, provider).ConfigureAwait(true));

    internal void Show(AccountOperationNotice? notice)
    {
        if (notice is null)
        {
            return;
        }

        _promptHost.ShowNotice(
            _popup,
            new PulsePromptMessage(
                "Account operation",
                notice.Text,
                notice.IsInformation
                    ? PulsePromptTone.Information
                    : PulsePromptTone.Caution));
    }
}
