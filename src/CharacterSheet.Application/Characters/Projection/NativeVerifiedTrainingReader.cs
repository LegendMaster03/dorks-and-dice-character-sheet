using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Owner-loaded training source data from the existing persisted
/// character and Origin snapshots. Never a browser input or an authorization token.</summary>
public sealed record NativeSavedTrainingSnapshot(Guid CharacterId, long CharacterRevision, long OriginRevision,
    string RulesetId, Guid ClassOccurrenceId, string ClassId, int ClassLevel,
    Guid UpbringingSelectionId, Guid BackgroundSelectionId, JsonElement LifeProposal,
    JsonElement OriginProfile, IReadOnlyList<CharacterEarnedClassLevelReceipt> Earned,
    IReadOnlyList<string> AcceptedEvents, CharacterMagicLifecycleState? Magic);

/// <summary>
/// Read the independently verified primary-training result, not a proposal or
/// a second grant source. The host provider authenticates all source inputs;
/// Sheet checks the exact character, mutation/Origin revisions, native catalog,
/// and primary snapshot before consuming the already-composed training maps.
/// </summary>
public static class NativeVerifiedTrainingReader
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    internal sealed record Outcome(VerifiedPrimaryProjectionInputs? Inputs, string? Diagnostic,
        JsonObject? Armor = null, JsonObject? ArmorCoverage = null, JsonObject? VerifiedActions = null,
        JsonObject? VerifiedSpellAccuracy = null, JsonObject? VerifiedEquipment = null);

    // Reuse the same Site-owned access and persistence stores as the normal
    // presentation. Source identities and choices are loaded, not accepted from the browser.
    public static async Task<NativeSavedTrainingSnapshot?> LoadSavedSourcesAsync(
        Guid characterId, long characterRevision, long originRevision,
        ISiteCharacterAccessGateway access, ICharacterBuildStore builds,
        ICharacterStateStore states, ICharacterAuthorizedOriginStore origins, CancellationToken token)
    {
        var authorization = await access.GetAuthorizedCharacterAsync(characterId, token);
        if (authorization.Status != SiteCharacterAccessStatus.Authorized ||
            authorization.Character?.CharacterId != characterId ||
            !authorization.Character.AllowsOrdinaryEditingByLifecycle) return null;
        try
        {
            var root = await builds.GetAsync(characterId, token);
            var origin = await origins.GetAsync(characterId, token);
            if (root is null || root.MutationRevision != characterRevision ||
                origin is null || origin.Revision != originRevision || originRevision < 1 ||
                root.AdvancementEntries.Count(e => e.Kind != CharacterAdvancementKind.Feat) != 1 ||
                root.AdvancementEntries.Single(e => e.Kind != CharacterAdvancementKind.Feat) is not { Kind: CharacterAdvancementKind.Class, Level: >= 1 and <= 20 } track ||
                root.FoundationalSelections.Any(s => s.Category is not
                    (CharacterFoundationalSelectionCategory.Species or CharacterFoundationalSelectionCategory.Subspecies or
                     CharacterFoundationalSelectionCategory.Upbringing or CharacterFoundationalSelectionCategory.Background)))
                return null;
            var draft = CharacterLifeExperienceDraftService.View(root, false);
            if (draft.UpbringingSelectionId is not Guid upbringing || draft.BackgroundSelectionId is not Guid background ||
                root.FoundationalSelections.Count(s => s.Category == CharacterFoundationalSelectionCategory.Upbringing) != 1 ||
                root.FoundationalSelections.Count(s => s.Category == CharacterFoundationalSelectionCategory.Background) != 1 ||
                draft.RulesetId is { } draftRuleset && draftRuleset != origin.RulesetId) return null;
            using var profile = JsonDocument.Parse(origin.ProfileJson);
            var earned = await states.GetEarnedClassLevelReceiptsAsync(characterId, token);
            var accepted = await states.GetVerifiedEventIdsAsync(characterId, token);
            var magic = await states.GetMagicLifecycleAsync(characterId, token);
            return new(characterId, characterRevision, originRevision, origin.RulesetId,
                track.Id, track.RuleConceptKey, track.Level!.Value, upbringing, background,
                JsonSerializer.SerializeToElement(draft.Proposal, Wire), profile.RootElement.Clone(),
                earned, accepted, magic);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or
            KeyNotFoundException or NotSupportedException or RulesCoreGatewayException) { return null; }
    }

    public static async Task<JsonNode?> ResolveSavedSourcesAsync(INativeRulesCoreGateway gateway,
        NativeClassDecisionPrimarySnapshot context, NativeSavedTrainingSnapshot saved, CancellationToken token)
    {
        try
        {
            if (context.CharacterId != saved.CharacterId || context.CharacterRevision != saved.CharacterRevision ||
                context.OriginRevision != saved.OriginRevision || context.RulesetId != saved.RulesetId ||
                context.Primary.ValueKind != JsonValueKind.Object ||
                context.Primary.GetProperty("rulesetId").GetString() != context.RulesetId ||
                context.Primary.GetProperty("fingerprint").GetString() != context.Fingerprint) return null;
            var advancements = context.Primary.GetProperty("advancements");
            if (advancements.ValueKind != JsonValueKind.Array || advancements.GetArrayLength() != 1 ||
                advancements[0].GetProperty("classId").GetString() != saved.ClassId ||
                advancements[0].GetProperty("occurrenceId").GetString() != saved.ClassOccurrenceId.ToString("D") ||
                advancements[0].GetProperty("level").GetInt32() != saved.ClassLevel) return null;
            var life = context.Primary.GetProperty("savedLifeExperiences");
            if (life.ValueKind != JsonValueKind.Object ||
                !life.GetProperty("upbringingSelectionId").TryGetGuid(out var upbringing) || upbringing != saved.UpbringingSelectionId ||
                !life.GetProperty("backgroundSelectionId").TryGetGuid(out var background) || background != saved.BackgroundSelectionId ||
                !JsonElement.DeepEquals(life.GetProperty("proposal"), saved.LifeProposal)) return null;

            IReadOnlyList<NativeClassDecisionHistory> history = [];
            if (context.TrainingProjection?["classDecisionTracks"] is JsonArray { Count: 1 } tracks)
            {
                var decision = tracks[0];
                if (decision?["classId"]?.GetValue<string>() != saved.ClassId ||
                    decision["occurrenceId"]?.GetValue<string>() != saved.ClassOccurrenceId.ToString("D") ||
                    decision["classLevel"]?.GetValue<int>() != saved.ClassLevel) return null;
                var verified = NativeClassDecisionHistoryReader.Read(new(context.CharacterId,
                    context.CharacterRevision, context.OriginRevision, context.RulesetId, context.Fingerprint,
                    saved.ClassId, saved.ClassOccurrenceId, saved.ClassOccurrenceId, saved.ClassLevel,
                    context.Primary, new Dictionary<string, string>(), "project"), saved.Earned, saved.AcceptedEvents);
                if (verified is null) return null;
                history = verified;
            }
            else if (context.TrainingProjection?["classDecisionTracks"] is JsonArray { Count: > 0 })
                return null;
            var attackInputsComplete = context.AttackInputsComplete &&
                (saved.Magic is null || saved.Magic.ScopeId == context.CharacterId.ToString("D") &&
                    saved.Magic.Fingerprint == context.Fingerprint &&
                    saved.Magic.Occurrences.All(e => e.Phase == CharacterMagicEffectPhase.Terminated));
            var request = JsonSerializer.SerializeToElement(new
            {
                context.CharacterId, context.CharacterRevision, context.OriginRevision,
                context.RulesetId, context.Fingerprint,
                savedSources = new { context.Primary, saved.OriginProfile, history, attackInputsComplete }
            }, Wire);
            return await gateway.ResolveNativeCharacterTrainingAsync(request, token);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or
            KeyNotFoundException or RulesCoreGatewayException) { return null; }
    }

    internal static async Task<Outcome> ResolveAsync(INativeRulesCoreGateway gateway,
        CharacterBuildView build, CharacterStateView state, string rulesetId, string fingerprint,
        long originRevision, IReadOnlyDictionary<string, int> scores,
        IReadOnlyList<CharacterAdvancementEntryView> advancements,
        IReadOnlyList<string> selectedOptions, CancellationToken cancellationToken,
        NativeInventoryPresentation.ArmorPreviewInput? armor = null,
        NativeSavedTrainingSnapshot? savedSources = null,
        NativeClassDecisionPrimarySnapshot? sourcePrimary = null, string? projectedArmorHoldingId = null)
    {
        if (build.CharacterId != state.CharacterId || build.MutationRevision is not >= 0 ||
            state.MutationRevision != build.MutationRevision || originRevision < 1)
            return new(null, "unverified-authority:training-snapshot");
        try
        {
            var composedSources = savedSources is not null && sourcePrimary is not null;
            var json = composedSources
                ? await ResolveSavedSourcesAsync(gateway, sourcePrimary!, savedSources!, cancellationToken)
                : await gateway.ResolveNativeCharacterTrainingAsync(
                JsonSerializer.SerializeToElement(new
                {
                    characterId = build.CharacterId,
                    originRevision,
                    characterRevision = build.MutationRevision.Value,
                    rulesetId, fingerprint
                }, Wire), cancellationToken);
            if (json is not JsonObject envelope ||
                envelope["hostRejected"]?.GetValue<bool>() == true ||
                envelope["error"] is not null)
                return new(null, "unverified-authority:training");
            if (envelope["contractVersion"]?.GetValue<int>() != 1 ||
                !Guid.TryParse(envelope["characterId"]?.GetValue<string>(), out var characterId) ||
                characterId != build.CharacterId ||
                envelope["originRevision"]?.GetValue<long>() != originRevision ||
                envelope["characterRevision"]?.GetValue<long>() != build.MutationRevision ||
                envelope["rulesetId"]?.GetValue<string>() != rulesetId ||
                envelope["fingerprint"]?.GetValue<string>() != fingerprint ||
                envelope["committed"]?.GetValue<bool>() != false ||
                envelope["effectiveMechanicsReady"]?.GetValue<bool>() != false ||
                envelope["supportedScope"]?.GetValue<string>() != (composedSources
                    ? "verified-ordinary-armor-training" : "verified-primary-training") ||
                !composedSources && envelope["lifeExperiences"] is not JsonObject ||
                envelope["result"] is not JsonObject result ||
                result["status"]?.GetValue<string>() != "resolved" ||
                result["composedPrimary"] is not JsonObject primary ||
                result["projection"] is not JsonObject projection ||
                primary["rulesetId"]?.GetValue<string>() != rulesetId ||
                primary["fingerprint"]?.GetValue<string>() != fingerprint ||
                projection["rulesetId"]?.GetValue<string>() != rulesetId ||
                projection["fingerprint"]?.GetValue<string>() != fingerprint ||
                projection["contractVersion"]?.GetValue<int>() != 1 ||
                projection["status"]?.GetValue<string>() is not ("resolved" or "partial"))
                return new(null, "invalid-native-response:training");

            var nativeScores = primary["abilityScores"]?.Deserialize<Dictionary<string, int>>(Wire);
            var nativeAdvancements = primary["advancements"]?.Deserialize<Advancement[]>(Wire);
            var nativeChoices = primary["selectedOptions"]?.Deserialize<string[]>(Wire) ?? [];
            var expectedAdvancements = advancements.Select(entry =>
                new Advancement(entry.RuleConceptKey, entry.Level!.Value, entry.Id.ToString("D")));
            // A verified training composition may not silently replace our
            // other numeric inputs. Effective score composition needs its own
            // authority scope, rather than accepting an arbitrary difference.
            if (nativeScores is null || nativeScores.Count != scores.Count ||
                nativeScores.Any(e => !scores.TryGetValue(e.Key, out var score) || score != e.Value) ||
                nativeAdvancements is null || !nativeAdvancements.SequenceEqual(expectedAdvancements) ||
                !nativeChoices.Order(StringComparer.Ordinal).SequenceEqual(selectedOptions.Order(StringComparer.Ordinal)))
                return new(null, "unverified-authority:training-primary-mismatch");
            // The saved-source armor scope has not verified the independent Skill
            // and Competency maps. Never promote it to full primary authority.
            VerifiedPrimaryProjectionInputs? inputs = null;
            if (!composedSources)
            {
                var skills = ReadMap(primary["skills"]);
                var competencies = ReadMap(primary["competencies"]);
                if (skills is null || competencies is null)
                    return new(null, "invalid-native-response:training-map");
                inputs = new(build, state, rulesetId, fingerprint, originRevision, skills, competencies);
            }
            if (armor is null ||
                primary["armorPreview"]?.Deserialize<NativeInventoryPresentation.ArmorPreviewInput>(Wire) != armor ||
                primary["inventoryOccurrences"]?.Deserialize<NativeInventoryPresentation.Input[]>(Wire) is not { } bound ||
                !bound.OrderBy(item => item.OccurrenceId, StringComparer.Ordinal).SequenceEqual(
                    NativeInventoryPresentation.CreateInput(state.InventoryItemOccurrences)
                        .OrderBy(item => item.OccurrenceId, StringComparer.Ordinal)) ||
                projection["effectiveEquipment"]?["coverageScope"]?.GetValue<string>() != "composed" ||
                projection["armorPreview"] is not JsonObject resolved ||
                projection["inventory"]?["items"] is not JsonArray items)
                return new(inputs, armor is null ? null : "unverified-authority:armor-training");
            // Consume accuracy only from the composed saved-source scope, never from
            // a public preview or a legacy training-only response.
            JsonObject? verifiedActions = null;
            JsonObject? verifiedSpellAccuracy = null;
            JsonObject? verifiedEquipment = null;
            if (composedSources && JsonNode.Parse(sourcePrimary!.Primary.GetRawText()) is JsonObject requested &&
                new[] { "abilityScoresAreBaseInputs", "abilityImprovements", "conditionIds",
                    "classEquipmentSelections", "equipmentDuplicateSelections" }
                    .All(key => JsonNode.DeepEquals(requested[key], primary[key])))
            {
                verifiedEquipment = projection["effectiveEquipment"] as JsonObject;
                if (sourcePrimary!.AttackInputsComplete)
                {
                    verifiedActions = projection["actionProjection"] as JsonObject;
                    verifiedSpellAccuracy = projection["ordinarySpellAccuracy"] as JsonObject;
                }
            }
            if ((projectedArmorHoldingId ?? armor.HoldingId) is not { } holdingId)
                return composedSources && resolved["status"]?.GetValue<string>() == "no-armor" &&
                    resolved["holdingId"] is null
                    ? new(inputs, null, VerifiedActions: verifiedActions, VerifiedSpellAccuracy: verifiedSpellAccuracy, VerifiedEquipment: verifiedEquipment)
                    : new(inputs, "unverified-authority:armor-training");
            if (resolved["status"]?.GetValue<string>() != "resolved" ||
                resolved["holdingId"]?.GetValue<string>() != holdingId)
                return new(inputs, "unverified-authority:armor-training");
            var item = items.OfType<JsonObject>().SingleOrDefault(value =>
                value["occurrenceId"]?.GetValue<string>() == holdingId);
            var coverage = item?["equipmentCoverage"] as JsonObject;
            // A complete scope must include the numerical level and consistent
            // binary consequences for the very same linked armor occurrence.
            // Never execute a partially populated or contradictory response.
            if (coverage is null ||
                coverage["scope"]?.GetValue<string>() != "composed" ||
                coverage["status"]?.GetValue<string>() != "resolved" ||
                coverage["trainingLevel"]?.GetValue<int>() is not int level || level < 0 ||
                item?["equipmentTypeId"]?.GetValue<string>() != resolved["equipmentTypeId"]?.GetValue<string>() ||
                resolved["equipmentTypeId"]?.GetValue<string>() is not { Length: > 0 } ||
                coverage["proficient"]?.GetValue<bool>() != (level > 0) ||
                resolved["proficient"]?.GetValue<bool>() != (level > 0) ||
                resolved["affectedSkillDisadvantage"]?.GetValue<bool>() != (level == 0) ||
                resolved["attackRollAdjustment"]?.GetValue<int>() is not int adjustment ||
                resolved["armorCheckPenalty"]?.GetValue<int>() is not int penalty ||
                adjustment != (level == 0 ? penalty : 0))
                return new(inputs, "invalid-native-response:armor-training");
            return new(inputs, null, resolved, coverage, verifiedActions, verifiedSpellAccuracy, verifiedEquipment);
        }
        catch (RulesCoreGatewayException error)
        {
            return new(null, error.StatusCode switch
            {
                409 or 412 => "ruleset-fingerprint-mismatch:training",
                401 or 403 or 422 => "unverified-authority:training",
                404 => "missing-native-content:training",
                >= 500 => "transport-failure:training",
                _ when error.InnerException is HttpRequestException or TaskCanceledException => "transport-failure:training",
                _ => "unverified-authority:training"
            });
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            return new(null, "invalid-native-response:training");
        }
    }

    private static Dictionary<string, VerifiedPrimaryTrainingInput>? ReadMap(JsonNode? node)
    {
        if (node is not JsonObject obj || obj.Count > 500) return null;
        var map = new Dictionary<string, VerifiedPrimaryTrainingInput>(StringComparer.Ordinal);
        foreach (var (id, item) in obj)
        {
            if (id.Length is < 1 or > 160 || item is not JsonObject value ||
                value["ranks"] is not JsonValue rank || !rank.TryGetValue<int>(out var ranks) ||
                ranks is < 0 or > 1_000_000 ||
                value["proficient"] is not JsonValue proficiency || !proficiency.TryGetValue<bool>(out var proficient) ||
                value["miscModifier"] is not JsonValue misc || !misc.TryGetValue<int>(out var modifier) ||
                modifier is < -1_000_000 or > 1_000_000)
                return null;
            var ability = value["ability"]?.GetValue<string>();
            if (ability is not null && ability is not ("strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma"))
                return null;
            map.Add(id, new(ranks, proficient, modifier, ability));
        }
        return map;
    }

    private sealed record Advancement(string ClassId, int Level, string OccurrenceId);
}
