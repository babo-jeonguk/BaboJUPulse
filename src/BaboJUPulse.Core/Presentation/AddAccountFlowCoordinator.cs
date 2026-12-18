using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public enum EnrollmentExit
{
    Cancel,
    Back,
    Confirm,
}

public sealed record AddAccountProviderAvailability(
    IReadOnlyList<ProviderEnrollmentPresentation> EligibleProviders,
    string? UnavailableMessage,
    bool IsReadOnlyCollection);

public interface IAddAccountEnrollmentDraft
{
    EnrollmentExit Show();

    void Cleanup();
}

public interface IAddAccountFlowHost
{
    Task<AddAccountProviderAvailability> GetAvailabilityAsync(CancellationToken cancellationToken);

    void ShowUnavailable(AddAccountProviderAvailability availability);

    ProviderId? ShowChooser(
        IReadOnlyList<ProviderEnrollmentPresentation> eligibleProviders,
        ProviderId? rememberedProvider);

    IAddAccountEnrollmentDraft CreateEnrollmentDraft(ProviderId providerId);

    Task EnrollAsync(
        ProviderId providerId,
        IAddAccountEnrollmentDraft draft,
        CancellationToken cancellationToken);
}

/// <summary>
/// Orchestrates one Add account invocation: refreshes provider eligibility before every
/// chooser and before enrollment, keeps one draft per visited provider, preserves the
/// selected provider only while still eligible, and cleans up each visited draft once.
/// Enrollment writes occur only after an explicit Confirm.
/// </summary>
public static class AddAccountFlowCoordinator
{
    public static async Task RunAsync(
        IAddAccountFlowHost host,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        var drafts = new Dictionary<string, IAddAccountEnrollmentDraft>(StringComparer.Ordinal);
        try
        {
            ProviderId? remembered = null;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var availability = await host
                    .GetAvailabilityAsync(cancellationToken)
                    .ConfigureAwait(true);
                cancellationToken.ThrowIfCancellationRequested();
                if (availability.EligibleProviders.Count == 0)
                {
                    host.ShowUnavailable(availability);
                    return;
                }

                var effectiveRemembered = remembered is { } rememberedId &&
                    Contains(availability.EligibleProviders, rememberedId)
                        ? remembered
                        : null;
                var selected = host.ShowChooser(
                    availability.EligibleProviders,
                    effectiveRemembered);
                if (selected is null)
                {
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                var refreshed = await host
                    .GetAvailabilityAsync(cancellationToken)
                    .ConfigureAwait(true);
                cancellationToken.ThrowIfCancellationRequested();
                if (refreshed.EligibleProviders.Count == 0)
                {
                    host.ShowUnavailable(refreshed);
                    return;
                }

                if (!Contains(refreshed.EligibleProviders, selected.Value))
                {
                    remembered = selected;
                    continue;
                }

                remembered = selected;
                var draft = GetOrCreateDraft(drafts, host, selected.Value);
                var exit = draft.Show();
                if (exit == EnrollmentExit.Back)
                {
                    continue;
                }

                if (exit == EnrollmentExit.Confirm)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await host
                        .EnrollAsync(selected.Value, draft, cancellationToken)
                        .ConfigureAwait(true);
                }

                return;
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            foreach (var draft in drafts.Values)
            {
                draft.Cleanup();
            }

            drafts.Clear();
        }
    }

    private static IAddAccountEnrollmentDraft GetOrCreateDraft(
        Dictionary<string, IAddAccountEnrollmentDraft> drafts,
        IAddAccountFlowHost host,
        ProviderId providerId)
    {
        if (drafts.TryGetValue(providerId.Value, out var existing))
        {
            return existing;
        }

        var draft = host.CreateEnrollmentDraft(providerId);
        drafts.Add(providerId.Value, draft);
        return draft;
    }

    private static bool Contains(
        IReadOnlyList<ProviderEnrollmentPresentation> providers,
        ProviderId providerId)
    {
        for (var index = 0; index < providers.Count; index++)
        {
            if (providers[index].ProviderId == providerId)
            {
                return true;
            }
        }

        return false;
    }
}
