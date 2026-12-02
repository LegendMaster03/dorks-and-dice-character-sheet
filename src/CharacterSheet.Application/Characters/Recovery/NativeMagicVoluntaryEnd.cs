using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed record NativeMagicVoluntaryEndIntent(Guid RequestId, string OccurrenceId,
    long ExpectedRevision, long ExpectedScopeRevision);
public sealed record NativeMagicVoluntaryEndView(string Status, long? Revision = null,
    long? ScopeRevision = null, IReadOnlyList<string>? OccurrenceIds = null);
public static class NativeMagicVoluntaryEnd
{
    // Only an owner's actual decision to end their own reviewed concentration
    // commitment is supported. Other termination policies, elapsed time,
    // damage, interruption and external targets require different evidence.
    public static string EventId(Guid requestId) => "native-voluntary-end:" + requestId.ToString("D");

    public static IReadOnlyList<string> Eligible(CharacterMagicLifecycleState scope,
        string characterId, string fingerprint, IReadOnlySet<string> reviewedPolicies)
    {
        if (scope.ScopeId != characterId || scope.Fingerprint != fingerprint ||
            scope.RulesetId != "first-party-001") return [];
        scope.EncodeStored();
        return scope.Occurrences.Where(o => Commitment(o, characterId, reviewedPolicies) is not null)
            .Select(o => o.Id).ToArray();
    }

    private static CharacterMagicMaintenance? Commitment(CharacterMagicOccurrence occurrence,
        string characterId, IReadOnlySet<string> reviewedPolicies)
    {
        if (occurrence.Phase is not (CharacterMagicEffectPhase.Active or CharacterMagicEffectPhase.Suppressed) ||
            occurrence.CasterId != characterId || occurrence.RecipientIds is not { Length: 1 } ||
            occurrence.RecipientIds[0] != characterId || occurrence.Maintenance.Length != 1)
            return null;
        var commitment = occurrence.Maintenance[0];
        return commitment.Kind == 0 && commitment.ResponsibleActorId == characterId &&
            reviewedPolicies.Contains(commitment.PolicyId) ? commitment : null;
    }

    public static VerifiedMagicLifecycleCommand? Prepare(CharacterStateView saved, string ownerId,
        string fingerprint, CharacterMagicLifecycleState scope, NativeMagicVoluntaryEndIntent intent,
        IReadOnlySet<string> reviewedPolicies)
    {
        if (saved.ReadOnly || saved.MutationRevision != intent.ExpectedRevision ||
            intent.ExpectedRevision < 0 || intent.RequestId == Guid.Empty ||
            intent.ExpectedScopeRevision != scope.Revision ||
            !Guid.TryParseExact(ownerId, "D", out var actor) || actor == Guid.Empty ||
            !Eligible(scope, saved.CharacterId.ToString("D"), fingerprint, reviewedPolicies)
                .Contains(intent.OccurrenceId, StringComparer.Ordinal))
            return null;
        var occurrence = scope.Occurrences.Single(o => o.Id == intent.OccurrenceId);
        var commitment = Commitment(occurrence, scope.ScopeId, reviewedPolicies)!;
        // Stable intent identity plus the actual authenticated owner. The
        // signed root envelope independently binds the complete prior state.
        return new(EventId(intent.RequestId), scope.Revision, VerifiedMagicLifecycleKind.VoluntaryEnd,
            scope.Tick, scope.ScopeId, commitment.PolicyId, TargetId: occurrence.Id,
            MaintenanceId: commitment.Id, EvidenceId: "owner:" + actor.ToString("D") + ":" + intent.RequestId.ToString("D"));
    }
}
