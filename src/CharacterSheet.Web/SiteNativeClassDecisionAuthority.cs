using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;

namespace CharacterSheet.Web;

/// <summary>Loads the owner-held advancement history for the existing delegated
/// Rules Core gateway. No browser endpoint accepts this server-only context.</summary>
public sealed class SiteNativeClassDecisionAuthority(ISiteCharacterAccessGateway access,
    IHttpContextAccessor httpContextAccessor, ICharacterStateStore states,
    ICharacterAuthorizedOriginStore origins, INativeRulesCoreGateway core) : INativeClassDecisionAuthority
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    public async Task<JsonNode?> ResolveAsync(NativeClassDecisionContext context, CancellationToken token)
    {
        var http = httpContextAccessor.HttpContext;
        var site = http is null ? null : HostedToolAuthenticationMiddleware.GetAuthenticationContext(http);
        if (site?.ToolSlug != "character-sheet" || site.SiteMode != "dorks-and-dice" ||
            !Guid.TryParse(site.User?.Id, out var actorId) || actorId == Guid.Empty ||
            context.CharacterId == Guid.Empty || context.RulesetId != "first-party-001" ||
            context.Primary.ValueKind != JsonValueKind.Object ||
            context.Primary.GetProperty("rulesetId").GetString() != context.RulesetId ||
            context.Primary.GetProperty("fingerprint").GetString() != context.Fingerprint)
            return null;
        var authorization = await access.GetAuthorizedCharacterAsync(context.CharacterId, token);
        if (authorization.Status != SiteCharacterAccessStatus.Authorized ||
            authorization.Character?.CharacterId != context.CharacterId ||
            !authorization.Character.AllowsOrdinaryEditingByLifecycle) return null;
        var metadata = await core.GetNativeRulesetAsync(token);
        if (metadata["contractVersion"]?.GetValue<int>() != 1 ||
            metadata["rulesetId"]?.GetValue<string>() != context.RulesetId ||
            metadata["capabilities"]?["verifiedClassDecisionPlanning"]?.GetValue<string>() != "owner-revision-v1" ||
            metadata["fingerprint"]?.GetValue<string>() != context.Fingerprint) return null;
        var root = await states.GetAsync(context.CharacterId, token);
        var origin = await origins.GetAsync(context.CharacterId, token);
        if (root is null || root.MutationRevision != context.CharacterRevision ||
            (origin?.Revision ?? 0) != context.OriginRevision) return null;
        var accepted = await states.GetVerifiedEventIdsAsync(context.CharacterId, token);
        var receipts = await states.GetEarnedClassLevelReceiptsAsync(context.CharacterId, token);
        var history = NativeClassDecisionHistoryReader.Read(context, receipts, accepted);
        if (history is null) return null;
        var request = JsonSerializer.SerializeToElement(new {
            actorId, context.CharacterId, context.CharacterRevision, context.OriginRevision,
            context.RulesetId, context.Fingerprint, context.ClassId, context.ExistingOccurrenceId,
            context.ProposedOccurrenceId, context.TargetLevel, context.Selections, context.Primary,
            history, context.Operation, context.ResourceAction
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
