using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.Infrastructure.Persistence;

public sealed class PostgresConstructOperatingStore(CharacterSheetDbContext db) : IConstructOperatingStore
{
    public Task<CharacterConstructOperatingEvent?> GetCurrentAsync(Guid characterId, CancellationToken ct = default) =>
        db.ConstructOperatingEvents.AsNoTracking().Where(x => x.CharacterId == characterId)
            .OrderByDescending(x => x.OperatingRevision).FirstOrDefaultAsync(ct);

    public Task<CharacterConstructOperatingEvent?> GetEventAsync(Guid characterId, Guid eventId, CancellationToken ct = default) =>
        db.ConstructOperatingEvents.AsNoTracking().SingleOrDefaultAsync(
            x => x.CharacterId == characterId && x.EventId == eventId, ct);

    public async Task<ConstructOperatingResult> CommitVerifiedAsync(Guid characterId,
        ConstructOperatingRequest request, string sourceEvidenceId, string nativePlanJson,
        DateTimeOffset recordedAt, CancellationToken ct = default)
    {
        if (request.OperatingRevision is < -1 or long.MaxValue ||
            request.ExpectedCharacterRevision < 0 || request.EventId == Guid.Empty ||
            request.Target.ValueKind != JsonValueKind.Object || string.IsNullOrWhiteSpace(sourceEvidenceId))
            return new(CharacterEstablishmentStatus.InvalidRequest);
        var next = new CharacterConstructOperatingEvent(characterId, request.EventId,
            request.OriginRevision, request.OperatingRevision + 1, request.ExpectedCharacterRevision,
            request.RulesetId, request.Fingerprint, request.Target.GetRawText(), nativePlanJson,
            sourceEvidenceId, recordedAt);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var root = await db.CharacterSheets.FromSqlInterpolated(
            $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (root is null) return new(CharacterEstablishmentStatus.SheetNotInitialized);
        var origin = await db.AuthorizedOrigins.AsNoTracking().SingleOrDefaultAsync(x => x.CharacterId == characterId, ct);
        if (origin?.Revision != request.OriginRevision || origin.RulesetId != request.RulesetId ||
            origin.Fingerprint != request.Fingerprint || !ConstructInstallationEvidence.Matches(origin, request.Target))
            return new(CharacterEstablishmentStatus.Conflict);
        var prior = await GetEventAsync(characterId, request.EventId, ct);
        if (prior is not null) return ConstructOperatingPersistence.Replay(prior, request);
        var current = await GetCurrentAsync(characterId, ct);
        if (root.MutationRevision != request.ExpectedCharacterRevision ||
            (current?.OperatingRevision ?? -1) != request.OperatingRevision ||
            current is not null && current.OriginRevision != request.OriginRevision)
            return new(CharacterEstablishmentStatus.Conflict);
        // Source authority must be tied to the aggregate revision by D; this
        // lock prevents replay after any independently recorded source event.
        db.ConstructOperatingEvents.Add(next);
        try
        {
            await db.SaveChangesAsync(ct);
            await db.CharacterSheets.Where(x => x.CharacterId == characterId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, recordedAt), ct);
            await transaction.CommitAsync(ct);
            return new(CharacterEstablishmentStatus.Applied, next.OperatingRevision);
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}
