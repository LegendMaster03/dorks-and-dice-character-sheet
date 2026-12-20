using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CharacterSheet.Infrastructure.Persistence;

/// <summary>
/// A narrow PostgreSQL compare-and-swap boundary, not a rules authorizer.
/// The initiating application service must first verify the complete Origin
/// result, authenticated ownership, campaign permissions and event evidence.
/// </summary>
public sealed class PostgresCharacterAuthorizedOriginStore(CharacterSheetDbContext db)
    : ICharacterAuthorizedOriginStore
{
    public Task<CharacterAuthorizedOriginState?> GetAsync(Guid characterId,
        CancellationToken cancellationToken = default) =>
        db.AuthorizedOrigins.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CharacterId == characterId, cancellationToken);

    public async Task<IReadOnlyList<CharacterOriginEventReceipt>> GetEventsAsync(
        Guid characterId, CancellationToken cancellationToken = default) =>
        await db.OriginEventReceipts.AsNoTracking()
            .Where(x => x.CharacterId == characterId)
            .OrderBy(x => x.CommittedRevision)
            .ToArrayAsync(cancellationToken);

    public async Task<AuthorizedOriginStoreResult> CommitVerifiedAsync(
        VerifiedOriginPersistenceCommand command,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await ApplyWithinTransactionAsync(command, cancellationToken);
        if (result.Status == AuthorizedOriginStoreStatus.Applied)
            await transaction.CommitAsync(cancellationToken);
        return result;
    }

    // Reuse the same verified Origin writer inside the establishment transaction.
    // The caller owns commit/rollback. Never begin or commit a nested transaction.
    internal async Task<AuthorizedOriginStoreResult> ApplyWithinTransactionAsync(
        VerifiedOriginPersistenceCommand command, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("An active character transaction is required.");
        ArgumentNullException.ThrowIfNull(command);
        if (command.CharacterId == Guid.Empty ||
            command.ExpectedOriginRevision < 0 ||
            command.ExpectedOriginRevision == long.MaxValue ||
            command.ExpectedDraftRevision is < 1 ||
            command.ExpectedCharacterRevision is < 0)
            throw new ArgumentException("Invalid expected Origin or draft revision.", nameof(command));

        // Validate all input before beginning the database transaction. This
        // does not confer authority; callers must have verified the result.
        var verifiedShape = new CharacterAuthorizedOriginState(command.CharacterId, command.RulesetId,
            command.Fingerprint, command.ProfileJson,
            command.ExpectedDraftRevision, command.RecordedAt,
            command.EvaluatedProjectionJson, command.ConstructionEvidenceJson);
        _ = new CharacterOriginEventReceipt(command.CharacterId, command.EventId,
            command.ExpectedOriginRevision + 1, command.MethodRuleId, command.MethodId,
            command.AuthorizationKind, command.AuthorizationEvidenceId, command.RecordedAt,
            command.ApprovalActorUserId, command.ApprovalCampaignId,
            command.ApprovedDecisionsJson);

        // Lock the child and all verified donors in one deterministic order.
        // An Origin write locks its character root before touching the profile,
        // source draft, or receipt. The captured evidence must still match.
        if (command.ParentWitnesses is { Count: > 0 } parents)
        {
            var ids = parents.Select(p => p.ParentId).Append(command.CharacterId).Distinct().Order().ToArray();
            if (ids.Length != parents.Count + 1) return new(AuthorizedOriginStoreStatus.ParentOriginChanged);
            foreach (var id in ids)
                if (await db.CharacterSheets.FromSqlInterpolated(
                        $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {id} FOR UPDATE""")
                    .AsNoTracking().SingleOrDefaultAsync(cancellationToken) is null)
                    return new(AuthorizedOriginStoreStatus.ParentOriginChanged);

            foreach (var expected in parents)
            {
                var profile = await GetAsync(expected.ParentId, cancellationToken);
                var events = await GetEventsAsync(expected.ParentId, cancellationToken);
                var recipe = await db.CharacterOriginDrafts.AsNoTracking().SingleOrDefaultAsync(
                    x => x.CharacterId == expected.ParentId, cancellationToken);
                var evidence = expected.InitialEvidence;
                if (profile is null || profile.Revision != expected.OriginRevision ||
                    profile.SourceDraftRevision != evidence.SourceDraftRevision ||
                    profile.Fingerprint != evidence.OriginFingerprint ||
                    profile.UpdatedAt != evidence.OriginUpdatedAt ||
                    profile.RulesetId != command.RulesetId ||
                    !SameJson(profile.ProfileJson, expected.ProfileJson) ||
                    recipe is null || recipe.Revision != evidence.SourceDraftRevision ||
                    recipe.Fingerprint != evidence.DraftFingerprint ||
                    recipe.RulesetId != command.RulesetId ||
                    recipe.UpdatedAt != evidence.DraftUpdatedAt ||
                    !SameJson(recipe.ProposalJson, evidence.DraftProposalJson) ||
                    events.Count != 1 || events[0].EventId != evidence.ReceiptEventId ||
                    events[0].CreatedAt != evidence.ReceiptCreatedAt ||
                    events[0].CommittedRevision != expected.OriginRevision ||
                    events[0].MethodRuleId != "rule.creature-origination" ||
                    events[0].MethodId != "biological" ||
                    events[0].AuthorizationKind != "first-party" ||
                    events[0].AuthorizationEvidenceId != "native-catalog:" + evidence.OriginFingerprint ||
                    events[0].ApprovalActorUserId is not null || events[0].ApprovalCampaignId is not null ||
                    events[0].ApprovedDecisionsJson is not null)
                    return new(AuthorizedOriginStoreStatus.ParentOriginChanged);
            }
        }

        // Acquire the canonical character lock before any draft, snapshot, or
        // event locks. Species/Subspecies legacy writes take this same lock.
        // This also prevents a new initial Origin from being installed during
        // a concurrent legacy foundational-selection mutation.
        var lockedCharacter = await db.CharacterSheets
            .FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {command.CharacterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (lockedCharacter is null)
            return new(AuthorizedOriginStoreStatus.SheetNotInitialized);

        // An establishment plan may depend on more than the Origin draft.
        // Compare its character aggregate revision under the root lock, not
        // against the snapshot loaded before the delegated native evaluation.
        if (command.RequireCreationCandidate && !lockedCharacter.CreationCandidate)
            return new(AuthorizedOriginStoreStatus.CreationEligibilityConflict);
        if (command.ExpectedCharacterRevision is long expectedCharacterRevision &&
            lockedCharacter.MutationRevision != expectedCharacterRevision)
            return new(AuthorizedOriginStoreStatus.CharacterRevisionConflict);

        if (await db.Set<CharacterFoundationalRuleSelection>().AsNoTracking()
            .AnyAsync(selection =>
                selection.CharacterId == command.CharacterId &&
                (selection.Category == CharacterFoundationalSelectionCategory.Species ||
                 selection.Category == CharacterFoundationalSelectionCategory.Subspecies ||
                 selection.Category == CharacterFoundationalSelectionCategory.RaceSpecies),
                cancellationToken))
            return new(AuthorizedOriginStoreStatus.LegacyOriginSelectionConflict);

        if (command.ExpectedDraftRevision is long draftRevision)
        {
            // Lock the exact draft row until commit. A concurrent change to the
            // proposal cannot silently turn an older review into an active Origin.
            var draft = await db.CharacterOriginDrafts
                .FromSqlInterpolated($"""
                    SELECT * FROM character_origin_drafts
                    WHERE "CharacterId" = {command.CharacterId} FOR UPDATE
                    """)
                .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (draft is null || draft.Revision != draftRevision ||
                draft.RulesetId != command.RulesetId ||
                command.ExpectedDraftProposalJson is { } proposal &&
                    (draft.Fingerprint != command.Fingerprint || !SameJson(draft.ProposalJson, proposal)))
                return new(AuthorizedOriginStoreStatus.DraftRevisionConflict);
        }

        // Serialize revisions under a row lock, then append one immutable event.
        var state = await db.AuthorizedOrigins
            .FromSqlInterpolated($"""
                SELECT * FROM character_authorized_origins
                WHERE "CharacterId" = {command.CharacterId} FOR UPDATE
                """)
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);

        if (await db.OriginEventReceipts.AsNoTracking().AnyAsync(
            x => x.CharacterId == command.CharacterId && x.EventId == command.EventId,
            cancellationToken))
            return new(AuthorizedOriginStoreStatus.DuplicateEvent, state?.Revision);

        if (state is null && command.ExpectedOriginRevision != 0 ||
            state is not null && state.Revision != command.ExpectedOriginRevision)
            return new(AuthorizedOriginStoreStatus.OriginRevisionConflict, state?.Revision);

        var nextRevision = command.ExpectedOriginRevision + 1;
        if (state is null)
        {
            if (!await db.CharacterSheets.AsNoTracking().AnyAsync(
                x => x.CharacterId == command.CharacterId, cancellationToken))
                return new(AuthorizedOriginStoreStatus.SheetNotInitialized);
            // New origin and first receipt are inserted together. An external
            // writer racing this insert will lose to the PK/unique constraint.
            db.AuthorizedOrigins.Add(verifiedShape);
        }
        else
        {
            // ExecuteUpdate avoids previously tracked instances in a reused
            // request context overwriting an origin committed by another writer.
            // The revision predicate remains mandatory even after FOR UPDATE.
            var affected = await db.AuthorizedOrigins
                .Where(x => x.CharacterId == command.CharacterId &&
                    x.Revision == command.ExpectedOriginRevision)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(x => x.RulesetId, verifiedShape.RulesetId)
                    .SetProperty(x => x.Fingerprint, verifiedShape.Fingerprint)
                    .SetProperty(x => x.ProfileJson, verifiedShape.ProfileJson)
                    .SetProperty(x => x.EvaluatedProjectionJson, verifiedShape.EvaluatedProjectionJson)
                    .SetProperty(x => x.ConstructionEvidenceJson, verifiedShape.ConstructionEvidenceJson)
                    .SetProperty(x => x.SourceDraftRevision, verifiedShape.SourceDraftRevision)
                    .SetProperty(x => x.Revision, nextRevision)
                    .SetProperty(x => x.UpdatedAt, command.RecordedAt),
                    cancellationToken);
            if (affected != 1)
                return new(AuthorizedOriginStoreStatus.OriginRevisionConflict);
        }

        db.OriginEventReceipts.Add(new CharacterOriginEventReceipt(
            command.CharacterId, command.EventId, nextRevision,
            command.MethodRuleId, command.MethodId, command.AuthorizationKind,
            command.AuthorizationEvidenceId, command.RecordedAt,
            command.ApprovalActorUserId, command.ApprovalCampaignId,
            command.ApprovedDecisionsJson));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new(AuthorizedOriginStoreStatus.Applied, nextRevision);
        }
        catch (DbUpdateException error) when (
            error.InnerException is PostgresException postgres &&
            postgres.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            // A concurrent first commit can win without a preexisting row lock.
            // The losing transaction is disposed without publishing either row.
            db.ChangeTracker.Clear();
            return new(AuthorizedOriginStoreStatus.OriginRevisionConflict);
        }
    }
    private static bool SameJson(string a, string b)
    {
        using var left = System.Text.Json.JsonDocument.Parse(a);
        using var right = System.Text.Json.JsonDocument.Parse(b);
        return System.Text.Json.JsonElement.DeepEquals(left.RootElement, right.RootElement);
    }
}
