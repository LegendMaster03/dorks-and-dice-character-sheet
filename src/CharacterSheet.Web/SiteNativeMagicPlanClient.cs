using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;

namespace CharacterSheet.Web;

/// <summary>Native magic operations use the established delegated Rules Core gateway.
/// The injected evidence source verifies the actual operation. Every call
/// rechecks the authenticated actor, owner access, root revision and catalog.
/// No browser route binds NativeVerifiedMagicEvidence.</summary>
public sealed class SiteNativeMagicPlanClient(ISiteCharacterAccessGateway access,
    ICharacterStateStore store, INativeRulesCoreGateway core, IHttpContextAccessor httpContextAccessor)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<(string OwnerId, string Fingerprint)?> IdentifyAsync(Guid characterId, CancellationToken token)
    {
        if (characterId == Guid.Empty) return null;
        var http = httpContextAccessor.HttpContext;
        var site = http is null ? null : HostedToolAuthenticationMiddleware.GetAuthenticationContext(http);
        if (site?.ToolSlug != "character-sheet" || site.SiteMode != "dorks-and-dice" ||
            !Guid.TryParse(site.User?.Id, out var actor) || actor == Guid.Empty) return null;
        var authorization = await access.GetAuthorizedCharacterAsync(characterId, token);
        if (authorization.Status != SiteCharacterAccessStatus.Authorized ||
            authorization.Character?.CharacterId != characterId ||
            !authorization.Character.AllowsOrdinaryEditingByLifecycle) return null;
        var metadata = await core.GetNativeRulesetAsync(token);
        if (metadata["contractVersion"]?.GetValue<int>() != 1 ||
            metadata["rulesetId"]?.GetValue<string>() != "first-party-001" ||
            metadata["capabilities"]?["verifiedMagicPlanning"]?.GetValue<string>() != "owner-revision-v1" ||
            metadata["fingerprint"]?.GetValue<string>() is not { Length: 64 } fingerprint ||
            !fingerprint.All(char.IsAsciiHexDigitLower)) return null;
        return (actor.ToString("D"), fingerprint);
    }

    public async Task<JsonNode?> PlanAsync(NativeMagicOwnerCapabilities owner, CharacterStateView saved,
        NativeVerifiedMagicEvidence evidence, CancellationToken token)
    {
        var identity = await IdentifyAsync(saved.CharacterId, token);
        if (identity is null || identity.Value.OwnerId != owner.OwnerId ||
            identity.Value.Fingerprint != owner.Fingerprint ||
            saved.ReadOnly || saved.MutationRevision is not long revision || revision is < 0 or long.MaxValue ||
            !Guid.TryParseExact(owner.OwnerId, "D", out var actorId) ||
            evidence.EventId is not { Length: > 0 and <= 160 } ||
            evidence.EventId != evidence.EventId.Trim() || evidence.EventId.Any(char.IsControl) ||
            evidence.Operation is not ("access" or "acquisition" or "ordinary" or "table-payment" or "ordinary-rest" or "casting" or "lifecycle" or "modifier"))
            return null;
        var root = await store.GetAsync(saved.CharacterId, token);
        if (root is null || root.MutationRevision != revision) return null;
        var fields = evidence.Fields;
        var request = JsonSerializer.SerializeToElement(new {
            actorId, characterId = saved.CharacterId, characterRevision = revision,
            rulesetId = "first-party-001", fingerprint = owner.Fingerprint,
            eventId = evidence.EventId, operation = evidence.Operation,
            acquisition = fields.Acquisition, acquisitionCommand = fields.AcquisitionCommand,
            ordinary = fields.Ordinary, ordinaryCommand = fields.OrdinaryCommand,
            casting = fields.Casting, effect = fields.Effect,
            lifecycle = fields.Lifecycle, lifecycleCommand = fields.LifecycleCommand,
            reviewedDefinitionId = evidence.ApprovedEffectDefinitionId,
            modifierBindings = fields.ModifierBindings, modifierCommand = fields.ModifierCommand
        }, Wire);
        if (request.GetRawText().Length > 1_048_576) return null;
        var response = await core.PlanVerifiedNativeMagicAsync(request, token);
        if (response["contractVersion"]?.GetValue<int>() != 1 ||
            response["rulesetId"]?.GetValue<string>() != "first-party-001" ||
            response["fingerprint"]?.GetValue<string>() != owner.Fingerprint ||
            response["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
            response["characterRevision"]?.GetValue<long>() != revision ||
            response["eventId"]?.GetValue<string>() != evidence.EventId ||
            response["operation"]?.GetValue<string>() != evidence.Operation ||
            response["committed"]?.GetValue<bool>() != false ||
            response["result"] is not JsonObject result || result["status"]?.GetValue<string>() != "resolved")
            return null;
        return result.DeepClone();
    }
}
