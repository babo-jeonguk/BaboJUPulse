namespace BaboJUPulse.Core.SharedDomain.Startup;

/// <summary>
/// Sanitized user-facing text for startup registration failures. Messages describe the
/// affected operation and the next safe action; they never include raw registry values,
/// user paths, exception text, or account data.
/// </summary>
public static class StartupRegistrationMessages
{
    public const string ConflictingEntry =
        "A startup entry uses the BaboJUPulse value name but does not point to a recognized BaboJUPulse executable. BaboJUPulse will not modify it. Resolve the entry manually in Windows Settings or Registry Editor, then reopen this window.";

    public const string VerificationUnavailable =
        "The startup registration change was not observed in the expected final state. Reopen Startup settings to inspect the current state.";

    public const string MutationUnchanged =
        "The startup registration could not be changed. The previous state is preserved; check permissions or Windows policy and try again.";

    public const string CanceledBeforeMutation =
        "The startup registration change was canceled before it was applied.";

    public const string StateChanged =
        "The startup registration changed after it was displayed. Review the current state, then try again.";

    public static string DescribeCommandFailure(StartupRegistrationCommandFailure? failure) => failure switch
    {
        StartupRegistrationCommandFailure.MissingExecutable =>
            "The running executable path is unavailable, so startup cannot be registered.",
        StartupRegistrationCommandFailure.InvalidCharacters =>
            "The running executable path contains characters that cannot be registered safely.",
        StartupRegistrationCommandFailure.NotAbsolute =>
            "The running executable path is not absolute, so startup cannot be registered.",
        StartupRegistrationCommandFailure.NotCanonical =>
            "The running executable path is not in a canonical form, so startup cannot be registered.",
        StartupRegistrationCommandFailure.UnsupportedPathForm =>
            "The running executable path uses an unsupported or ambiguous Windows path form, such as a UNC, device-namespace, stream, or reserved-device name.",
        StartupRegistrationCommandFailure.UnsupportedExecutable =>
            "The running process is not the BaboJUPulse apphost, so startup cannot be registered.",
        StartupRegistrationCommandFailure.TooLong =>
            "The startup command line would exceed the documented 260-character limit.",
        _ => "The running executable path cannot be used for startup registration.",
    };

    public static string DescribeUnavailable(StartupRegistrationFailure? failure) => failure switch
    {
        StartupRegistrationFailure.AccessDenied =>
            "Startup registration cannot be read or changed because Windows denied access. Check permissions or policy, then try again.",
        StartupRegistrationFailure.UnsupportedPlatform =>
            "Startup registration is available only on Windows.",
        StartupRegistrationFailure.ExecutableUnavailable =>
            "The running executable path cannot be used for startup registration.",
        _ =>
            "Startup registration could not be read or changed. Check permissions or Windows policy, then try again.",
    };
}
