using System.Text.Json;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed class CharacterEstablishmentService(
    ISiteCharacterAccessGateway site, ICharacterEstablishmentStore store,
    IEnumerable<ICharacterEstablishmentPlanProvider> providers, TimeProvider clock)
{
    public async Task<CharacterEstablishmentResult> GetAsync(Guid characterId,
        CancellationToken cancellationToken = default)
    {
        var access = await site.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        var denied = Denied(access, characterId);
        if (denied is not null) return new(denied.Value);
        var receipt = await store.GetAsync(characterId, cancellationToken);
        return receipt is null
            ? new(CharacterEstablishmentStatus.NotRecorded, Issues: ["establishment-not-recorded"])
            : new(CharacterEstablishmentStatus.AlreadyEstablished, View(receipt));
    }

    public async Task<CharacterEstablishmentResult> EstablishAsync(Guid characterId,
        CharacterEstablishmentRequest request, CancellationToken cancellationToken = default)
    {
        var access = await site.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        var denied = Denied(access, characterId);
        if (denied is not null) return new(denied.Value);
        if (!access.Character!.AllowsOrdinaryEditingByLifecycle)
            return new(CharacterEstablishmentStatus.ArchivedReadOnly);
        if (!Valid(request)) return new(CharacterEstablishmentStatus.InvalidRequest);
        var previous = await store.GetAsync(characterId, cancellationToken);
        if (previous is not null) return Replay(previous, request);

        // Require one explicitly configured aggregate verifier. In particular,
        // an absent Life Experiences or custom-Origin authority implementation
        // can never be treated as an empty set of required grants.
        var available = providers.Take(2).ToArray();
        if (available.Length != 1)
            return new(CharacterEstablishmentStatus.VerificationUnavailable,
                Issues: ["establishment-verifier-unavailable"]);
        var verification = await available[0].VerifyAsync(access.Character, request, cancellationToken);
        if (verification.Plan is null || verification.Issues.Count != 0)
            return new(CharacterEstablishmentStatus.Blocked, Issues: verification.Issues);
        if (verification.Plan.CharacterId != characterId || verification.Plan.Request != request)
            return new(CharacterEstablishmentStatus.Conflict);
        // This is a bounded verified snapshot, not a distributed transaction
        // with Site or Core. The store rechecks all local revisions atomically.
        var fresh = await site.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        denied = Denied(fresh, characterId);
        if (denied is not null) return new(denied.Value);
        if (!fresh.Character!.AllowsOrdinaryEditingByLifecycle)
            return new(CharacterEstablishmentStatus.ArchivedReadOnly);
        return await store.CommitVerifiedAsync(verification.Plan, clock.GetUtcNow(), cancellationToken);
    }

    public static bool Valid(CharacterEstablishmentRequest? request)
    {
        if (request is null || request.RequestId == Guid.Empty ||
            request.ExpectedCharacterRevision < 0 || request.ExpectedOriginRevision < 0 ||
            request.ExpectedDraftRevision is < 1 ||
            (request.ExpectedOriginRevision == 0 && request.ExpectedDraftRevision is null))
            return false;
        try
        {
            return CharacterOriginDraftState.NormalizeRulesetId(request.RulesetId) == request.RulesetId &&
                CharacterOriginDraftState.NormalizeFingerprint(request.Fingerprint) is not null &&
                CharacterOriginDraftState.NormalizeFingerprint(request.Fingerprint) == request.Fingerprint;
        }
        catch (ArgumentException) { return false; }
    }

    public static CharacterEstablishmentView View(CharacterEstablishmentReceipt receipt) =>
        new(receipt.RequestId, receipt.CommittedCharacterRevision,
            receipt.CommittedOriginRevision,
            JsonSerializer.Deserialize<string[]>(receipt.DeferredContentJson) ?? [],
            receipt.RecordedAt);

    public static CharacterEstablishmentResult Replay(CharacterEstablishmentReceipt previous,
        CharacterEstablishmentRequest request) =>
        previous.RequestId != request.RequestId
            ? new(CharacterEstablishmentStatus.AlreadyEstablished, View(previous))
            : JsonSerializer.Deserialize<CharacterEstablishmentRequest>(previous.RequestJson) == request
                ? new(CharacterEstablishmentStatus.AlreadyApplied, View(previous))
                : new(CharacterEstablishmentStatus.Conflict);

    private static CharacterEstablishmentStatus? Denied(SiteCharacterAccessResult access, Guid id) =>
        access.Status switch
        {
            SiteCharacterAccessStatus.NotFoundOrNotOwned => CharacterEstablishmentStatus.NotFoundOrNotOwned,
            SiteCharacterAccessStatus.Unauthenticated => CharacterEstablishmentStatus.Unauthenticated,
            SiteCharacterAccessStatus.Authorized when access.Character?.CharacterId == id => null,
            _ => CharacterEstablishmentStatus.ProjectionUnavailable
        };
}
