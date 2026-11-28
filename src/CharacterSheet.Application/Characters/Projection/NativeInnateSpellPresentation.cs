using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Maps a source-matched native spell course into read-only spellcasting cards.
/// This is entitlement presentation, not spell resolution or a resource ledger.
/// Never expose manual resource editors for these independently sourced grants.
/// </summary>
public static class NativeInnateSpellPresentation
{
    private sealed record Spell(string GrantId, string SourceId, string SpellId,
        string Availability, int UnlockCharacterLevel, string? SpellcastingAbility,
        bool AtWill, bool SlotCasting, int? FreeUsesPerRecharge,
        string? FreeUsesFormula, string? Recharge, int? FreeCastSpellLevel);

    private sealed record Course(string Status, int? CharacterLevel,
        Spell[] Spells, bool PreviewOnly);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<SpellcastingProfilePresentationView> Read(
        JsonElement? evaluatedCourse, int verifiedLevel)
    {
        if (evaluatedCourse is null || verifiedLevel is <= 0 or > 1000) return [];
        Course? course;
        try { course = evaluatedCourse.Value.Deserialize<Course>(Options); }
        catch (JsonException) { return []; }
        if (course is null || course.Status != "resolved" || !course.PreviewOnly ||
            course.CharacterLevel != verifiedLevel || course.Spells is null ||
            course.Spells.Any(spell => spell is null ||
                string.IsNullOrWhiteSpace(spell.GrantId) ||
                string.IsNullOrWhiteSpace(spell.SourceId) ||
                string.IsNullOrWhiteSpace(spell.SpellId) ||
                spell.UnlockCharacterLevel is <= 0 or > 1000 ||
                spell.Availability != (verifiedLevel >= spell.UnlockCharacterLevel
                    ? "available" : "locked")) ||
            course.Spells.Select(spell => spell.GrantId)
                .Distinct(StringComparer.Ordinal).Count() != course.Spells.Length)
            return [];

        return course.Spells.Select(spell =>
        {
            var fields = new List<DisplayFieldPresentationView>
            {
                new("availability", "Entitlement", spell.Availability == "available"
                    ? "Available" : $"Unlocks at character level {spell.UnlockCharacterLevel}"),
                new("execution", "Casting", "Executable casting is unavailable; entitlement only")
            };
            if (spell.AtWill) fields.Add(new("at-will", "Usage", "At will"));
            if (spell.FreeUsesPerRecharge is int uses)
                fields.Add(new("free-uses", "Free uses per recovery", uses.ToString(CultureInfo.InvariantCulture)));
            else if (spell.FreeUsesFormula is { } formula)
                fields.Add(new("free-uses", "Free uses per recovery", formula));
            if (spell.Recharge is { } recharge)
                fields.Add(new("recovery", "Authored recovery", recharge));
            if (spell.FreeCastSpellLevel is int castLevel)
                fields.Add(new("free-cast-level", "Free cast spell level", castLevel.ToString(CultureInfo.InvariantCulture)));
            if (spell.SlotCasting)
                fields.Add(new("slot-casting", "Slot casting", "Entitled when independently eligible slots exist"));
            return new SpellcastingProfilePresentationView(
                "innate." + spell.GrantId,
                "Innate — " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(spell.SpellId.Replace('-', ' ')),
                CastingSource: spell.SourceId,
                CastingAbility: spell.SpellcastingAbility,
                Metadata: fields,
                SourceAttributions: [new("origin-grant:" + spell.GrantId, "Native Origin spell grant",
                    Detail: spell.SourceId, PresentationRequired: true)]);
        }).ToArray();
    }
}
