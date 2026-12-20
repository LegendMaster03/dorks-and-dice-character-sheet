using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;

namespace CharacterSheet.Application.Characters;

public sealed record DirectDonorRecipe(JsonElement Proposal, string Revision);
public sealed record OriginDonorWitness(Guid ParentId, long OriginRevision,
    string ProfileJson, CharacterOriginParentInitialEvidence InitialEvidence);

public sealed record SameOwnerBiologicalPlan(JsonElement NativeProposal,
    IReadOnlyList<DirectDonorRecipe> Recipes, IReadOnlyList<OriginDonorWitness> Witnesses)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public JsonElement Request(Guid characterId, string rulesetId, string fingerprint) =>
        JsonSerializer.SerializeToElement(new
        {
            characterId, rulesetId, fingerprint, proposal = NativeProposal, directDonorRecipes = Recipes
        }, Wire);
}

/// <summary>
/// Uses the existing Site owner projection and direct-creation receipt review.
/// Rules Core independently reconstructs from native selections; it receives
/// no private character record or assertion of ownership.
/// </summary>
public sealed class SameOwnerBiologicalDonorService(
    CharacterOriginParentNativeReviewService review, ISiteCharacterAccessGateway site)
{
    public static bool UsesSavedParents(JsonElement proposal) =>
        Property(proposal, "contributors") is { ValueKind: JsonValueKind.Array } contributors &&
        contributors.EnumerateArray().Any(x => IsKind(Property(x, "source"), "ManifestedProfile", 1));

    public async Task<SameOwnerBiologicalPlan?> ResolveAsync(Guid childId,
        string rulesetId, string fingerprint, JsonElement proposal, CancellationToken ct)
    {
        var contributors = Property(proposal, "contributors");
        if (contributors.ValueKind != JsonValueKind.Array ||
            contributors.GetArrayLength() is < 1 or > 16)
            return null;
        var rewritten = JsonNode.Parse(proposal.GetRawText())!.AsObject();
        var list = rewritten["contributors"]!.AsArray();
        var recipes = new List<DirectDonorRecipe>();
        var witnesses = new List<OriginDonorWitness>();
        var profileIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (contributor, index) in contributors.EnumerateArray().Select((c, i) => (c, i)))
        {
            var source = Property(contributor, "source");
            if (IsKind(source, "Native", 0)) continue;
            if (!IsKind(source, "ManifestedProfile", 1) ||
                !IsKind(Property(contributor, "role"), "BiologicalParent", 0) ||
                !Guid.TryParse(Text(source, "id"), out var parentId) ||
                parentId == Guid.Empty || parentId == childId ||
                witnesses.Any(w => w.ParentId == parentId) ||
                Text(source, "version") != "1" ||
                Property(contributor, "manifestedProfile").ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null) ||
                Property(contributor, "historicalSourceIds").ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
                return null;
            var result = await review.ReviewAsync(childId, parentId, ct);
            if (result is not { Status: CharacterOriginParentNativeReviewStatus.Ready,
                Review: { } verified, VerifiedInitialProfile: { } profile,
                PersistenceEvidence: { } evidence } ||
                verified.RulesetId != rulesetId || verified.LatestNativeFingerprint != fingerprint ||
                Text(profile, "id") is not { Length: > 0 } profileId || !profileIds.Add(profileId))
                return null;

            using var draft = JsonDocument.Parse(evidence.DraftProposalJson);
            var revision = verified.StoredRevision.ToString(CultureInfo.InvariantCulture);
            list[index]!["source"] = new JsonObject { ["kind"] = 1, ["id"] = profileId, ["version"] = revision };
            recipes.Add(new(draft.RootElement.Clone(), revision));
            witnesses.Add(new(parentId, verified.StoredRevision, profile.GetRawText(), evidence));
        }
        return recipes.Count == 0 ? null :
            new(JsonSerializer.SerializeToElement(rewritten), recipes, witnesses);
    }

    public async Task<bool> ParentsStillOwnedAsync(SameOwnerBiologicalPlan plan, CancellationToken ct)
    {
        foreach (var witness in plan.Witnesses)
        {
            var access = await site.GetAuthorizedCharacterAsync(witness.ParentId, ct);
            if (access.Status != SiteCharacterAccessStatus.Authorized ||
                access.Character?.CharacterId != witness.ParentId)
                return false;
        }
        return true;
    }

    public static bool MatchesParentRevisions(JsonElement envelope, JsonElement nativeProposal)
    {
        var actual = Property(envelope, "parentRevisions");
        var contributors = Property(nativeProposal, "contributors");
        if (actual.ValueKind != JsonValueKind.Array || contributors.ValueKind != JsonValueKind.Array)
            return false;
        var sources = contributors.EnumerateArray().Select(c => Property(c, "source"))
            .Where(c => IsKind(c, "ManifestedProfile", 1)).ToArray();
        return actual.GetArrayLength() == sources.Length && sources.All(s =>
            actual.EnumerateArray().Count(a => Text(a, "profileId") == Text(s, "id") &&
                Text(a, "revision") == Text(s, "version")) == 1);
    }

    private static bool IsKind(JsonElement source, string name, int value) =>
        Property(source, "kind") is var k && (k.ValueKind == JsonValueKind.Number && k.TryGetInt32(out var n)
            ? n == value : k.ValueKind == JsonValueKind.String && k.GetString() == name);
    private static JsonElement Property(JsonElement source, string name) =>
        source.ValueKind == JsonValueKind.Object && source.TryGetProperty(name, out var value) ? value : default;
    private static string? Text(JsonElement source, string name) =>
        Property(source, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
}
