using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public enum AddAccountStep
{
    NotStarted,
    Choosing,
    Enrolling,
    Completed,
    Canceled,
}

/// <summary>
/// Pure navigation state for one Add account invocation. Back returns to the chooser while
/// preserving the selected provider; Confirm and Cancel finish the invocation and guard
/// against reopening or duplicate transitions.
/// </summary>
public sealed class AddAccountSessionState
{
    public AddAccountStep Step { get; private set; } = AddAccountStep.NotStarted;

    public ProviderId? SelectedProvider { get; private set; }

    public bool IsChoosing => Step == AddAccountStep.Choosing;

    public bool IsEnrolling => Step == AddAccountStep.Enrolling;

    public bool IsActive => IsChoosing || IsEnrolling;

    public void Start()
    {
        if (Step != AddAccountStep.NotStarted)
        {
            throw new InvalidOperationException("The Add account session has already started.");
        }

        Step = AddAccountStep.Choosing;
    }

    public bool Continue(ProviderId providerId)
    {
        if (Step != AddAccountStep.Choosing || string.IsNullOrWhiteSpace(providerId.Value))
        {
            return false;
        }

        SelectedProvider = providerId;
        Step = AddAccountStep.Enrolling;
        return true;
    }

    public bool Back()
    {
        if (Step != AddAccountStep.Enrolling)
        {
            return false;
        }

        Step = AddAccountStep.Choosing;
        return true;
    }

    public bool Complete()
    {
        if (Step != AddAccountStep.Enrolling)
        {
            return false;
        }

        Step = AddAccountStep.Completed;
        return true;
    }

    public bool Cancel()
    {
        if (!IsActive)
        {
            return false;
        }

        Step = AddAccountStep.Canceled;
        return true;
    }

    public int ResolveChooserIndex(IReadOnlyList<ProviderEnrollmentPresentation> options) =>
        EnrollmentPresentation.FindInitialSelectionIndex(options, SelectedProvider);
}
