using System.Globalization;
using System.Security.Cryptography;
using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// The attestations among the files of a card, read at an assessment (essential outcome 4D;
/// 12 Nov 2026; docs/evidence-and-measures-design.md, section 4.9). An attestation is the word
/// of a person about one requirement: a file whose name ends with ".attestation.json". It is
/// collected like every other file of the card, so it has a hash, a copy in the evidence store,
/// and a person who attached it.
///
/// The file says what is attested and until when. Everything else comes from the card and
/// never from the file: who attests is the person who attached it, when is the moment it was
/// attached, and on what is the registration as it stood at that revision. So an attestation
/// counts only while five things hold. A named person attached it, and not Gatehouse's own
/// identity. It names the system of this card. It is about a requirement this assessment
/// judged, in the wording it judged. Its last day has not passed, and is not further away
/// than an attestation may hold. And the registration is still the one it was made on.
/// Anything else is said on the record, with the reason: nothing is silent.
///
/// This desk reads the hub's own copy of each file, never the card's bytes again. A copy that
/// no longer has the hash of its name stops the run. No model reads an attestation, and the
/// desk changes no result: a reviewer who accepts one gives the finding another result with a
/// reason, on its work item.
/// </summary>
public sealed class AttestationDesk(IWorkItemGate gate, IEvidenceStore evidence)
{
    public const string Nobody =
        "The history of the card does not say who attached this file, or when. " +
        "An attestation is the word of a named person on a day, so this one does not count.";

    public const string ByGatehouse = "The file was attached by Gatehouse's own identity. Only a person attests.";

    public static string AnotherSystem(long named, long card) =>
        $"It is about work item {named.ToString(CultureInfo.InvariantCulture)}, and this is the card of work item {card.ToString(CultureInfo.InvariantCulture)}. " +
        "An attestation counts only on the card of the system it names.";

    public static string NotJudged(string requirement) =>
        $"This assessment judged no requirement with the id {requirement}. The id of a requirement is on its finding.";

    public static string AnotherWording(string requirement, string judged) =>
        $"It is about {requirement}, and this assessment judged {judged}: the wording of the requirement changed. " +
        "To attest to the requirement as it is worded now, attach the statement again, with that id.";

    public static string HoldsTooLong(DateOnly validUntil, DateOnly attachedOn) =>
        $"It says it holds until {Day(validUntil)}, more than {AttestationFile.ValidDaysAtMost} days after it was attached on {Day(attachedOn)}. " +
        "An attestation holds for a year at most. After that a person attests again.";

    public static string Ended(DateOnly validUntil, DateOnly asOf) =>
        $"It held until {Day(validUntil)}, and the system was assessed on {Day(asOf)}.";

    public static string RegistrationChanged(int revision) =>
        $"The registration was changed after this file was attached, at revision {revision} of the card. " +
        "An attestation is about the system as it was described on that day. " +
        "To attest to the system as it is described now, attach the statement again.";

    /// <summary>
    /// The attestations of the card of this run, in the order of its files. judged gives, for
    /// the id of each requirement the run judged, the finding of the run for it. The day of the
    /// assessment is the day the run was made, by the clock of the hub in UTC, so a run that is
    /// resumed gives the same answers.
    /// </summary>
    public async Task<IReadOnlyList<AttestationDoc>> ReadAsync(
        RunRecord run, Registration registration, IReadOnlyList<ArtefactDoc> artefacts,
        IReadOnlyDictionary<string, string> judged, CancellationToken cancellationToken)
    {
        var asOf = DateOnly.FromDateTime(run.createdAt.UtcDateTime);
        var assessed = ApprovalBinding.RegistrationSha256(registration);
        // The registration as it stood at a revision of the card, asked once for each revision.
        var stoodAt = new Dictionary<int, string>();
        var attestations = new List<AttestationDoc>();
        foreach (var artefact in artefacts.Where(artefact => AttestationFile.IsAttestationFile(artefact.name)))
        {
            var named = new AttestationDoc(
                artefact.attachmentId, artefact.name, artefact.sha256, null, null, null,
                artefact.attachedBy, artefact.attachedByKind, artefact.attachedAt, artefact.attachedAtRevision, null, null);
            if (artefact.sha256 is null)
            {
                attestations.Add(named with { notCounted = MeasureDesk.NoCopy(artefact.notCollected) });
                continue;
            }

            var bytes = await evidence.ReadBytesAsync(ArtefactDesk.BlobName(artefact.sha256), cancellationToken);
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (hash != artefact.sha256)
            {
                throw new InvalidOperationException(
                    $"The copy of {artefact.name} in the evidence store, {ArtefactDesk.BlobName(artefact.sha256)}, has the hash {hash}. " +
                    "A copy that does not have the hash of its name is never read: compare it with the file on the card before anything else.");
            }

            var (file, problem) = AttestationFile.Parse(bytes);
            if (file is null)
            {
                attestations.Add(named with { notCounted = Capital(problem!) });
                continue;
            }

            var read = named with
            {
                requirement = file.Requirement,
                statement = file.Statement,
                validUntil = Day(file.ValidUntil),
                // A statement about another system stands beside no finding of this one.
                findingId = file.System == run.workItemId ? judged.GetValueOrDefault(file.Requirement) : null,
            };
            attestations.Add(read with { notCounted = await WhyNotAsync(run, file, artefact, read.findingId, judged, asOf, assessed, stoodAt, cancellationToken) });
        }

        return attestations;
    }

    /// <summary>Why an attestation that was read does not count, or null when it does. The
    /// first reason that holds is the one that is said: who, then the system, then the
    /// requirement, then the days, then the registration. The card is asked only for an
    /// attestation that got that far.</summary>
    private async Task<string?> WhyNotAsync(
        RunRecord run, AttestationFile file, ArtefactDoc artefact, string? findingId,
        IReadOnlyDictionary<string, string> judged, DateOnly asOf, string assessed,
        Dictionary<int, string> stoodAt, CancellationToken cancellationToken)
    {
        // A revision below 1 is not one of the card: asked for, it would give the card as it stands now.
        if (artefact.attachedBy is null || artefact.attachedAt is not { } attachedAt
            || artefact.attachedAtRevision is not { } revision || revision < 1)
        {
            return Nobody;
        }

        // The same rule as for an approval: the hub's own identity decides nothing and says nothing.
        if (string.Equals(artefact.attachedBy.name, HubAudit.Actor, StringComparison.OrdinalIgnoreCase))
        {
            return ByGatehouse;
        }

        if (file.System != run.workItemId)
        {
            return AnotherSystem(file.System, run.workItemId);
        }

        if (findingId is null)
        {
            var name = MeasureEvaluation.RequirementName(file.Requirement);
            var worded = judged.Keys
                .Where(id => MeasureEvaluation.RequirementName(id) == name)
                .Order(StringComparer.Ordinal)
                .FirstOrDefault();
            return worded is null ? NotJudged(file.Requirement) : AnotherWording(file.Requirement, worded);
        }

        var attachedOn = DateOnly.FromDateTime(attachedAt.UtcDateTime);
        if (file.ValidUntil.DayNumber > attachedOn.DayNumber + AttestationFile.ValidDaysAtMost)
        {
            return HoldsTooLong(file.ValidUntil, attachedOn);
        }

        if (file.ValidUntil.DayNumber < asOf.DayNumber)
        {
            return Ended(file.ValidUntil, asOf);
        }

        if (!stoodAt.TryGetValue(revision, out var then))
        {
            then = ApprovalBinding.RegistrationSha256((await gate.GetCardAsync(run.workItemId, revision, cancellationToken)).Registration);
            stoodAt[revision] = then;
        }

        return then == assessed ? null : RegistrationChanged(revision);
    }

    /// <summary>
    /// The attestations of a run that counted when it was assessed and whose last day is before
    /// <paramref name="day"/>: the word of a person that stood behind the assessment and no
    /// longer does. The last day itself still holds. An attestation that never counted was
    /// never shown as counting, so it is not among them. One that counted and names no day that
    /// can be read is taken as ended: nothing is held up on a guess. The record must be the
    /// whole one: the list of the runs of a card does not hold the attestations.
    /// </summary>
    public static IReadOnlyList<AttestationDoc> EndedBy(RunRecord whole, DateOnly day) =>
    [
        .. (whole.attestations ?? []).Where(attestation =>
            attestation.notCounted is null
            && (!DateOnly.TryParseExact(attestation.validUntil, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var until)
                || until.DayNumber < day.DayNumber)),
    ];

    /// <summary>The attestations that ended, in words: the requirement of each and its last day.
    /// No statement and no name of a person or a file.</summary>
    public static string InWords(IReadOnlyList<AttestationDoc> ended) =>
        string.Join(", ", ended.Select(attestation => $"the one for {attestation.requirement} held until {attestation.validUntil}"));

    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Capital(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..];
}
