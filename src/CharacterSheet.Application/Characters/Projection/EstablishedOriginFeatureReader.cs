using System.Text.Json;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Descriptive projection of the exact, already established primary profile.
/// The caller validates committed state. Descriptive values from the exact
/// persisted profile do not require a current catalog fingerprint.
/// Never read drafts/candidate offers or derive executable effects here.
/// </summary>
public static class EstablishedOriginFeatureReader
{
    /// <summary>Read the exact initial custom construction profile from server-owned
    /// persisted evidence. Never substitute an uncommitted preview or a changed form.</summary>
    public static bool TryGetCommittedConstructionProfile(JsonElement evidence, JsonElement committed,
        long revision, out JsonElement profile, out string? methodId)
    {
        profile = default;
        methodId = Text(evidence, "methodId");
        if (revision != 1 || methodId is not ("biological" or "construct-assembly") ||
            !Object(evidence, "nativeResult", out var nativeOrigin))
            return false;
        if (methodId == "construct-assembly")
        {
            if (!Object(nativeOrigin, "origin", out var constructOrigin))
                return false;
            nativeOrigin = constructOrigin;
        }
        return Object(nativeOrigin, "profile", out profile) &&
            committed.ValueKind == JsonValueKind.Object && JsonElement.DeepEquals(committed, profile);
    }

    public static IReadOnlyList<CharacterFeaturePresentationView> Read(JsonElement profile)
    {
        if (!Object(profile, "underlying", out var underlying) ||
            !Object(profile, "current", out var current) ||
            !JsonElement.DeepEquals(underlying, current) ||
            !current.TryGetProperty("inherentGrants", out var grants) ||
            grants.ValueKind != JsonValueKind.Array)
            return [];
        var entries = new List<CharacterFeaturePresentationView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var grant in grants.EnumerateArray())
        {
            if (!Object(grant, "identity", out var identity) ||
                !identity.TryGetProperty("kind", out var kind) ||
                !(kind.ValueKind == JsonValueKind.String && kind.GetString() == "Trait" ||
                  kind.ValueKind == JsonValueKind.Number && kind.TryGetInt32(out var number) && number == 1) ||
                Text(grant, "id") is not { Length: > 0 } id || !seen.Add(id) ||
                !Object(identity, "occurrence", out var occurrence) ||
                !Object(occurrence, "source", out var source) ||
                Text(source, "id") is not { Length: > 0 } sourceId)
                continue;
            var definition = Text(identity, "mechanicalDefinitionId") ?? Text(identity, "traitConceptId");
            var value = Object(grant, "effectiveValue", out var effect) ? effect : default;
            var name = Text(value, "name") ?? DisplayId(definition ?? Text(value, "id") ?? id);
            var fields = new List<DisplayFieldPresentationView>();
            if (Text(value, "description") is { Length: > 0 } description)
                fields.Add(new("description", "Rules", description));
            // Effective parameters, not a source's original offered defaults,
            // describe the configured trait (e.g. recombined damage and area).
            if (Object(grant, "parameters", out var parameters))
                foreach (var parameter in parameters.EnumerateObject())
                    fields.Add(new("parameter." + parameter.Name, DisplayId(parameter.Name), Format(parameter.Value)));
            if (grant.TryGetProperty("resolvedChoices", out var choices) && choices.ValueKind == JsonValueKind.Array)
                foreach (var choice in choices.EnumerateArray())
                    if (choice.TryGetProperty("selectedOptionIds", out var options) && options.ValueKind == JsonValueKind.Array)
                        fields.Add(new("choice." + (Text(choice, "requirementId") ?? "selection"),
                            "Selected options", string.Join(", ", options.EnumerateArray()
                                .Where(option => option.ValueKind == JsonValueKind.String)
                                .Select(option => option.GetString()))));
            fields.Add(new("execution", "Execution", "Established trait; use supported mechanics or manual adjudication. This entry does not execute the effect."));
            entries.Add(new("origin-grant:" + id, name, "origin-trait", "established",
                SourceConceptKey: definition ?? sourceId, GrantingSourceKind: "Origin",
                Effects: fields, SourceAttributions: [new("origin-grant:" + id, sourceId,
                    Detail: Text(occurrence, "occurrencePath"), PresentationRequired: true)]));
        }
        return entries;
    }

    private static bool Object(JsonElement parent, string key, out JsonElement value)
    {
        value = default;
        return parent.ValueKind == JsonValueKind.Object &&
            parent.TryGetProperty(key, out value) && value.ValueKind == JsonValueKind.Object;
    }

    private static string? Text(JsonElement parent, string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string DisplayId(string id)
    {
        var suffix = id[(id.LastIndexOf('.') + 1)..];
        var words = System.Text.RegularExpressions.Regex.Replace(suffix, "([a-z])([A-Z])", "$1 $2")
            .Split(['-', '_', ' '], StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? id : string.Join(" ", words.Select(word =>
            char.ToUpperInvariant(word[0]) + word[1..]));
    }

    private static string Format(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Object => string.Join(", ", value.EnumerateObject().Select(property =>
            DisplayId(property.Name) + ": " + Format(property.Value))),
        JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(Format)),
        _ => value.GetRawText()
    };
}
