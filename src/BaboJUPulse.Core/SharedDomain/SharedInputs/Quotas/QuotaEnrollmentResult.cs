namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The result of an explicit account enrollment or rebind. A failure uses the same
/// provider-independent categories as a quota read.
/// </summary>
public sealed class QuotaEnrollmentResult
{
    private QuotaEnrollmentResult(QuotaEnrollment? enrollment, QuotaReadFailure? failure)
    {
        Enrollment = enrollment;
        Failure = failure;
    }

    public QuotaEnrollment? Enrollment { get; }

    public QuotaReadFailure? Failure { get; }

    public bool IsSuccess => Enrollment is not null;

    public static QuotaEnrollmentResult Success(QuotaEnrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        return new QuotaEnrollmentResult(enrollment, null);
    }

    public static QuotaEnrollmentResult Failed(QuotaReadFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return new QuotaEnrollmentResult(null, failure);
    }

    public static QuotaEnrollmentResult MissingProviderSecret { get; } =
        new(null, new QuotaReadFailure(QuotaFailureKind.BindingUnavailable));
}
