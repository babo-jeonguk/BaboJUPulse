namespace BaboJUPulse.Core.Presentation.Enrollment;

public enum EnrollmentReadinessState
{
    ResolveError,
    CompleteRequiredFields,
    ConsentRequired,
    ReadyToAdd,
    ReadyToRebind,
}

public enum EnrollmentStatusTone
{
    Error,
    Pending,
    Ready,
}

public readonly record struct EnrollmentReadiness(
    EnrollmentReadinessState State,
    string Caption,
    EnrollmentStatusTone Tone,
    bool CanConfirm);

/// <summary>
/// Computes the enrollment footer caption and primary-action availability. Precedence is
/// error, then required fields, then consent, then ready; the enrollment service validation
/// remains authoritative when the user confirms.
/// </summary>
public static class EnrollmentReadinessEvaluator
{
    public static EnrollmentReadiness Evaluate(
        bool hasError,
        bool hasRequiredFields,
        bool hasConsent,
        bool isRebind)
    {
        if (hasError)
        {
            return new EnrollmentReadiness(
                EnrollmentReadinessState.ResolveError,
                "Resolve error",
                EnrollmentStatusTone.Error,
                CanConfirm: false);
        }

        if (!hasRequiredFields)
        {
            return new EnrollmentReadiness(
                EnrollmentReadinessState.CompleteRequiredFields,
                "Complete required fields",
                EnrollmentStatusTone.Pending,
                CanConfirm: false);
        }

        if (!hasConsent)
        {
            return new EnrollmentReadiness(
                EnrollmentReadinessState.ConsentRequired,
                "Consent required",
                EnrollmentStatusTone.Pending,
                CanConfirm: false);
        }

        return isRebind
            ? new EnrollmentReadiness(
                EnrollmentReadinessState.ReadyToRebind,
                "Ready to rebind",
                EnrollmentStatusTone.Ready,
                CanConfirm: true)
            : new EnrollmentReadiness(
                EnrollmentReadinessState.ReadyToAdd,
                "Ready to add",
                EnrollmentStatusTone.Ready,
                CanConfirm: true);
    }
}
