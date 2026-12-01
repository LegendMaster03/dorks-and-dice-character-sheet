using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using CharacterSheet.Application.RulesCore;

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
                    Detail: spell.SourceId, PresentationRequired: true)],
                SpellConceptKey: ConceptKey(spell.SpellId));
        }).ToArray();
    }

    // Core's verified course uses unqualified native spell IDs. Qualification
    // is a transport convention, not a name-based or foreign-source lookup.
    private static string? ConceptKey(string spellId)
    {
        var id = spellId.StartsWith("spell.", StringComparison.Ordinal) ? spellId : "spell." + spellId;
        return id.Length is > 6 and <= 200 && id.Skip(6).All(c =>
            char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '.' or '_') ? id : null;
    }

    /// <summary>
    /// Enrich verified grants from their exact native catalog snapshot. The
    /// grant key, entitlement, unlock and independent ledger are unchanged.
    /// Missing or malformed references do not remove an established grant.
    /// </summary>
    public static async Task<IReadOnlyList<SpellcastingProfilePresentationView>> ResolveReferencesAsync(
        IReadOnlyList<SpellcastingProfilePresentationView> profiles,
        string rulesetId, string fingerprint,
        Func<string, CancellationToken, Task<JsonNode>> search,
        CancellationToken cancellationToken)
    {
        var ids = profiles.Select(p => p.SpellConceptKey).OfType<string>()
            .Distinct(StringComparer.Ordinal).ToArray();
        var references = new Dictionary<string, NativeSpellReferencePresentationView>(StringComparer.Ordinal);
        // Bound downstream work even for an unusually large Origin.
        foreach (var batch in ids.Chunk(8))
        {
            var resolved = await Task.WhenAll(batch.Select(async id =>
            {
                try
                {
                    var page = JsonSerializer.SerializeToElement(await search(id, cancellationToken));
                    return (Id: id, Reference: ReadReference(page, rulesetId, fingerprint, id));
                }
                catch (Exception error) when (error is RulesCoreGatewayException or JsonException or
                    InvalidOperationException or FormatException)
                {
                    return (Id: id, Reference: (NativeSpellReferencePresentationView?)null);
                }
            }));
            foreach (var result in resolved)
                if (result.Reference is { } reference) references[result.Id] = reference;
        }
        return profiles.Select(p => p.SpellConceptKey is { } key &&
            references.TryGetValue(key, out var reference)
                ? p with { SpellReference = reference } : p).ToArray();
    }

    private static NativeSpellReferencePresentationView? ReadReference(
        JsonElement page, string rulesetId, string fingerprint, string id)
    {
        static string? Text(JsonElement node, string key, int max = 240) =>
            node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var field) &&
            field.ValueKind == JsonValueKind.String && field.GetString() is { } value &&
            value.Length <= max && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
        static bool? Flag(JsonElement node, string key) =>
            node.TryGetProperty(key, out var field) && field.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? field.GetBoolean() : null;
        static string[]? Tags(JsonElement node, string key, Func<string, bool> valid)
        {
            if (!node.TryGetProperty(key, out var field) || field.ValueKind != JsonValueKind.Array ||
                field.GetArrayLength() is < 1 or > 12) return null;
            var result = new List<string>();
            foreach (var item in field.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { Length: > 0 and <= 64 } value ||
                    !valid(value)) return null;
                if (!result.Contains(value, StringComparer.Ordinal)) result.Add(value);
            }
            return result.ToArray();
        }
        if (page.ValueKind != JsonValueKind.Object ||
            !page.TryGetProperty("contractVersion", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v != 1 ||
            Text(page, "rulesetId") != rulesetId || Text(page, "fingerprint") != fingerprint ||
            Text(page, "category") != "spell" || !page.TryGetProperty("options", out var options) ||
            options.ValueKind != JsonValueKind.Array || options.GetArrayLength() > 100) return null;
        var matches = options.EnumerateArray().Where(option =>
            Text(option, "id") == id && Text(option, "kind") == "spell").ToArray();
        if (matches.Length != 1 || Text(matches[0], "name") is not { } name) return null;
        if (!matches[0].TryGetProperty("spellPresentation", out var facts) ||
            facts.ValueKind != JsonValueKind.Object) return new(name);
        int? level = facts.TryGetProperty("level", out var rawLevel) &&
            rawLevel.ValueKind == JsonValueKind.Number && rawLevel.TryGetInt32(out var n) &&
            n is >= 0 and <= 100 ? n : null;
        var url = Text(facts, "sourceUrl", 1000);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo)) url = null;
        return new(name, level, Text(facts, "school"), Text(facts, "castingTime"),
            Text(facts, "range"), Text(facts, "components"), Text(facts, "duration"),
            Text(facts, "sourceRelease"), url, Text(facts, "sourceAttribution", 1000),
            Text(facts, "sourceLicense", 80), Flag(facts, "ritual"), Flag(facts, "concentration"),
            Tags(facts, "attackKinds", x => x is "melee" or "ranged"),
            Tags(facts, "savingThrowAbilities", x => x is "strength" or "dexterity" or
                "constitution" or "intelligence" or "wisdom" or "charisma"),
            Tags(facts, "damageTypes", x => x.Any(char.IsAsciiLetterLower) && x.Trim() == x &&
                x.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or ' ')));
    }
}
