using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Bounded C/D integration: one verified self-targeted ongoing
/// effect, no immediate mixed outcomes. Does not apply ongoing modifiers.
/// The independently verified D establishment must match C's frozen plan.
/// Actual duration-to-scope-tick mapping remains the authority's decision.</summary>
public static class NativePersistentMagicEffectTranslator
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    public static CharacterMagicPersistentPayload? Translate(CharacterStateView saved,
        CharacterMagicCastContext cast, string definitionId, string sourceRelease, int sourcePage,
        JsonNode result, CharacterMagicOccurrence occurrence)
    {
        try
        {
            var id = cast.Identity;
            if (saved.ReadOnly || saved.MutationRevision is not >= 0 ||
                id.CasterId != saved.CharacterId.ToString("D") || id.TargetRef != id.CasterId ||
                id.EncounterId is not null || result["status"]?.GetValue<string>() != "resolved" ||
                result["castId"]?.GetValue<string>() != id.EventId ||
                result["definitionId"]?.GetValue<string>() != definitionId ||
                result["sourceRelease"]?.GetValue<string>() != sourceRelease ||
                result["sourcePage"]?.GetValue<int>() != sourcePage ||
                result["targets"] is not JsonArray { Count: 1 } targets ||
                targets[0]?["targetId"]?.GetValue<string>() != id.TargetRef ||
                targets[0]?["deliveryOutcome"]?.GetValue<string>() != "full" ||
                targets[0]?["outcomes"] is not JsonArray { Count: 0 } ||
                result["persistent"] is not JsonArray { Count: 1 } persistent ||
                persistent[0]?.Deserialize<CharacterMagicPersistentPlan>(Wire) is not { } plan ||
                plan.CastId != id.EventId || plan.DefinitionId != definitionId || plan.SpellId != id.SpellId ||
                plan.SourceOccurrenceId != id.OccurrenceId || plan.CasterId != id.CasterId ||
                plan.TargetId != id.TargetRef || plan.ActualTier != id.ActualTier ||
                plan.EffectiveTier != cast.EffectiveTier || occurrence.Phase != CharacterMagicEffectPhase.Active ||
                occurrence.SourceId != cast.SourceId)
                return null;
            var payload = new CharacterMagicPersistentPayload(occurrence.Id, id.GrantId, cast.SourceId,
                sourceRelease, sourcePage, id.FormId, plan);
            payload.Encode(occurrence);
            return payload;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException)
        { return null; }
    }
}
