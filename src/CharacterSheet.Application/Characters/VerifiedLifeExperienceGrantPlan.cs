using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CharacterSheet.Application.Characters;

public sealed record VerifiedLifeExperienceItemGrant(string Key, string ItemId, int Quantity);
public sealed record VerifiedLifeExperienceCurrencyGrant(string SourceId, string OccurrenceId, string Currency, long Quantity);

/// <summary>
/// Source-only transaction input from the verified native plan service.
/// Not a public request DTO. The writer rechecks the persisted proposal and
/// source occurrence identities under the establishment root lock.
/// </summary>
public sealed record VerifiedLifeExperienceGrantPlan(Guid CharacterId, long CharacterRevision,
    long OriginRevision, string RulesetId, string Fingerprint, LifeExperienceDraftProposal Proposal,
    JsonElement NativeResult)
{
    public static string Occurrence(Guid selectionId, string sourceId) =>
        "life:" + Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes(selectionId.ToString("D") + ":" + sourceId)));

    public bool TryReadGrants(out VerifiedLifeExperienceGrantContents? contents)
    {
        contents = null;
        if (CharacterId == Guid.Empty || CharacterRevision < 0 || OriginRevision < 0 ||
            string.IsNullOrWhiteSpace(RulesetId) || string.IsNullOrWhiteSpace(Fingerprint) ||
            !CharacterLifeExperienceDraftService.ValidProposal(Proposal) ||
            Proposal.UpbringingId is null || Proposal.BackgroundId is null ||
            NativeResult.ValueKind != JsonValueKind.Object ||
            Text(NativeResult, "status") != "resolved" ||
            !NativeResult.TryGetProperty("earnedProjection", out var earned) ||
            earned.ValueKind != JsonValueKind.Object ||
            !Array(NativeResult, "sources", out var sourceArray) || sourceArray.GetArrayLength() is < 2 or > 17 ||
            !Array(NativeResult, "selectedPaths", out _) ||
            !Array(earned, "grants", out var grants) || !Array(earned, "competencyGrants", out _) ||
            !Array(earned, "equipmentReplacements", out _) ||
            !earned.TryGetProperty("equipment", out var equipment) || Text(equipment, "status") != "resolved" ||
            !Array(earned, "startingItems", out var items) || !Array(earned, "currency", out var currency))
            return false;
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var source in sourceArray.EnumerateArray())
        {
            var id = Text(source, "sourceId");
            var occurrence = Text(source, "occurrenceId");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(occurrence) ||
                (!id.StartsWith("upbringing.", StringComparison.Ordinal) && id != Proposal.BackgroundId) ||
                !sources.TryAdd(id, occurrence)) return false;
        }
        if (!sources.ContainsKey(Proposal.UpbringingId) || !sources.ContainsKey(Proposal.BackgroundId) ||
            sources.Values.Distinct(StringComparer.Ordinal).Count() != sources.Count) return false;
        foreach (var grant in grants.EnumerateArray())
        {
            var sourceId = Text(grant, "sourceId");
            if (sourceId is null || !sources.TryGetValue(sourceId, out var occurrence) ||
                Text(grant, "occurrenceId") != occurrence ||
                string.IsNullOrWhiteSpace(Text(grant, "benefitId")) ||
                string.IsNullOrWhiteSpace(Text(grant, "kind")) || string.IsNullOrWhiteSpace(Text(grant, "targetId")))
                return false;
        }
        var itemGrants = new List<VerifiedLifeExperienceItemGrant>();
        var itemKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items.EnumerateArray())
        {
            var key = Text(item, "key");
            var id = Text(item, "verifiedItemId");
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(id) ||
                !sources.ContainsKey(key.Split('/')[0]) || !itemKeys.Add(key) ||
                !item.TryGetProperty("quantity", out var count) || count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out var quantity) ||
                quantity is < 1 or > 10000 || (Proposal.StartingItemIds.TryGetValue(key, out var selected) && selected != id))
                return false;
            itemGrants.Add(new(key, id, quantity));
        }
        if (Proposal.StartingItemIds.Keys.Any(key => !itemKeys.Contains(key))) return false;
        var currencies = new List<VerifiedLifeExperienceCurrencyGrant>();
        var currencyKeys = new HashSet<(string, string)>();
        foreach (var entry in currency.EnumerateArray())
        {
            var sourceId = Text(entry, "sourceId");
            var key = Text(entry, "currency");
            if (sourceId is null || !sources.TryGetValue(sourceId, out var occurrence) ||
                Text(entry, "occurrenceId") != occurrence || string.IsNullOrWhiteSpace(key) ||
                !currencyKeys.Add((sourceId, key)) ||
                !entry.TryGetProperty("quantity", out var amount) || amount.ValueKind != JsonValueKind.Number || !amount.TryGetInt64(out var quantity) || quantity < 0)
                return false;
            currencies.Add(new(sourceId, occurrence, key, quantity));
        }
        contents = new(sources, itemGrants, currencies);
        return true;
    }

    private static string? Text(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Array(JsonElement element, string key, out JsonElement value) =>
        element.TryGetProperty(key, out value) && value.ValueKind == JsonValueKind.Array;
}

public sealed record VerifiedLifeExperienceGrantContents(IReadOnlyDictionary<string, string> Sources,
    IReadOnlyList<VerifiedLifeExperienceItemGrant> Items,
    IReadOnlyList<VerifiedLifeExperienceCurrencyGrant> Currency);

/// <summary>
/// Source-only earned state. The receipt preserves historical grant and item
/// provenance; an acquired ordinary item can subsequently be spent or traded.
/// </summary>
public sealed record LifeExperienceGrantReceipt(Guid EstablishmentRequestId, Guid CharacterId,
    long VerifiedCharacterRevision, long CommittedOriginRevision, string RulesetId, string Fingerprint,
    LifeExperienceDraftProposal Proposal, JsonElement NativeResult,
    IReadOnlyDictionary<string, Guid> AwardedInventoryOccurrences, DateTimeOffset RecordedAt);
