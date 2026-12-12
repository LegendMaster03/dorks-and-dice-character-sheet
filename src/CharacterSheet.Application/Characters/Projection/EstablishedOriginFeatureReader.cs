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

    /// <summary>
    /// A committed custom profile also retains the exact native evaluated
    /// candidates. Use these only for attribution of its actual contributing
    /// occurrences and configured parameters, never as additional grants.
    /// </summary>
    public static IReadOnlyList<CharacterFeaturePresentationView> ReadCommittedConstruction(
        JsonElement evidence, JsonElement committed, long revision)
    {
        if (!TryGetCommittedConstructionProfile(evidence, committed, revision, out var profile, out var methodId))
            return [];
        Object(evidence, "nativeResult", out var nativeOrigin);
        if (methodId == "construct-assembly" && Object(nativeOrigin, "origin", out var origin))
            nativeOrigin = origin;
        return Read(profile, Object(nativeOrigin, "evaluatedProposal", out var proposal) ? proposal : null,
            Object(evidence, "traitPresentation", out var presentation) ? presentation : null);
    }

    public static IReadOnlyList<CharacterFeaturePresentationView> Read(JsonElement profile, JsonElement? presentation = null) => Read(profile, null, presentation);

    private static IReadOnlyList<CharacterFeaturePresentationView> Read(JsonElement profile, JsonElement? evaluatedProposal, JsonElement? presentation)
    {
        if (!Object(profile, "underlying", out var underlying) ||
            !Object(profile, "current", out var current) ||
            !JsonElement.DeepEquals(underlying, current) ||
            !current.TryGetProperty("inherentGrants", out var grants) ||
            grants.ValueKind != JsonValueKind.Array)
            return [];
        var candidateSources = new Dictionary<string, (string SourceId, string? OccurrencePath)>(StringComparer.Ordinal);
        if (evaluatedProposal is { ValueKind: JsonValueKind.Object } proposal)
        {
            // Inherited offers may share one canonical trait occurrence
            // (e.g. Dragonborn) while distinct ancestry contributors supply
            // its parameters. Preserve both identities in the attribution.
            var contributorsById = new Dictionary<string, string>(StringComparer.Ordinal);
            if (proposal.TryGetProperty("contributors", out var contributingSources) &&
                contributingSources.ValueKind == JsonValueKind.Array)
                foreach (var contributor in contributingSources.EnumerateArray())
                    if (Text(contributor, "id") is { Length: > 0 } contributorId &&
                        Object(contributor, "source", out var sourceReference) &&
                        Text(sourceReference, "id") is { Length: > 0 } contributorSourceId)
                        contributorsById.TryAdd(contributorId, contributorSourceId);
            if (proposal.TryGetProperty("candidates", out var candidates) && candidates.ValueKind == JsonValueKind.Array)
                foreach (var candidate in candidates.EnumerateArray())
                    if (Text(candidate, "id") is { Length: > 0 } candidateId &&
                        Object(candidate, "identity", out var candidateIdentity) &&
                        Object(candidateIdentity, "occurrence", out var candidateOccurrence) &&
                        Object(candidateOccurrence, "source", out var candidateSource) &&
                        Text(candidateSource, "id") is { Length: > 0 } candidateSourceId)
                    {
                        var attributedSource = Text(candidate, "contributorId") is { } selectedContributorId &&
                            contributorsById.TryGetValue(selectedContributorId, out var contributorSource)
                            ? contributorSource : candidateSourceId;
                        var path = Text(candidateOccurrence, "occurrencePath");
                        candidateSources.TryAdd(candidateId, (attributedSource,
                            attributedSource == candidateSourceId ? path : candidateSourceId + " " + path));
                    }
        }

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
            var definition = Text(identity, "mechanicalDefinitionId");
            var value = Object(grant, "effectiveValue", out var effect) ? effect : default;
            var name = Text(value, "name") ?? DisplayId(definition ?? Text(value, "id") ?? id);
            var fields = new List<DisplayFieldPresentationView>();
            var description = Description(presentation, id, definition, value, false);
            if (description is { Length: > 0 })
                fields.Add(new("description", "Rules", description));
            var alternate = Description(presentation, id, definition, value, true);
            if (alternate is { Length: > 0 })
                fields.Add(new("alternateStrikeDescription", "Alternate strike", alternate));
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
            var attributions = new List<SourceAttributionPresentationView>
            {
                new("origin-grant:" + id, sourceId, Detail: Text(occurrence, "occurrencePath"), PresentationRequired: true)
            };
            var contributors = grant.TryGetProperty("sourceCandidateIds", out var contributing) &&
                contributing.ValueKind == JsonValueKind.Array
                ? contributing.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String)
                    .Select(value => value.GetString()!).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            var attributedCandidates = new HashSet<string>(StringComparer.Ordinal);
            if (Object(grant, "parameterSources", out var parameterSources))
                foreach (var parameter in parameterSources.EnumerateObject())
                {
                    if (parameter.Value.ValueKind != JsonValueKind.String ||
                        parameter.Value.GetString() is not { } candidateId ||
                        !contributors.Contains(candidateId) || !candidateSources.TryGetValue(candidateId, out var contributor))
                        continue;
                    attributedCandidates.Add(candidateId);
                    attributions.Add(new("origin-grant:" + id + ":parameter:" + parameter.Name,
                        contributor.SourceId, Detail: DisplayId(parameter.Name) + " — " + contributor.OccurrencePath,
                        PresentationRequired: true));
                }
            foreach (var candidateId in contributors.Order(StringComparer.Ordinal))
                if (!attributedCandidates.Contains(candidateId) && candidateSources.TryGetValue(candidateId, out var contributor) &&
                    contributor.SourceId != sourceId)
                    attributions.Add(new("origin-grant:" + id + ":contributor:" + candidateId,
                        contributor.SourceId, Detail: contributor.OccurrencePath, PresentationRequired: true));
            entries.Add(new("origin-grant:" + id, name, "origin-trait", "established",
                SourceConceptKey: definition ?? sourceId, GrantingSourceKind: "Origin",
                Effects: fields, SourceAttributions: attributions));
        }
        return entries;
    }

    // The sidecar is only descriptive evidence for the same verified grant.
    private static string? Description(JsonElement? presentation, string id, string? definition, JsonElement value, bool alternate)
    {
        const string unresolved = "Description configuration unresolved.";
        string? authored = alternate
            ? Object(value, "alternateStrikeMode", out var mode) ? Text(mode, "description") : null
            : Text(value, "description");
        if (definition is not null && presentation is { } sidecar &&
            Object(sidecar, "manifested", out var manifested) &&
            manifested.TryGetProperty("current", out var current) && current.ValueKind == JsonValueKind.Array)
        {
            var matches = current.EnumerateArray().Where(entry =>
                Text(entry, "occurrenceId") == id && Text(entry, "traitId") == definition).ToArray();
            if (matches.Length == 1 && Object(matches[0], alternate ?
                "alternateStrikeModeDescriptionPresentation" : "descriptionPresentation", out var description))
            {
                if (description.TryGetProperty("validTemplate", out var valid) && valid.ValueKind == JsonValueKind.True &&
                    description.TryGetProperty("isResolved", out var resolved) && resolved.ValueKind == JsonValueKind.True &&
                    description.TryGetProperty("unresolvedPaths", out var paths) && paths.ValueKind == JsonValueKind.Array &&
                    paths.GetArrayLength() == 0 && Text(description, "text") is { } prose &&
                    !prose.Contains('{') && !prose.Contains('}'))
                    return prose;
                return unresolved;
            }
        }
        return authored is not null && (authored.Contains('{') || authored.Contains('}')) ? unresolved : authored;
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
