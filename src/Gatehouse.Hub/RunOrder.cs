namespace Gatehouse.Hub;

/// <summary>
/// The order of the runs of one card (finding F29, 12 Nov 2026; spoke-design decision 39). The
/// latest assessment of a card is the run of its latest sending: the run that was started at
/// the highest revision of the card. The history of the card decides, not the clock of the hub.
/// When the events of two sendings reach the hub out of their order, or so close together that
/// both records are made in the same instant, the record of the earlier sending can be the one
/// that was made last, and it is still the earlier sending. Two runs of one revision are the
/// same sending judged twice, with another prompt version: the one whose record was made last
/// is the later of the two. An evaluation run tested a prompt or a snapshot and was never in
/// front of anyone, so it is not among the runs of a card that a person decides on.
/// </summary>
public static class RunOrder
{
    public static RunRecord[] LatestFirst(IEnumerable<RunRecord> runsOfCard) =>
        [.. runsOfCard
            .Where(run => run.evaluation is null)
            .OrderByDescending(run => run.revision)
            .ThenByDescending(run => run.createdAt)
            .ThenByDescending(run => run.id, StringComparer.Ordinal)];
}
