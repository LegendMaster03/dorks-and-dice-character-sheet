using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.Infrastructure.Persistence;

/// <summary>
/// A participant may stage only its independently verified, revision-checked
/// mutations on the provided context. It must never commit a transaction,
/// change character identity, or invoke an independently committing service.
/// Returning false or throwing rolls back the entire establishment.
/// </summary>
public interface ICharacterEstablishmentParticipantWriter
{
    string ParticipantId { get; }
    Task<bool> StageAsync(CharacterSheetDbContext db, Guid characterId,
        CharacterEstablishmentRequest request, VerifiedEstablishmentParticipantPlan plan,
        CancellationToken cancellationToken);
}

public sealed class PostgresCharacterEstablishmentStore(
    CharacterSheetDbContext db, IEnumerable<ICharacterEstablishmentParticipantWriter> writers)
    : ICharacterEstablishmentStore
{
    public Task<CharacterEstablishmentReceipt?> GetAsync(Guid characterId,
        CancellationToken cancellationToken = default) =>
        db.EstablishmentReceipts.AsNoTracking().SingleOrDefaultAsync(
            item => item.CharacterId == characterId, cancellationToken);

    public async Task<CharacterEstablishmentResult> CommitVerifiedAsync(
        VerifiedCharacterEstablishmentPlan plan, DateTimeOffset recordedAt,
        CancellationToken cancellationToken = default)
    {
        var request = plan.Request;
        if (plan.CharacterId == Guid.Empty || !CharacterEstablishmentService.Valid(request) ||
            (request.ExpectedOriginRevision == 0) != (plan.InitialOrigin is not null) ||
            plan.Participants.Any(p => string.IsNullOrWhiteSpace(p.ParticipantId) ||
                string.IsNullOrWhiteSpace(p.SourceRevision) || string.IsNullOrWhiteSpace(p.PayloadJson)) ||
            plan.Participants.Select(p => p.ParticipantId).Distinct(StringComparer.Ordinal).Count() != plan.Participants.Count ||
            plan.DeferredContent.Any(string.IsNullOrWhiteSpace))
            return new(CharacterEstablishmentStatus.InvalidRequest);
        if (plan.InitialOrigin is { } initial &&
            (initial.CharacterId != plan.CharacterId || initial.ExpectedOriginRevision != 0 ||
             initial.ExpectedDraftRevision != request.ExpectedDraftRevision ||
             initial.ExpectedCharacterRevision != request.ExpectedCharacterRevision ||
             initial.RulesetId != request.RulesetId || initial.Fingerprint != request.Fingerprint))
            return new(CharacterEstablishmentStatus.Conflict);

        var registered = writers.ToArray();
        // Match PostgreSQL timestamp precision so successful retries return
        // the same durable receipt as the initial response.
        recordedAt = new DateTimeOffset(recordedAt.UtcTicks -
            recordedAt.UtcTicks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var committed = false;
        try
        {
            var root = await db.CharacterSheets.FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {plan.CharacterId} FOR UPDATE""")
                .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (root is null) return new(CharacterEstablishmentStatus.SheetNotInitialized);
            var previous = await GetAsync(plan.CharacterId, cancellationToken);
            if (previous is not null) return CharacterEstablishmentService.Replay(previous, request);
            if (plan.Participants.Any(p => registered.Count(w => w.ParticipantId == p.ParticipantId) != 1))
                return new(CharacterEstablishmentStatus.VerificationUnavailable,
                    Issues: ["establishment-participant-writer-unavailable"]);
            if (root.MutationRevision != request.ExpectedCharacterRevision)
                return new(CharacterEstablishmentStatus.Conflict);

            var draft = await db.CharacterOriginDrafts.AsNoTracking().SingleOrDefaultAsync(
                d => d.CharacterId == plan.CharacterId, cancellationToken);
            var existing = await db.AuthorizedOrigins.AsNoTracking().SingleOrDefaultAsync(
                o => o.CharacterId == plan.CharacterId, cancellationToken);
            if ((existing?.Revision ?? 0) != request.ExpectedOriginRevision ||
                draft?.Revision != request.ExpectedDraftRevision ||
                (existing is not null &&
                    (existing.RulesetId != request.RulesetId || existing.Fingerprint != request.Fingerprint)) ||
                (existing is null && (draft is null || draft.RulesetId != request.RulesetId ||
                    draft.Fingerprint != request.Fingerprint)))
                return new(CharacterEstablishmentStatus.Conflict);

            var originRevision = request.ExpectedOriginRevision;
            if (plan.InitialOrigin is { } origin)
            {
                // This write saves the profile and immutable event inside the
                // current transaction, without publishing either independently.
                var result = await new PostgresCharacterAuthorizedOriginStore(db)
                    .ApplyWithinTransactionAsync(origin, cancellationToken);
                if (result.Status != AuthorizedOriginStoreStatus.Applied)
                    return new(CharacterEstablishmentStatus.Conflict);
                originRevision = result.Revision!.Value;
            }

            foreach (var participant in plan.Participants)
            {
                var writer = registered.Single(w => w.ParticipantId == participant.ParticipantId);
                if (!await writer.StageAsync(db, plan.CharacterId, request, participant, cancellationToken))
                    return new(CharacterEstablishmentStatus.Conflict);
            }
            await db.SaveChangesAsync(cancellationToken);

            // The root trigger advances the revision even when establishment
            // added only an Origin/receipt and no tracked root fields changed.
            await db.CharacterSheets.Where(x => x.CharacterId == plan.CharacterId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, recordedAt), cancellationToken);
            var committedRevision = await db.CharacterSheets.AsNoTracking()
                .Where(x => x.CharacterId == plan.CharacterId)
                .Select(x => x.MutationRevision).SingleAsync(cancellationToken);
            var receipt = new CharacterEstablishmentReceipt(plan.CharacterId, request.RequestId,
                JsonSerializer.Serialize(request), originRevision, committedRevision,
                JsonSerializer.Serialize(plan.DeferredContent),
                JsonSerializer.Serialize(plan.Participants.Select(p => new { p.ParticipantId, p.SourceRevision })),
                recordedAt);
            db.EstablishmentReceipts.Add(receipt);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            committed = true;
            return new(CharacterEstablishmentStatus.Applied, CharacterEstablishmentService.View(receipt));
        }
        finally
        {
            // A reused scoped context must not later publish staged writes
            // belonging to a failed or rolled-back establishment.
            if (!committed) db.ChangeTracker.Clear();
        }
    }
}
