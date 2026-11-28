using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Site;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// The only browser-submitted establishment input. Native grants, installation
/// state, participant plans and authority evidence are never request fields.
/// </summary>
public sealed record CharacterEstablishmentRequest(
    Guid RequestId, long ExpectedCharacterRevision, long ExpectedOriginRevision,
    long? ExpectedDraftRevision, string RulesetId, string Fingerprint);

public enum CharacterEstablishmentStatus
{
    Applied, AlreadyApplied, AlreadyEstablished, Conflict, Blocked,
    VerificationUnavailable, Unauthenticated, NotFoundOrNotOwned,
    ProjectionUnavailable, ArchivedReadOnly, SheetNotInitialized, InvalidRequest, NotRecorded
}

public sealed record CharacterEstablishmentView(
    Guid RequestId, long CommittedCharacterRevision, long CommittedOriginRevision,
    IReadOnlyList<string> DeferredContent, DateTimeOffset EstablishedAt);

public sealed record CharacterEstablishmentResult(
    CharacterEstablishmentStatus Status, CharacterEstablishmentView? Receipt = null,
    IReadOnlyList<string>? Issues = null);

/// <summary>
/// Server-owned exact source/revision plan for one transactional participant.
/// The writer must reload and validate its own source token under the root
/// transaction; a JSON payload does not independently establish authority.
/// </summary>
public sealed record VerifiedEstablishmentParticipantPlan(
    string ParticipantId, string SourceRevision, string PayloadJson);

/// <summary>
/// Produced only by the aggregate verification provider after confirming
/// creation eligibility, native mandatory requirements and current authority.
/// DeferredContent is limited to genuinely unpublished nonmandatory systems;
/// mandatory unresolved requirements must instead yield a blocked review.
/// </summary>
public sealed record VerifiedCharacterEstablishmentPlan(
    Guid CharacterId, CharacterEstablishmentRequest Request,
    VerifiedOriginPersistenceCommand? InitialOrigin,
    IReadOnlyList<VerifiedEstablishmentParticipantPlan> Participants,
    IReadOnlyList<string> DeferredContent);

public sealed record CharacterEstablishmentVerification(
    VerifiedCharacterEstablishmentPlan? Plan, IReadOnlyList<string> Issues);

/// <summary>
/// Workstream integration boundary. The provider revalidates the complete
/// supported build and composes independently verified participant plans. No
/// production fallback may infer eligibility from Site Active or a saved draft.
/// </summary>
public interface ICharacterEstablishmentPlanProvider
{
    Task<CharacterEstablishmentVerification> VerifyAsync(
        SiteCharacterProjection character, CharacterEstablishmentRequest request,
        CancellationToken cancellationToken = default);
}
