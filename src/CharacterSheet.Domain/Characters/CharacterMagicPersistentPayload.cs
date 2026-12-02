using System.Text.Json;

namespace CharacterSheet.Domain.Characters;

// C's frozen persistent effect plan, retained without evaluating any dice,
// scaling, modifiers or future applications in Character Sheet.
public sealed record CharacterMagicValue(int Base, int PerActualTier = 0,
    CharacterMagicValueStep[]? Steps = null, bool AddCastingAbility = false,
    string? CasterLevelRationale = null);
public sealed record CharacterMagicValueStep(int Axis, int At, int Add);
public sealed record CharacterMagicMagnitude(CharacterMagicValue Dice, int Faces, CharacterMagicValue Flat);
public sealed record CharacterMagicComponent(string Id, int Kind, int Timing, int Trigger,
    CharacterMagicMagnitude? Magnitude = null, string? PropertyId = null, int? ModifierOperation = null);
public sealed record CharacterMagicPersistentPlan(string CastId, string DefinitionId, string SpellId,
    string SourceOccurrenceId, string CasterId, string TargetId, int ActualTier, int EffectiveTier,
    int DurationSeconds, bool Concentration, CharacterMagicComponent[] Components);

/// <summary>Exact frozen C payload associated with one D occurrence. Source
/// release/page and form are independently verified by the cast authority.
/// This is not a modifier contribution, a roll or an execution permission.</summary>
public sealed record CharacterMagicPersistentPayload(string OccurrenceId, string GrantId,
    string SourceId, string SourceRelease, int SourcePage, string FormId, CharacterMagicPersistentPlan Plan)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static bool Id(string? x) => x is { Length: > 0 and <= 256 } &&
        x == x.Trim() && !x.Any(char.IsControl);
    private static bool Frozen(CharacterMagicValue? value) => value is not null &&
        value.Base is >= -1_000_000 and <= 1_000_000 && value.PerActualTier == 0 &&
        (value.Steps is null || value.Steps.Length == 0) && !value.AddCastingAbility &&
        value.CasterLevelRationale is null;

    public string Encode(CharacterMagicOccurrence occurrence)
    {
        if (occurrence is null || OccurrenceId != occurrence.Id || !Id(GrantId) ||
            !Id(SourceId) || SourceId != occurrence.SourceId ||
            !Id(SourceRelease) || SourcePage <= 0 || !Id(FormId) ||
            Plan is not { } plan || !Id(plan.CastId) || !Id(plan.SpellId) ||
            plan.DefinitionId != occurrence.EffectId ||
            plan.SourceOccurrenceId != occurrence.SourceOccurrenceId ||
            plan.CasterId != occurrence.CasterId ||
            occurrence.RecipientIds is not { Length: 1 } || plan.TargetId != occurrence.RecipientIds[0] ||
            plan.ActualTier != occurrence.PaidTier || plan.EffectiveTier != occurrence.EffectiveMagicalLevel ||
            plan.DurationSeconds <= 0 || occurrence.ExpiresAt is null ||
            occurrence.Phase == CharacterMagicEffectPhase.Pending ||
            plan.Concentration != occurrence.Maintenance.Any(m => m.Kind == 0) ||
            plan.Components is not { Length: >= 1 and <= 100 } ||
            plan.Components.Any(c => c is null || !Id(c.Id) || c.Timing != 1 ||
                c.Kind is < 0 or > 5 || c.Trigger is < 0 or > 2 ||
                c.PropertyId is not null && !Id(c.PropertyId) ||
                c.ModifierOperation is < 0 or > 1 ||
                c.Magnitude is { } m && (!Frozen(m.Dice) || !Frozen(m.Flat) ||
                    m.Dice.Base is < 0 or > 100 || m.Faces is < 1 or > 1000)) ||
            plan.Components.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != plan.Components.Length)
            throw new ArgumentException("Persistent spell payload does not match its lifecycle occurrence.");
        return JsonSerializer.Serialize(this, Wire);
    }
}
