using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;

namespace CharacterSheet.Web;

/// <summary>Uses the existing owning-character-service trust boundary, with
/// a separate evidence purpose from magic. No browser endpoint accepts this
/// context or signs arbitrary training assertions.</summary>
public sealed class SiteNativeClassDecisionAuthority(SiteNativeMagicPlanClient identity,
    ICharacterStateStore states, ICharacterAuthorizedOriginStore origins, INativeRulesCoreGateway core,
    IConfiguration configuration, TimeProvider clock) : INativeClassDecisionAuthority
{
    private const string Purpose = "dorks-and-dice:native-class-decision:v1";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    public async Task<JsonNode?> ResolveAsync(NativeClassDecisionContext context, CancellationToken token)
    {
        var actual = await identity.IdentifyAsync(context.CharacterId, token);
        if (actual is not { } owner || owner.Fingerprint != context.Fingerprint ||
            context.RulesetId != "first-party-001" || !Guid.TryParseExact(owner.OwnerId, "D", out var actorId) ||
            context.Primary.ValueKind != JsonValueKind.Object ||
            context.Primary.GetProperty("rulesetId").GetString() != context.RulesetId ||
            context.Primary.GetProperty("fingerprint").GetString() != context.Fingerprint)
            return null;
        var metadata = await core.GetNativeRulesetAsync(token);
        if (metadata["capabilities"]?["verifiedClassDecisionPlanning"]?.GetValue<string>() != "signed-owner-evidence-v1" ||
            metadata["fingerprint"]?.GetValue<string>() != context.Fingerprint) return null;
        var configured = configuration["CharacterAuthority:MagicSigningKey"];
        if (string.IsNullOrWhiteSpace(configured)) return null;
        byte[] key;
        try { key = Convert.FromBase64String(configured); }
        catch (FormatException) { return null; }
        if (key.Length != 32) return null;
        var root = await states.GetAsync(context.CharacterId, token);
        var origin = await origins.GetAsync(context.CharacterId, token);
        if (root is null || root.MutationRevision != context.CharacterRevision ||
            (origin?.Revision ?? 0) != context.OriginRevision) return null;
        var accepted = await states.GetVerifiedEventIdsAsync(context.CharacterId, token);
        var receipts = await states.GetEarnedClassLevelReceiptsAsync(context.CharacterId, token);
        var history = NativeClassDecisionHistoryReader.Read(context, receipts, accepted);
        if (history is null) return null;
        var issuedAt = clock.GetUtcNow().ToUnixTimeSeconds();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new {
            purpose = Purpose, actorId, context.CharacterId, context.CharacterRevision,
            context.OriginRevision, context.RulesetId, context.Fingerprint, context.ClassId,
            context.ExistingOccurrenceId, context.ProposedOccurrenceId, context.TargetLevel,
            context.Selections, context.Primary, history, context.Operation, context.ResourceAction, issuedAt, expiresAt = issuedAt + 120
        }, Wire);
        if (payload.Length is 0 or > 1_048_576) return null;
        var request = JsonSerializer.SerializeToElement(new {
            context.CharacterId, context.CharacterRevision, context.OriginRevision, context.RulesetId,
            context.Fingerprint, context.ClassId, context.ExistingOccurrenceId, context.ProposedOccurrenceId,
            context.TargetLevel, context.Selections, context.Operation, context.ResourceAction,
            authorityEvidence = new { payload = Convert.ToBase64String(payload),
                signature = Convert.ToHexStringLower(HMACSHA256.HashData(key, payload)) }
        }, Wire);
        var response = await core.PlanVerifiedNativeClassDecisionAsync(request, token);
        if (response["contractVersion"]?.GetValue<int>() != 1 ||
            response["rulesetId"]?.GetValue<string>() != context.RulesetId ||
            response["fingerprint"]?.GetValue<string>() != context.Fingerprint ||
            response["characterId"]?.GetValue<string>() != context.CharacterId.ToString("D") ||
            response["committed"]?.GetValue<bool>() != false ||
            response["result"] is not JsonObject result ||
            result["status"]?.GetValue<string>() is not { Length: > 0 })
            return null;
        // Recheck both revisions after all external calls. The eventual
        // commit also checks these revisions under the existing root lock.
        var latest = await states.GetAsync(context.CharacterId, token);
        var latestOrigin = await origins.GetAsync(context.CharacterId, token);
        return latest?.MutationRevision == context.CharacterRevision &&
            (latestOrigin?.Revision ?? 0) == context.OriginRevision ? response : null;
    }
}
