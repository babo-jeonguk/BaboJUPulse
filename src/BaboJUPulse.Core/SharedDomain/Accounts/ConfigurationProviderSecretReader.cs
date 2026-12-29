namespace BaboJUPulse.Core.SharedDomain.Accounts;

internal sealed class ConfigurationProviderSecretReader : IProviderSecretReader
{
    private readonly Func<AccountConfiguration, byte[]?>? _reader;
    private readonly AccountConfiguration _configuration;

    internal ConfigurationProviderSecretReader(
        AccountConfiguration configuration,
        Func<AccountConfiguration, byte[]?>? reader)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        _reader = reader;
    }

    public byte[]? Read() => _reader?.Invoke(_configuration);
}
