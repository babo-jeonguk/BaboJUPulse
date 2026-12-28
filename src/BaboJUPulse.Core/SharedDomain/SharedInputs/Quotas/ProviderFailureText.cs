namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>What is wrong with an **Account** and what the user can do about it.</summary>
public sealed record ProviderFailureText(string Text)
{
    /// <summary>Whether only removing the **Account** and adding it again helps.</summary>
    public bool NeedsAddAgain { get; init; }
}
