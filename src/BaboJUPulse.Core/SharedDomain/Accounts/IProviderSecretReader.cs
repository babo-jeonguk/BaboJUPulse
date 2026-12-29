namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Narrow per-request access to an account's protected provider secret. The caller owns
/// the returned buffer and must zero it after use. Implementations do not cache the
/// secret.
/// </summary>
public interface IProviderSecretReader
{
    byte[]? Read();
}
