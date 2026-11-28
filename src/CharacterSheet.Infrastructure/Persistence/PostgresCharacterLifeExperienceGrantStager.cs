using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.Infrastructure.Persistence;

/// <summary>
/// Workstream B supplies its existing transaction and independently verified
/// plan. This participant never starts, saves, or commits its own transaction.
/// Ordinary items and money become ordinary character possessions exactly once.
/// </summary>
public static class PostgresCharacterLifeExperienceGrantStager
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public static async Task<bool> StageAsync(CharacterSheetDbContext db, Guid establishmentRequestId,
        VerifiedLifeExperienceGrantPlan plan, DateTimeOffset recordedAt,
        CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Life Experiences grants require the establishment transaction.");
        if (establishmentRequestId == Guid.Empty || !plan.TryReadGrants(out var contents) || contents is null)
            return false;
        var root = await db.CharacterSheets.FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {plan.CharacterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (root is null || root.MutationRevision != plan.CharacterRevision ||
            root.LifeExperienceGrantReceiptJson is not null) return false;
        // B stages the initial Origin before participants. An absent prior
        // Origin (revision zero) must now be the actual newly committed one.
        var origin = await db.AuthorizedOrigins.AsNoTracking().SingleOrDefaultAsync(
            value => value.CharacterId == plan.CharacterId, cancellationToken);
        var expectedCommittedOrigin = Math.Max(1, plan.OriginRevision);
        if (origin is null || origin.Revision != expectedCommittedOrigin ||
            origin.RulesetId != plan.RulesetId || origin.Fingerprint != plan.Fingerprint)
            return false;
        var tracked = await db.CharacterSheets.Include(value => value.FoundationalSelections)
            .Include(value => value.InventoryItemOccurrences).Include(value => value.CurrencyBalances)
            .AsSplitQuery().SingleAsync(value => value.CharacterId == plan.CharacterId, cancellationToken);
        if (tracked.LifeExperienceGrantReceiptJson is not null ||
            db.Entry(tracked).Property(value => value.MutationRevision).OriginalValue != root.MutationRevision)
            return false;
        var draft = CharacterLifeExperienceDraftService.View(tracked, false);
        if (draft.RulesetId != plan.RulesetId || draft.Fingerprint != plan.Fingerprint ||
            !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(draft.Proposal, Wire),
                JsonSerializer.SerializeToElement(plan.Proposal, Wire)))
            return false;
        var upbringing = tracked.FoundationalSelections.SingleOrDefault(
            value => value.Category == CharacterFoundationalSelectionCategory.Upbringing);
        var background = tracked.FoundationalSelections.SingleOrDefault(
            value => value.Category == CharacterFoundationalSelectionCategory.Background);
        if (upbringing is null || background is null || contents.Sources.Any(source =>
            source.Value != VerifiedLifeExperienceGrantPlan.Occurrence(
                source.Key == plan.Proposal.BackgroundId ? background.Id : upbringing.Id, source.Key)))
            return false;

        var acquired = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var item in contents.Items)
            acquired.Add(item.Key, tracked.AddInventoryItemOccurrence(item.ItemId, recordedAt, item.Quantity).Id);
        foreach (var group in contents.Currency.GroupBy(value => value.Currency, StringComparer.Ordinal))
        {
            var quantity = group.Aggregate(0L, (sum, value) => checked(sum + value.Quantity));
            if (quantity == 0) continue;
            var previous = tracked.CurrencyBalances.SingleOrDefault(value => value.CurrencyKey == group.Key)?.Amount ?? 0;
            tracked.SetCurrencyBalance(group.Key, checked(previous + quantity), recordedAt);
        }
        var receipt = new LifeExperienceGrantReceipt(establishmentRequestId, plan.CharacterId,
            plan.CharacterRevision, expectedCommittedOrigin, plan.RulesetId, plan.Fingerprint,
            plan.Proposal, plan.NativeResult, acquired, recordedAt);
        tracked.RecordLifeExperienceGrantReceipt(JsonSerializer.Serialize(receipt, Wire), recordedAt);
        // B is responsible for saving or rolling back all staged participants.
        return true;
    }
}
