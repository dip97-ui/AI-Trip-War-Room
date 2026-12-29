using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Services;

namespace TripWarRoom.Infrastructure;

/// <summary>
/// The shipped answer generator: it composes the reply from the retrieved venue records only, so the
/// concierge cannot invent a venue, price or opening hour (PRD 6.2 acceptance criteria).
/// The <see cref="IConciergeAnswerGenerator"/> port is what an LLM-backed implementation would
/// replace; the concierge validates any generator's citations before it returns an answer.
/// </summary>
public sealed class DeterministicAnswerGenerator : IConciergeAnswerGenerator
{
    public Task<GroundedAnswer> ComposeAsync(ConciergeContext context, CancellationToken ct = default) =>
        Task.FromResult(GroundedAnswerTemplates.Compose(context));
}
