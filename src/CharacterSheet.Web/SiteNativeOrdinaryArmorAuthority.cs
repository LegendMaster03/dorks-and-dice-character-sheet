using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

/// <summary>Attest only the owner-held current source snapshot. The Core
/// composes authored qualifications and checks completeness. No caller can
/// supply a numeric training level or a synthetic source occurrence.</summary>
public sealed class SiteNativeOrdinaryArmorAuthority(SiteNativeMagicPlanClient identity,
    ICharacterStateStore states, ICharacterBuildStore builds, ICharacterAuthorizedOriginStore origins,
    INativeRulesCoreGateway core, IConfiguration configuration, TimeProvider clock) : INativeOrdinaryArmorAuthority
{
    private const string Purpose = "dorks-and-dice:ordinary-armor-training:v1";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<JsonNode?> ResolveAsync(NativeClassDecisionPrimarySnapshot context, CancellationToken token)
    {
        try
        {
            var actual = await identity.IdentifyAsync(context.CharacterId, token);
            if (actual is not { } owner || owner.Fingerprint != context.Fingerprint ||
                context.RulesetId != "first-party-001" || context.OriginRevision < 1 ||
                context.CharacterRevision < 0 || !Guid.TryParseExact(owner.OwnerId, "D", out var actorId) ||
                context.Primary.ValueKind != JsonValueKind.Object ||
                context.Primary.GetProperty("rulesetId").GetString() != context.RulesetId ||
                context.Primary.GetProperty("fingerprint").GetString() != context.Fingerprint)
                return null;
            var key = Convert.FromBase64String(configuration["CharacterAuthority:MagicSigningKey"] ?? "");
            if (key.Length != 32) return null;
            // Foundational selections are loaded by the build store, not the routine-state store.
            var root = await builds.GetAsync(context.CharacterId, token);
            var origin = await origins.GetAsync(context.CharacterId, token);
            if (root is null || root.MutationRevision != context.CharacterRevision ||
                origin is null || origin.Revision != context.OriginRevision || origin.RulesetId != context.RulesetId ||
                root.AdvancementEntries.Count != 1 ||
                root.AdvancementEntries.Single() is not { Kind: CharacterAdvancementKind.Class, Level: >= 1 and <= 20 } track ||
                root.FoundationalSelections.Any(s => s.Category is not
                    (CharacterFoundationalSelectionCategory.Species or CharacterFoundationalSelectionCategory.Subspecies or
                     CharacterFoundationalSelectionCategory.Upbringing or CharacterFoundationalSelectionCategory.Background)))
                return null;

            // Rebind the server-built source snapshot to the actual saved
            // occurrence identities. A missing source is not an empty grant.
            var advancements = context.Primary.GetProperty("advancements");
            if (advancements.ValueKind != JsonValueKind.Array || advancements.GetArrayLength() != 1 ||
                advancements[0].GetProperty("classId").GetString() != track.RuleConceptKey ||
                advancements[0].GetProperty("occurrenceId").GetString() != track.Id.ToString("D") ||
                advancements[0].GetProperty("level").GetInt32() != track.Level)
                return null;
            var life = context.Primary.GetProperty("savedLifeExperiences");
            if (life.ValueKind != JsonValueKind.Object ||
                !MatchLife(life, "upbringing", CharacterFoundationalSelectionCategory.Upbringing) ||
                !MatchLife(life, "background", CharacterFoundationalSelectionCategory.Background))
                return null;
            bool MatchLife(JsonElement saved, string name, CharacterFoundationalSelectionCategory category)
            {
                var selected = root.FoundationalSelections.Where(s => s.Category == category).Take(2).ToArray();
                return selected.Length == 1 &&
                    saved.GetProperty(name + "SelectionId").TryGetGuid(out var id) && id == selected[0].Id &&
                    saved.GetProperty("proposal").GetProperty(name + "Id").GetString() == selected[0].RuleConceptKey;
            }

            // Compare the choice payload with the same persisted source view
            // used by the presentation service. Source IDs alone do not bind
            // the selected benefits or duplicate replacements.
            var savedDraft = CharacterLifeExperienceDraftService.View(root, false);
            var savedProposal = JsonSerializer.SerializeToElement(savedDraft.Proposal, Wire);
            var submittedProposal = life.GetProperty("proposal");
            if (!JsonElement.DeepEquals(submittedProposal.GetProperty("selections"), savedProposal.GetProperty("selections")) ||
                !JsonElement.DeepEquals(submittedProposal.GetProperty("startingItemIds"), savedProposal.GetProperty("startingItemIds")) ||
                savedDraft.RulesetId is { } savedRuleset && savedRuleset != context.RulesetId)
                return null;

            IReadOnlyList<NativeClassDecisionHistory> history = [];
            if (context.TrainingProjection?["classDecisionTracks"] is JsonArray { Count: 1 } tracks)
            {
                var decision = tracks[0];
                if (decision?["classId"]?.GetValue<string>() != track.RuleConceptKey ||
                    decision["occurrenceId"]?.GetValue<string>() != track.Id.ToString("D") ||
                    decision["classLevel"]?.GetValue<int>() != track.Level)
                    return null;
                var verified = NativeClassDecisionHistoryReader.Read(new(context.CharacterId,
                    context.CharacterRevision, context.OriginRevision, context.RulesetId, context.Fingerprint,
                    track.RuleConceptKey, track.Id, track.Id, track.Level!.Value, context.Primary,
                    new Dictionary<string, string>(), "project"),
                    await states.GetEarnedClassLevelReceiptsAsync(context.CharacterId, token),
                    await states.GetVerifiedEventIdsAsync(context.CharacterId, token));
                if (verified is null) return null;
                history = verified;
            }
            else if (context.TrainingProjection?["classDecisionTracks"] is JsonArray { Count: > 0 })
                return null;

            // Only the presentation service requests this scope after a fresh
            // native Origin revalidation. The stored profile is tied to that
            // exact positive revision, including its independent grant state.
            using var profile = JsonDocument.Parse(origin.ProfileJson);
            // Armor training is independent of attack effect coverage.
            // Withhold accuracy when active magic has not been composed.
            var magic = context.AttackInputsComplete
                ? await states.GetMagicLifecycleAsync(context.CharacterId, token) : null;
            var attackInputsComplete = context.AttackInputsComplete &&
                (magic is null || magic.ScopeId == context.CharacterId.ToString("D") &&
                    magic.Fingerprint == context.Fingerprint &&
                    magic.Occurrences.All(e => e.Phase == CharacterMagicEffectPhase.Terminated));
            var issuedAt = clock.GetUtcNow().ToUnixTimeSeconds();
            var payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                purpose = Purpose, actorId, context.CharacterId, context.CharacterRevision,
                context.OriginRevision, context.RulesetId, context.Fingerprint, context.Primary,
                originProfile = profile.RootElement, history, issuedAt, expiresAt = issuedAt + 120, attackInputsComplete
            }, Wire);
            if (payload.Length is 0 or > 1_048_576) return null;
            var request = JsonSerializer.SerializeToElement(new
            {
                context.CharacterId, context.CharacterRevision, context.OriginRevision,
                context.RulesetId, context.Fingerprint,
                ordinaryArmorEvidence = new { payload = Convert.ToBase64String(payload),
                    signature = Convert.ToHexStringLower(HMACSHA256.HashData(key, payload)) }
            }, Wire);
            var response = await core.ResolveNativeCharacterTrainingAsync(request, token);
            var latest = await states.GetAsync(context.CharacterId, token);
            var latestOrigin = await origins.GetAsync(context.CharacterId, token);
            return latest?.MutationRevision == context.CharacterRevision &&
                latestOrigin?.Revision == context.OriginRevision ? response : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException or RulesCoreGatewayException)
        { return null; }
    }
}
