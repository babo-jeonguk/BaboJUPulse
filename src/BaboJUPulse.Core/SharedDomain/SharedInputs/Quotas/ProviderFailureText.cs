namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

public sealed record ProviderFailureText(string Text)
{
    /// <summary>Whether only removing the **Account** and adding it again helps.</summary>
    public bool NeedsAddAgain { get; init; }
}
