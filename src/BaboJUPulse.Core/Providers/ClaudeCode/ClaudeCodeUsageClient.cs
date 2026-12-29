using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// Asks one short-lived Claude Code process for its usage and closes it. No message goes
/// to a model. Ported from TasteCode (Apache-2.0) at 4d0479b, cli-runtime.ts and
/// limits.ts, with the empty working folder of rex-pack (MIT) and the disabled hooks and
/// sign-in failure text of conduit (MIT); see THIRD_PARTY_NOTICES.md.
/// </summary>
internal sealed partial class ClaudeCodeUsageClient
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    private readonly string _executablePath;
    private readonly string _configDirectory;
    private readonly TimeSpan _timeout;

    internal ClaudeCodeUsageClient(
        string executablePath,
        string configDirectory,
        TimeSpan? timeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        _executablePath = executablePath;
        _configDirectory = configDirectory;
        _timeout = timeout ?? DefaultTimeout;
    }

    internal async Task<JsonElement> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var workingDirectory = Directory.CreateTempSubdirectory("babojupulse-claude-");
        try
        {
            return await ReadInAsync(workingDirectory.FullName, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Delete(workingDirectory);
        }
    }

    private async Task<JsonElement> ReadInAsync(
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        using var process = ClaudeCodeProcess.Start(
            _executablePath,
            _configDirectory,
            workingDirectory);
        Task? streams = null;
        ClaudeCodeRequestException refusal;
        string errorText;
        try
        {
            var conversation = new ClaudeCodeConversation(process);
            streams = conversation.RunAsync();
            try
            {
                return await conversation.Usage.WaitAsync(_timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException exception)
            {
                throw new ClaudeCodeUsageException(
                    QuotaFailureKind.Transient,
                    "The Claude Code usage request timed out.",
                    exception);
            }
            catch (ClaudeCodeRequestException exception)
            {
                refusal = exception;
            }
        }
        finally
        {
            // The only close of the read. A refusal is classified after it, because the
            // process can explain itself on stderr while it closes.
            errorText = await process.CloseAsync(streams).ConfigureAwait(false);
        }

        throw CreateFailure(refusal, errorText);
    }

    private static ClaudeCodeUsageException CreateFailure(
        ClaudeCodeRequestException exception,
        string errorText)
    {
        // The process text stays here: neither the message nor the inner exception of the
        // reported failure may carry it.
        return SignInFailure().IsMatch($"{exception.Message}\n{errorText}")
            ? new ClaudeCodeUsageException(
                QuotaFailureKind.AuthRequired,
                "Claude Code is not signed in for this folder.")
            : new ClaudeCodeUsageException(
                QuotaFailureKind.Transient,
                "The Claude Code usage request failed.");
    }

    private static void Delete(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An empty folder left in the temporary directory does not affect the read.
        }
    }

    [GeneratedRegex(
        "not logged in|not authenticated|login required|please log in|please run /login|authentication failed|authentication_error|invalid_api_key|invalid (?:oauth |authentication )?(?:token|credentials)|unauthorized",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SignInFailure();
}
