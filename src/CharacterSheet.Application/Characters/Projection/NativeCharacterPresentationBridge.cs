using CharacterSheet.Domain.Characters;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Persistence;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Read-only native projection for verified native class identities. This does not
/// convert saved legacy concept keys, alter persistence, or infer missing rules.
/// </summary>
public static class NativeCharacterPresentationBridge
{
    private static IReadOnlyList<CharacterRuleChoicePresentationView> ReadAbilityImprovementChoices(
        JsonNode projection, string prefix)
    {
        if (projection["abilityImprovementChoices"] is not JsonArray entries) return [];
        var choices = new List<CharacterRuleChoicePresentationView>();
        foreach (var entry in entries)
        {
            if (ReadText(entry, "key") is not { Length: > 0 } key ||
                ReadText(entry, "classId") is not { Length: > 0 } classId ||
                ReadInt(entry, "classLevel") is not int level || level < 1 ||
                ReadText(entry, "status") is not ("resolved" or "incomplete" or "invalid" or "source-unavailable") ||
                entry?["options"] is not JsonArray nativeOptions) continue;
            var options = nativeOptions.Select(option =>
                new CharacterRuleChoiceOptionPresentationView(ReadText(option, "value") ?? "",
                    ReadText(option, "displayName") ?? "")).Where(option =>
                        option.Value.Length > 0 && option.DisplayName.Length > 0).ToArray();
            // Each level has its own choice group: a later legitimate ASI
            // may increase the same ability again.
            choices.Add(new(prefix + key, prefix + key,
                $"Level {level} Ability Score Improvement", "ability-score",
                ReadText(entry, "status")!, options, ReadText(entry, "selectedValue"),
                SourceConceptKey: classId));
        }
        return choices;
    }

    private static IReadOnlyList<CharacterRuleChoicePresentationView> ReadClassSkillChoices(
        JsonNode projection, string prefix)
    {
        if (projection["classSkillChoices"] is not JsonArray entries) return [];
        var result = new List<CharacterRuleChoicePresentationView>();
        foreach (var entry in entries)
        {
            if (ReadText(entry, "key") is not { Length: > 0 } key ||
                ReadText(entry, "classId") is not { Length: > 0 } classId ||
                ReadText(entry, "occurrenceId") is not { Length: > 0 } occurrence ||
                ReadText(entry, "status") is not ("resolved" or "incomplete" or "invalid" or "source-unavailable") ||
                entry?["options"] is not JsonArray options) continue;
            var slot = key[(key.LastIndexOf(':') + 1)..];
            result.Add(new(prefix + key, prefix + occurrence, "Class Skill Proficiency " + slot,
                "class-skill-proficiency", ReadText(entry, "status")!,
                options.Where(option => ReadText(option, "value") is { Length: > 0 } &&
                    ReadText(option, "displayName") is { Length: > 0 })
                    .Select(option => new CharacterRuleChoiceOptionPresentationView(
                        ReadText(option, "value")!, ReadText(option, "displayName")!)).ToArray(),
                ReadText(entry, "selectedValue"), SourceConceptKey: classId));
        }
        return result;
    }

    private static IReadOnlyList<CharacterRuleChoicePresentationView> ReadDuplicateSkillChoices(
        JsonNode projection, string prefix)
    {
        if (projection["skillDuplicateChoices"] is not JsonArray entries) return [];
        var result = new List<CharacterRuleChoicePresentationView>();
        foreach (var entry in entries)
        {
            if (ReadText(entry, "key") is not { Length: > 0 } key ||
                ReadText(entry, "originalSkillId") is not { Length: > 0 } original ||
                ReadText(entry, "status") is not ("resolved" or "incomplete" or "invalid") ||
                entry?["options"] is not JsonArray options) continue;
            result.Add(new(prefix + key, prefix, "Replacement for duplicate " +
                string.Join(" ", original[(original.LastIndexOf('.') + 1)..].Split('-').Select(Display)),
                "skill-duplicate-replacement", ReadText(entry, "status")!,
                options.Where(option => ReadText(option, "value") is { Length: > 0 } &&
                    ReadText(option, "displayName") is { Length: > 0 })
                    .Select(option => new CharacterRuleChoiceOptionPresentationView(
                        ReadText(option, "value")!, ReadText(option, "displayName")!)).ToArray(),
                ReadText(entry, "selectedValue"), SourceConceptKey: ReadText(entry, "sourceId")));
        }
        return result;
    }

    private static NativeClassConfigurationPresentationView ReadNativeClassConfiguration(
        JsonNode projection, bool unmappedChoices)
    {
        if (projection["requiredChoices"] is not JsonArray required ||
            projection["issues"] is not JsonArray issues ||
            unmappedChoices)
            return new("unavailable", [], ["Saved class choices could not be verified."]);

        var requirements = required.Select(item =>
            item is JsonValue value && value.TryGetValue<string>(out var key) ? key : null).ToArray();
        if (requirements.Any(string.IsNullOrWhiteSpace))
            return new("unavailable", [], ["Native class requirements could not be read."]);

        var classIssues = issues.Where(issue =>
            NativeCharacterOptionSelections.BlocksNativeOptionMechanics(ReadText(issue, "code")) ||
            ReadText(issue, "code") is "class-derived-results-withheld" or "grant-definition-unavailable")
            .ToArray();
        var unavailable = classIssues.Any(issue => ReadText(issue, "code") is
            "class-derived-results-withheld" or "grant-definition-unavailable" or
            "option-evaluation-unavailable" or "option-advancement-unresolved" or
            "invocation-cost-unresolved" or "option-not-native");
        var messages = classIssues.Select(issue =>
            (ReadText(issue, "path") is { Length: > 0 } path ? path + ": " : "") +
            (ReadText(issue, "detail") ?? "Native class configuration could not be verified.")).ToArray();
        return new(unavailable ? "unavailable" : classIssues.Length > 0 ? "invalid" :
            requirements.Length > 0 ? "incomplete" : "resolved",
            requirements.Select(key => key!).ToArray(), messages);
    }

    private const string ManualDefensePrefix = "native-defense.";
    private static readonly HashSet<string> ManualDefenseKeys = new(StringComparer.Ordinal)
    {
        "armor", "shield", "natural-armor", "dexterity", "dodge", "size", "deflection"
    };

    internal static bool IsManualDefenseKey(string key) =>
        key.StartsWith(ManualDefensePrefix, StringComparison.Ordinal) &&
        ManualDefenseKeys.Contains(key[ManualDefensePrefix.Length..]);

    private static readonly string[] Abilities =
        ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"];
    private static readonly string[] Saves =
        ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma",
         "fortitude", "reflex", "will"];
    private static readonly Regex ClassId = new(
        @"^class\.[a-z0-9-]+(?:\.[a-z0-9-]+)*$",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public sealed record Outcome(
        string Status,
        CharacterMechanicsPresentationView? Mechanics,
        string? Message = null,
        IReadOnlyDictionary<string, string>? NativeClassNames = null,
        IReadOnlyList<string>? Diagnostics = null,
        int? VerifiedTotalLevel = null,
        string? NativeFingerprint = null,
        [property: System.Text.Json.Serialization.JsonIgnore] JsonNode? RestProjection = null,
        [property: System.Text.Json.Serialization.JsonIgnore] NativeClassDecisionPrimarySnapshot? DecisionPrimary = null,
        [property: System.Text.Json.Serialization.JsonIgnore] JsonNode? ResourceChange = null);

    public static async Task<Outcome> ProjectAsync(
        INativeRulesCoreGateway gateway,
        CharacterBuildView build,
        CharacterStateView? state,
        CancellationToken cancellationToken,
        bool hasCommittedOrigin = false,
        VerifiedOriginProjectionContext? originProjection = null,
        long? committedOriginRevision = null,
        bool routineStateUnavailable = false,
        VerifiedPrimaryProjectionInputs? verifiedInputs = null,
        JsonObject? savedLifeTraining = null,
        string? taskTrainingKey = null,
        string? taskAbility = null,
        INativeClassDecisionAuthority? classDecisionAuthority = null,
        NativeBoundResourceAction? resourceAction = null,
        NativeSavedTrainingSnapshot? savedTrainingSources = null)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(build);

        // The caller may only use these native scalars alongside authenticated
        // committed Origin state. Exact catalog identity is checked again
        // below when the character projector independently loads its snapshot.
        // The authenticated caller supplies the current saved revision.
        // A projection is not verified without two matching positive revisions;
        // in particular, an omitted revision must not bypass this gate.
        var originRevisionUnverified = hasCommittedOrigin && originProjection is not null &&
            (committedOriginRevision is not > 0 ||
             originProjection.CommittedRevision is not > 0 ||
             originProjection.CommittedRevision != committedOriginRevision);
        var originIntrinsics = hasCommittedOrigin && !originRevisionUnverified
            ? originProjection?.Intrinsics : null;
        var lowLightVision = hasCommittedOrigin && !originRevisionUnverified
            ? originProjection?.LowLightVision : null;
        var tremorsense = hasCommittedOrigin && !originRevisionUnverified
            ? originProjection?.Tremorsense : null;
        var darkvision = hasCommittedOrigin && !originRevisionUnverified
            ? originProjection?.Darkvision : null;

        // Even with no Class or abilities, an authorized native Origin's
        // walking speed must go through the Core kernel: active conditions can
        // suppress or change effective movement. Never display a raw base
        // speed in the effective Movement collection as a shortcut.
        if (build.ProgressionEntries.Count == 0 && build.BaseAbilityScoreInputs.Count == 0 &&
            build.FoundationalSelections.Count == 0 && build.UpbringingId is null &&
            !(state?.RulesInputs?.Any(input => input.Kind is
                CharacterRulesInputKinds.CompetencyRank or CharacterRulesInputKinds.Training) ?? false) &&
            !(hasCommittedOrigin && originIntrinsics is not null))
            return hasCommittedOrigin
                ? new("partial", null,
                    "An initial Origin is committed, but its native Species/Ancestry characteristics and other trait effects remain unverified or unprojected.")
                : new("unconfigured", null,
                    "Set base ability scores and choose a starting class to calculate character mechanics.");

        // Preserve every saved selection. If a record can not be translated
        // unambiguously, do not submit a partial class history as a complete one.
        var unsupportedProgression = build.ProgressionEntries.Any(entry =>
            entry.Kind != CharacterBuildAdvancementKinds.Class ||
            entry.Level is not > 0 ||
            !ClassId.IsMatch(entry.RuleConceptKey));
        if (unsupportedProgression)
            return new("unavailable", null,
                "Saved advancement contains rule identities or progression types that are not yet mapped to native Rules Core.");

        var metadata = await gateway.GetNativeRulesetAsync(cancellationToken);
        var rulesetId = ReadText(metadata, "rulesetId");
        var fingerprint = ReadText(metadata, "fingerprint");
        if (ReadInt(metadata, "contractVersion") != 1 ||
            string.IsNullOrWhiteSpace(rulesetId) ||
            fingerprint is null || !Regex.IsMatch(fingerprint, "^[0-9a-f]{64}$") ||
            metadata["capabilities"]?["characterProjection"]?.GetValue<bool>() != true)
            throw new RulesCoreGatewayException("Rules Core returned invalid native projection metadata.");

        // The native catalog can change between the authorized Origin review
        // and this character projection. Keep independently supported Class
        // values, but never combine a stale Origin base speed with a different
        // native condition or Character projection catalog.
        var originCatalogChanged = originIntrinsics is not null &&
            (originProjection!.RulesetId != rulesetId ||
             originProjection.Fingerprint != fingerprint);
        if (originCatalogChanged)
        {
            originIntrinsics = null;
            lowLightVision = null;
            tremorsense = null;
            darkvision = null;
        }

        // A Sheet deploy may precede Core's manual release. Only expose native
        // condition numbers when Core advertises per-value invalidation; older
        // Core versions keep the previous conservative presentation behavior.
        var isolatesConditionValues = metadata["capabilities"]?["conditionValueIsolation"]
            is JsonValue isolation && isolation.TryGetValue<bool>(out var supported) && supported;
        var classEntries = build.ProgressionEntries
            .OrderBy(entry => entry.Ordinal ?? int.MaxValue)
            .ThenBy(entry => entry.Id)
            .ToArray();
        var classNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var hitDieFaces = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var classId in classEntries.Select(entry => entry.RuleConceptKey)
                     .Distinct(StringComparer.Ordinal))
        {
            var options = await gateway.SearchNativeOptionsAsync(
                fingerprint, "class", classId, 100, 0, cancellationToken);
            if (ReadText(options, "fingerprint") != fingerprint ||
                ReadText(options, "rulesetId") != rulesetId ||
                options["options"] is not JsonArray items)
                throw new RulesCoreGatewayException("Rules Core returned a mismatched native class catalog.");
            var matchingClass = items.FirstOrDefault(option =>
                ReadText(option, "id") == classId && ReadText(option, "kind") == "class");
            var name = ReadText(matchingClass, "name");
            if (string.IsNullOrWhiteSpace(name))
                return new("unavailable", null,
                    "A saved class does not have a verified native class identity; no automatic conversion was applied.");
            classNames.Add(classId, name);
            if (ReadInt(matchingClass, "hitDieFaces") is int faces && faces > 0)
                hitDieFaces.Add(classId, faces);
        }

        var abilityGroups = build.BaseAbilityScoreInputs
            .Where(entry => Abilities.Contains(entry.AbilityKey, StringComparer.Ordinal))
            .GroupBy(entry => entry.AbilityKey, StringComparer.Ordinal).ToArray();
        // A duplicate identity is not a license to pick a different score.
        // Withhold that ambiguous ability only; an unknown legacy key cannot
        // invalidate the other five independent native ability inputs.
        var invalidAbilityIdentities = build.BaseAbilityScoreInputs.Count != abilityGroups.Length;
        var abilities = abilityGroups.Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Score, StringComparer.Ordinal);

        var trainingCatalog = await LoadNativeTrainingCatalogAsync(
            gateway, rulesetId, fingerprint, cancellationToken);
        var nativeChoices = NativeCharacterOptionSelections.FromState(state);
        var storedRanks = (state?.RulesInputs ?? [])
            .Where(input => input.Kind == CharacterRulesInputKinds.CompetencyRank &&
                input.IntegerValue is not null)
            .GroupBy(input => input.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => group.OrderByDescending(input => input.UpdatedAt)
                    .First().IntegerValue!.Value, StringComparer.Ordinal);
        var allocatedRanks = new Dictionary<string, int>(storedRanks, StringComparer.Ordinal);
        var trained = (state?.RulesInputs ?? [])
            .Where(input => input.Kind == CharacterRulesInputKinds.Training &&
                input.BooleanValue != false)
            .Select(input => input.Key).ToHashSet(StringComparer.Ordinal);
        var skillIds = trainingCatalog.Where(item => item.Kind == "skill")
            .Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var competencyIds = trainingCatalog.Where(item => item.Kind == "competency")
            .Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var trainingIds = skillIds.Concat(competencyIds).ToHashSet(StringComparer.Ordinal);
        // The ordinary owner-held projection does not require a full-character
        // authority provider. Explicitly supplied complete inputs remain a
        // supported contract for existing integrations; otherwise consume
        // independent native grants and saved allocations below.
        var verified = verifiedInputs is not null && state is not null &&
            ReferenceEquals(verifiedInputs.Build, build) && ReferenceEquals(verifiedInputs.State, state) &&
            state.CharacterId == build.CharacterId && verifiedInputs.RulesetId == rulesetId &&
            verifiedInputs.Fingerprint == fingerprint && verifiedInputs.OriginRevision == committedOriginRevision &&
            (!hasCommittedOrigin || originIntrinsics is not null) ? verifiedInputs : null;
        var effectiveScores = verified?.EffectiveAbilityScores is { } suppliedScores &&
            suppliedScores.Count == Abilities.Length && Abilities.All(key =>
                suppliedScores.TryGetValue(key, out var score) && score is >= 0 and <= 1000)
                ? suppliedScores : null;
        var verifiedTraining = verified?.Skills is not null && verified.Competencies is not null &&
            verified.Skills.Keys.All(skillIds.Contains) && verified.Competencies.Keys.All(competencyIds.Contains);
        // Source-local benefits survive unavailable inventory. They do not
        // certify total training, cross-source duplicate resolution or ranks.
        // Keep provenance even when the whole-character calculation is partial.
        var savedSourceResult = ReadText(savedLifeTraining, "rulesetId") == rulesetId &&
            ReadText(savedLifeTraining, "fingerprint") == fingerprint
            ? savedLifeTraining?["result"] : null;
        var sourceGrants = savedSourceResult?["resolvedTrainingGrants"] is JsonArray sourceArray
            ? sourceArray.OfType<JsonObject>().Where(grant =>
                ReadText(grant, "targetId") is { } id && trainingIds.Contains(id)).ToArray()
            : [];
        var originSkillGrants = originIntrinsics is not null
            ? originProjection?.SkillProficiencies?.Where(grant => skillIds.Contains(grant.SkillId)).ToArray() ?? []
            : [];
        var composeSourceSkills = !verifiedTraining &&
            metadata["capabilities"]?["nativeSkillSourceComposition"] is JsonValue compositionCapability &&
            compositionCapability.TryGetValue<bool>(out var supportsComposition) && supportsComposition;
        // Stable occurrence keys are ordinary persisted choice identities,
        // not certificates. Include source path and original target to avoid
        // changing identity when a source-local duplicate is replaced.
        static string GrantOccurrence(string kind, params string?[] identity) =>
            kind + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(identity))).ToLowerInvariant();
        var originSkillModifiers = originIntrinsics is not null
            ? originProjection?.SkillModifiers?.Where(grant => skillIds.Contains(grant.SkillId)).ToArray() ?? []
            : [];
        var composeSkillModifiers = !verifiedTraining &&
            metadata["capabilities"]?["nativeSkillModifierComposition"] is JsonValue modifierCapability &&
            modifierCapability.TryGetValue<bool>(out var supportsModifiers) && supportsModifiers;
        var earnedSkillModifiers = composeSkillModifiers ? originSkillModifiers.Select(grant => new
        {
            sourceId = grant.SourceId,
            occurrenceId = GrantOccurrence("origin-modifier", grant.GrantId, grant.SourceId, grant.OccurrencePath, grant.SkillId),
            skillId = grant.SkillId, amount = grant.Amount
        }).ToArray() : null;
        var earnedSkillProficiencies = composeSourceSkills
            ? originSkillGrants.Select(grant => new
                {
                    sourceId = grant.SourceId,
                    occurrenceId = GrantOccurrence("origin", grant.GrantId, grant.SourceId, grant.OccurrencePath),
                    skillId = grant.SkillId
                })
                .Concat(sourceGrants.Where(grant => ReadText(grant, "kind") == "skill-training" &&
                    grant["proficient"]?.GetValue<bool>() == true)
                    .Select(grant => new
                    {
                        sourceId = ReadText(grant, "sourceId") ?? "",
                        occurrenceId = GrantOccurrence("life", ReadText(grant, "sourceId"),
                            ReadText(grant, "occurrenceId"), ReadText(grant, "grantPath"),
                            ReadText(grant, "originalTargetId") ?? ReadText(grant, "targetId")),
                        skillId = ReadText(grant, "targetId")!
                    })).ToArray()
            : null;
        // Pass raw Competency occurrences to the common native reducer. Manual
        // allocations remain separate and the already reduced Life Experience
        // map must not be added to them in Sheet.
        var composeSourceCompetencies = !verifiedTraining &&
            metadata["capabilities"]?["nativeCompetencySourceComposition"] is JsonValue competencyCapability &&
            competencyCapability.TryGetValue<bool>(out var supportsCompetencyComposition) && supportsCompetencyComposition;
        var competencySourceGrants = sourceGrants.Where(grant =>
            ReadText(grant, "kind") == "competency-training" &&
            competencyIds.Contains(ReadText(grant, "targetId")!)).ToArray();
        var earnedCompetencyTraining = composeSourceCompetencies
            ? competencySourceGrants.Select(grant => new
                {
                    sourceId = ReadText(grant, "sourceId") ?? "",
                    occurrenceId = GrantOccurrence("life-competency", ReadText(grant, "sourceId"),
                        ReadText(grant, "occurrenceId"), ReadText(grant, "grantPath"), ReadText(grant, "targetId")),
                    competencyId = ReadText(grant, "targetId")!,
                    ranks = ReadInt(grant, "ranks") ?? -1,
                    proficient = grant["proficient"]?.GetValue<bool>() == true
                }).ToArray()
            : null;
        // A complete composed input map, when explicitly supplied by another
        // integration, replaces these inputs and must never receive them again.
        var duplicateSourceSkills = originSkillGrants.Select(grant => grant.SkillId)
            .Concat(sourceGrants.Where(grant => ReadText(grant, "kind") == "skill-training")
                .Select(grant => ReadText(grant, "targetId")!))
            .GroupBy(id => id, StringComparer.Ordinal).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        if (!verifiedTraining)
        {
            foreach (var grant in originSkillGrants.Where(_ => !composeSourceSkills))
                if (!(state?.RulesInputs?.Any(input => input.Kind == CharacterRulesInputKinds.Training &&
                    input.Key == grant.SkillId && input.BooleanValue == false) ?? false))
                    trained.Add(grant.SkillId);
            foreach (var grant in sourceGrants)
            {
                var id = ReadText(grant, "targetId")!;
                if (composeSourceSkills && skillIds.Contains(id) || competencyIds.Contains(id)) continue;
                if (grant["proficient"]?.GetValue<bool>() == true &&
                    !(state?.RulesInputs?.Any(input => input.Kind == CharacterRulesInputKinds.Training &&
                        input.Key == id && input.BooleanValue == false) ?? false))
                    trained.Add(id);
            }
        }
        var unknownTraining = storedRanks.Keys.Concat(trained)
            .Any(key => !trainingIds.Contains(key));
        // A check with no authored governing ability can use a table-declared
        // task ability. Do not invent a universal ability for a nested skill
        // or competency; preserve the native explicit-ability input instead.
        Dictionary<string, string> ReadTaskAbilities(string prefix, HashSet<string> ids) =>
            (state?.RulesInputs ?? []).Where(input =>
                input.Kind == CharacterRulesInputKinds.Choice &&
                input.Key.StartsWith(prefix, StringComparison.Ordinal) &&
                ids.Contains(input.Key[prefix.Length..]) &&
                Abilities.Contains(input.TextValue, StringComparer.Ordinal))
                .ToDictionary(input => input.Key[prefix.Length..], input => input.TextValue!, StringComparer.Ordinal);
        // Ordinary Skills always use their authored governing ability. Old
        // saved task declarations are not silently applied to unrelated checks.
        var declaredSkillAbilities = new Dictionary<string, string>(StringComparer.Ordinal);
        // Retain the previous explicit activity projection for existing API
        // consumers; the ordinary UI no longer saves these declarations.
        var declaredCompetencyAbilities = ReadTaskAbilities("native-competency-ability.", competencyIds);
        if (taskTrainingKey is not null && taskAbility is not null &&
            Abilities.Contains(taskAbility, StringComparer.Ordinal))
        {
            if (skillIds.Contains(taskTrainingKey)) declaredSkillAbilities[taskTrainingKey] = taskAbility;
            if (competencyIds.Contains(taskTrainingKey)) declaredCompetencyAbilities[taskTrainingKey] = taskAbility;
        }
        var skills = skillIds.ToDictionary(id => id,
            id => (object)new VerifiedPrimaryTrainingInput(0,
                trained.Contains(id), Ability: declaredSkillAbilities.GetValueOrDefault(id)),
            StringComparer.Ordinal);
        var competencies = competencyIds.ToDictionary(id => id,
            id => (object)new VerifiedPrimaryTrainingInput(storedRanks.GetValueOrDefault(id),
                false, Ability: declaredCompetencyAbilities.GetValueOrDefault(id)),
            StringComparer.Ordinal);
        // Replace (never add to) raw ranks and training with the verified final inputs.
        if (verifiedTraining)
        {
            skills = skillIds.ToDictionary(id => id, id => {
                var native = (verified!.Skills!.GetValueOrDefault(id) ?? new(0, false)) with { Ranks = 0 };
                return (object)(declaredSkillAbilities.TryGetValue(id, out var taskAbility)
                    ? native with { Ability = taskAbility } : native);
            }, StringComparer.Ordinal);
            competencies = competencyIds.ToDictionary(id => id, id => {
                var native = (verified!.Competencies!.GetValueOrDefault(id) ?? new(0, false)) with { Proficient = false };
                return (object)(declaredCompetencyAbilities.TryGetValue(id, out var taskAbility)
                    ? native with { Ability = taskAbility } : native);
            }, StringComparer.Ordinal);
            storedRanks = verified!.Skills!.Concat(verified.Competencies!).ToDictionary(e => e.Key, e => e.Value.Ranks, StringComparer.Ordinal);
            trained = verified.Skills.Concat(verified.Competencies!).Where(e => e.Value.Proficient).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
            unknownTraining = false;
        }
        // Coverage is established by Core for this exact revalidated profile;
        // never infer it from a Species label, draft, or a stale fingerprint.
        var coverage = originIntrinsics is not null ? originProjection?.NumericCoverage : null;
        // Life Experience selections in this baseline are not established grants.
        // Do not erase unrelated totals because a player has an unfinished choice.
        var lifeExperiencePending = build.UpbringingId is not null || build.FoundationalSelections.Any(s =>
            s.Category == CharacterBuildSelectionCategories.Background && s.RuleConceptKey.StartsWith("background.", StringComparison.Ordinal));
        var unknownFoundation = build.FoundationalSelections.Any(s =>
            s.Category != CharacterBuildSelectionCategories.Background || !s.RuleConceptKey.StartsWith("background.", StringComparison.Ordinal));
        // A custom occurrence is a player-declared record, not an automatic
        // numeric contribution. Preserve native calculations and identify the
        // manual layer separately; do not assign effects to custom names.
        // The current native projector does not consume equipment occurrences.
        // A linked but unpublished item is as manual as a custom item; neither
        // is evidence that an ability, save, HP or movement value is invalid.
        var manualEquipment = state?.InventoryItemOccurrences.Any(item =>
            item.IsEquipped || item.IsAttuned) == true;
        var manualConditions = state?.Conditions.Any(condition =>
            condition.RuleConceptKey is null ||
            !condition.RuleConceptKey.StartsWith("condition.", StringComparison.Ordinal)) == true;
        var unmodeledNativeConditions = state?.Conditions.Any(condition =>
            condition.RuleConceptKey is { } key && key.StartsWith("condition.", StringComparison.Ordinal) &&
            !isolatesConditionValues) == true;
        // Other saved routine facts and malformed option slots are not
        // dependencies of the native base-score calculation. Class-option
        // configuration reports its own errors; unidentified effects remain
        // table-adjudicated rather than withholding every statistic.
        var manualRulesInputs = state?.RulesInputs?.Any(input => !CharacterNativeHealthKeys.IsManaged(input.Key) &&
            !CharacterNativeMagicKeys.IsManaged(input.Key) &&
            input.Kind is not (
                CharacterRulesInputKinds.Resource or
                CharacterRulesInputKinds.CompetencyRank or
                CharacterRulesInputKinds.Training or
                CharacterRulesInputKinds.KnownSpell or
                CharacterRulesInputKinds.Choice) &&
                !(input.Kind == CharacterRulesInputKinds.BooleanFact &&
                    (input.Key == CharacterStartingEquipmentReceipt.Key || input.Key == "inspiration" ||
                     input.Key == NativeInventoryPresentation.EncumbranceOptionKey)) &&
                !(input.Kind == CharacterRulesInputKinds.IntegerFact && IsManualDefenseKey(input.Key))) == true;
        var unmodeledSelections = routineStateUnavailable || unknownFoundation ||
            unmodeledNativeConditions;
        var manualRuleBaseline = manualRulesInputs || nativeChoices.HasUnmappedChoices;
        var abilityUnresolved = unmodeledSelections || hasCommittedOrigin && coverage?.AbilityScores != true;
        var savesUnresolved = abilityUnresolved || hasCommittedOrigin && coverage?.SavingThrows != true;
        var initiativeUnresolved = abilityUnresolved || hasCommittedOrigin && coverage?.Initiative != true;
        var originHp = originIntrinsics is not null ? originProjection?.HitPointContribution : null;
        var supportsOriginHp = metadata["capabilities"]?["nativeOriginHitPointComposition"] is JsonValue hpCapability &&
            hpCapability.TryGetValue<bool>(out var supportsHp) && supportsHp;
        var hpUnresolved = abilityUnresolved || hasCommittedOrigin && coverage?.MaximumHitPoints != true ||
            originHp is not null && !supportsOriginHp;
        // Raw allocated training and resolved source-local proficiency can
        // produce a native check baseline without certifying composition.
        // An unknown Origin contribution or unknown training identity remains
        // a genuine dependency; no missing rank or modifier is fabricated.
        // Core calculates each governing ability and native total separately.
        // Collection status is derived from actual row dependencies below.
        var trainingUnresolved = abilityUnresolved;
        // Use the existing native typed defense calculation. Medium is the
        // neutral size reference; other size modifiers require an applicable
        // rule or explicit table contribution (historical 3.x is not activated).
        // A known neutral size and resolved Origin defense coverage permit an
        // unarmored calculation from ordinary saved state. Explicit manual
        // components are valid inputs, not a separate provisional calculation.
        // Unknown native Origin effects still prevent a complete projection.
        var manualDefenseInputs = (state?.RulesInputs ?? []).Where(input =>
            input.Kind == CharacterRulesInputKinds.IntegerFact && IsManualDefenseKey(input.Key)).ToArray();
        var validManualDefense = manualDefenseInputs.All(input =>
            input.IntegerValue is >= -1_000_000 and <= 1_000_000);
        IReadOnlyDictionary<string, int>? defenseContributions = null;
        if (!abilityUnresolved && validManualDefense && (!hasCommittedOrigin || coverage?.Defenses == true))
        {
            var verifiedDefense = verified?.DefenseContributions;
            var components = verifiedDefense is not null
                ? new Dictionary<string, int>(verifiedDefense, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal);
            if (!components.ContainsKey("size") && originIntrinsics?.Size == "medium")
                components.Add("size", 0);
            foreach (var input in manualDefenseInputs)
                components[input.Key[ManualDefensePrefix.Length..]] = input.IntegerValue!.Value;
            // Core derives the uncapped Dexterity modifier from the same
            // ability projection unless an explicit contribution overrides it.
            if (components.ContainsKey("size"))
            {
                defenseContributions = components;
            }
        }

        // Every supplied gain must correspond to a distinct, existing class
        // occurrence and level, within the native die's published range.
        // An incomplete or invalid history never becomes a partial HP sum.
        var gains = state?.HitPointGains ?? [];
        var hitPointGains = new Dictionary<string, int>(StringComparer.Ordinal);
        var invalidHitPointHistory = false;
        foreach (var gain in gains)
        {
            var entry = classEntries.SingleOrDefault(e => e.Id == gain.AdvancementOccurrenceId);
            if (entry is null || gain.ClassLevel < 1 || gain.ClassLevel > entry.Level!.Value ||
                !hitDieFaces.TryGetValue(entry.RuleConceptKey, out var faces) ||
                gain.HitDieValue < 1 || gain.HitDieValue > faces ||
                !hitPointGains.TryAdd(gain.AdvancementOccurrenceId.ToString("D") + ":" + gain.ClassLevel,
                    gain.HitDieValue))
                invalidHitPointHistory = true;
        }
        if (gains.Count > 0 && hitPointGains.Count != classEntries.Sum(e => (long)e.Level!.Value))
            invalidHitPointHistory = true;

        // Persisted ordinary rules choices are player declarations, not
        // certificates. Core checks each earned improvement occurrence and
        // applies it only to creation scores, never to already composed scores.
        const string improvementPrefix = "native-asi.";
        var abilityImprovements = effectiveScores is not null ? null : (state?.RulesInputs ?? [])
            .Where(input => input.Kind == CharacterRulesInputKinds.Choice &&
                input.Key.StartsWith(improvementPrefix, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(input.TextValue))
            .GroupBy(input => input.Key[improvementPrefix.Length..], StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => group.OrderByDescending(input => input.UpdatedAt).First().TextValue!,
                StringComparer.Ordinal);

        var currentResources = (state?.RulesInputs ?? [])
            .Where(input => !CharacterNativeHealthKeys.IsManaged(input.Key) &&
                input.Kind == CharacterRulesInputKinds.Resource &&
                input.IntegerValue is not null)
            .GroupBy(input => input.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => group.OrderByDescending(input => input.UpdatedAt)
                    .First().IntegerValue!.Value, StringComparer.Ordinal);
        const string classSkillPrefix = "native-class-skill.";
        const string duplicateSkillPrefix = "native-skill-duplicate.";
        var skillDuplicateSelections = !composeSourceSkills ? null : (state?.RulesInputs ?? [])
            .Where(input => input.Kind == CharacterRulesInputKinds.Choice &&
                input.Key.StartsWith(duplicateSkillPrefix, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(input.TextValue))
            .ToDictionary(input => input.Key[duplicateSkillPrefix.Length..], input => input.TextValue!, StringComparer.Ordinal);
        var classSkillSelections = verifiedTraining ? null : (state?.RulesInputs ?? [])
            .Where(input => input.Kind == CharacterRulesInputKinds.Choice &&
                input.Key.StartsWith(classSkillPrefix, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(input.TextValue))
            .ToDictionary(input => input.Key[classSkillPrefix.Length..], input => input.TextValue!, StringComparer.Ordinal);
        var suppressedSkillProficiencies = (state?.RulesInputs ?? [])
            .Where(input => input.Kind == CharacterRulesInputKinds.Training && input.BooleanValue == false &&
                skillIds.Contains(input.Key)).Select(input => input.Key).ToArray();
        var inventoryInput = !routineStateUnavailable && state is not null &&
            ReadText(metadata["capabilities"], "inventoryProjection") == "occurrence-mass-v1"
                ? NativeInventoryPresentation.CreateInput(state.InventoryItemOccurrences)
                : null;
        var armorPreview = inventoryInput is not null && state is not null &&
            ReadText(metadata["capabilities"], "ordinaryArmorPreview") == "size-only-v2"
                ? NativeInventoryPresentation.CreateArmorPreview(state.InventoryItemOccurrences, originIntrinsics?.Size)
                : null;
        var shieldPreview = inventoryInput is not null && state is not null &&
            ReadText(metadata["capabilities"], "ordinaryShieldPreview") == "declared-single-shield-v1"
                ? NativeInventoryPresentation.CreateShieldPreview(state.InventoryItemOccurrences)
                : null;
        var encumbranceEnabled = state?.RulesInputs?.Any(input =>
            input.Kind == CharacterRulesInputKinds.BooleanFact &&
            input.Key == NativeInventoryPresentation.EncumbranceOptionKey && input.BooleanValue == true) == true;
        var encumbrance = inventoryInput is not null &&
            ReadText(metadata["capabilities"], "optionalEncumbrance") == "capacity-load-v1"
                ? NativeInventoryPresentation.CreateEncumbranceInput(encumbranceEnabled,
                    abilityUnresolved ? null : originIntrinsics?.Size)
                : null;
        var request = JsonSerializer.SerializeToElement(new
        {
            rulesetId,
            fingerprint,
            inventoryOccurrences = inventoryInput,
            encumbrance,
            armorPreview,
            shieldPreview,
            classEquipmentSelections = NativeEquipmentChoicePresentation.ReadSelections(state),
            equipmentDuplicateSelections = NativeEquipmentChoicePresentation.ReadDuplicateSelections(state),
            savedLifeExperiences = savedSourceResult is null ? null :
                savedLifeTraining?["ownerSavedLifeExperiences"],
            abilityScores = effectiveScores ?? abilities,
            abilityScoresAreBaseInputs = effectiveScores is null,
            includeProvisionalAbilityValues = true,
            includeManualConditionBaselines = true,
            abilityImprovements,
            advancements = classEntries.Select(entry => new
            {
                classId = entry.RuleConceptKey,
                level = entry.Level!.Value,
                occurrenceId = entry.Id.ToString("D")
            }).ToArray(),
            hitPointGains = invalidHitPointHistory || hitPointGains.Count == 0 ? null : hitPointGains,
            originHitPointContribution = supportsOriginHp ? originHp : null,
            conditionIds = (state?.Conditions ?? []).Select(condition => condition.RuleConceptKey)
                .Where(id => id is not null && id.StartsWith("condition.", StringComparison.Ordinal)).Distinct().ToArray(),
            selectedOptions = nativeChoices.Ids,
            learnedSpellSelections = (state?.RulesInputs ?? [])
                .Where(input => input.Kind == CharacterRulesInputKinds.KnownSpell &&
                    input.TextValue is null && input.IntegerValue is null && input.BooleanValue is null &&
                    CharacterNativeMagicKeys.TryReadLearned(input.Key, out _, out _))
                .Select(input =>
                {
                    CharacterNativeMagicKeys.TryReadLearned(input.Key, out var occurrence, out var spell);
                    return new { occurrenceId = occurrence.ToString("D"), spellId = spell };
                }).ToArray(),
            currentResources,
            skills,
            competencies,
            classSkillSelections,
            suppressedSkillProficiencies,
            earnedSkillProficiencies,
            earnedSkillModifiers,
            skillDuplicateSelections,
            earnedCompetencyTraining,
            defenseContributions,
            // Supplied only after server-owned Origin and current Rules Core
            // verification; this is not an untrusted Species-ID shortcut.
            baseWalkSpeed = originIntrinsics?.BaseWalkingSpeedFeet
        }, JsonOptions);
        var projection = await gateway.ProjectNativeCharacterAsync(request, cancellationToken);
        if (ReadText(projection, "rulesetId") != rulesetId ||
            ReadText(projection, "fingerprint") != fingerprint ||
            ReadInt(projection, "contractVersion") != 1 ||
            projection["values"] is not JsonObject values)
            throw new RulesCoreGatewayException("Rules Core returned an invalid or mismatched native character projection.");
        if (ReadText(projection, "status") == "invalid")
            return new("unavailable", null,
                "Rules Core rejected the native character projection. The saved build was not changed.");

        // The ordinary request is the unaggregated input for both acquisition
        // and earned binding. Never reconstruct it from displayed totals.
        NativeClassDecisionPrimarySnapshot? decisionPrimary = null;
        if (state is not null && !routineStateUnavailable && !verifiedTraining &&
            state.MutationRevision is long decisionRevision && decisionRevision >= 0 &&
            decisionRevision == build.MutationRevision && !nativeChoices.HasUnmappedChoices &&
            !unknownTraining && !originRevisionUnverified && !originCatalogChanged &&
            (!hasCommittedOrigin || originIntrinsics is not null))
        {
            var pendingTraining = savedSourceResult?["unresolvedAppliedTrainingTargetIds"] ??
                savedSourceResult?["unresolvedTrainingTargetIds"];
            var completeLife = !lifeExperiencePending || pendingTraining is JsonArray { Count: 0 };
            var completeOrigin = !hasCommittedOrigin || originProjection?.SkillProficiencies is not null;
            var completeTraining = composeSourceSkills && composeSourceCompetencies && completeLife && completeOrigin &&
                (savedSourceResult?["resolvedTrainingGrants"] is not JsonArray rawGrants ||
                    rawGrants.Count == sourceGrants.Length) &&
                (originProjection?.SkillProficiencies is null ||
                    originProjection.SkillProficiencies.Count == originSkillGrants.Length);
            decisionPrimary = new(build.CharacterId, decisionRevision, committedOriginRevision ?? 0,
                rulesetId, fingerprint, request, completeTraining,
                projection.DeepClone(), savedSourceResult?["resolvedTrainingGrants"]?.DeepClone());
        }
        // A Core-discovered track may require independently verified receipt
        // restoration. Only replace the whole ordinary projection with the
        // verified response. An absent or rejected authority keeps the
        // unresolved placeholder rather than promoting saved choice strings.
        JsonNode? resourceChange = null;
        string? classHistoryReview = null;
        if (classDecisionAuthority is not null && decisionPrimary is { } primary &&
            projection["classDecisionTracks"] is JsonArray { Count: > 0 } decisionTracks &&
            decisionTracks[0] is JsonObject track &&
            ReadText(track, "classId") is { Length: > 0 } decisionClass &&
            Guid.TryParseExact(ReadText(track, "occurrenceId"), "D", out var decisionOccurrence) &&
            ReadInt(track, "classLevel") is int decisionLevel &&
            classEntries.Any(e => e.Id == decisionOccurrence && e.RuleConceptKey == decisionClass && e.Level == decisionLevel))
        {
            var envelope = await classDecisionAuthority.ResolveAsync(new(primary.CharacterId,
                primary.CharacterRevision, primary.OriginRevision, primary.RulesetId, primary.Fingerprint,
                decisionClass, decisionOccurrence, decisionOccurrence, decisionLevel, primary.Primary,
                new Dictionary<string, string>(), "project", resourceAction), cancellationToken);
            if (ReadText(envelope?["result"], "status") is { } decisionStatus &&
                decisionStatus.EndsWith("-history-review-required", StringComparison.Ordinal))
                classHistoryReview = decisionStatus;
            if (ReadText(envelope?["result"], "status") == "resolved" &&
                envelope?["result"]?["projection"] is JsonObject restored &&
                ReadText(restored, "rulesetId") == rulesetId &&
                ReadText(restored, "fingerprint") == fingerprint &&
                ReadInt(restored, "contractVersion") == 1 &&
                ReadText(restored, "status") is "resolved" or "partial" &&
                restored["values"] is JsonObject restoredValues)
            {
                projection = restored;
                values = restoredValues;
                if (resourceAction is not null && restored["issues"] is JsonArray resourceIssues &&
                    !resourceIssues.Any(issue => NativeCharacterOptionSelections.BlocksNativeOptionMechanics(
                        ReadText(issue, "code"))))
                    resourceChange = envelope["result"]?["resourceChange"];
            }
        }

        // An unavailable linked condition was explicitly excluded by Core.
        // Keep its baseline usable, but never present it as fully automated.
        var manualNativeCondition = projection["issues"] is JsonArray conditionIssues &&
            conditionIssues.Any(issue => ReadText(issue, "code") == "condition-manual-adjudication");
        manualConditions |= manualNativeCondition;

        // Core identifies outstanding allocation and explicitly labels the
        // pre-allocation values. A feature identity alone is not a decision.
        var classAbilityAllocationUnresolved = effectiveScores is null &&
            projection["issues"] is JsonArray projectionIssues && projectionIssues.Any(issue =>
                ReadText(issue, "code") == "ability-improvement-allocation-unresolved");
        var provisionalAbilityValues = classAbilityAllocationUnresolved &&
            values.Any(pair => ReadText(pair.Value, "status") == "provisional");
        var allocationWithholdsValues = classAbilityAllocationUnresolved && !provisionalAbilityValues;
        abilityUnresolved |= allocationWithholdsValues;
        savesUnresolved |= allocationWithholdsValues;
        initiativeUnresolved |= allocationWithholdsValues;
        hpUnresolved |= allocationWithholdsValues;
        trainingUnresolved |= allocationWithholdsValues;
        var abilityValues = new List<CalculatedMechanicalValuePresentationView>();
        var savingThrows = new List<SavingThrowPresentationView>();
        if (!abilityUnresolved)
        {
            foreach (var ability in Abilities)
            {
                var score = Numeric(values, "ability." + ability + ".score", provisionalAbilityValues);
                if (score is not int number) continue;
                var modifier = Numeric(values, "ability." + ability + ".modifier", provisionalAbilityValues);
                abilityValues.Add(new CalculatedMechanicalValuePresentationView(
                    ability, Display(ability), number,
                    RelatedValues: modifier is int mod
                        ? [new RelatedMechanicalValuePresentationView("modifier", "Modifier", mod)]
                        : null));
            }

        }
        if (!savesUnresolved)
        {
            foreach (var save in Saves)
            {
                if (Numeric(values, "save." + save, provisionalAbilityValues) is not int number) continue;
                savingThrows.Add(new SavingThrowPresentationView(
                    "save." + save, Display(save) + " Save", number,
                    GoverningAbility: Abilities.Contains(save, StringComparer.Ordinal) ? save : null));
            }
        }

        // Core resolves proficiency from the accepted native Class progression.
        // Unrepresented equipment, conditions, ancestry, or unrelated training
        // do not erase that independently verified class-level value.
        var proficiency = Numeric(values, "proficiency.bonus");
        var training = proficiency is int prof
            ? new[] { new CalculatedMechanicalValuePresentationView(
                "proficiency.bonus", "Proficiency Bonus", prof) }
            : null;
        var initiative = initiativeUnresolved
            ? null : Numeric(values, "initiative", provisionalAbilityValues);
        var combat = initiative is int init
            ? new[] { new CalculatedMechanicalValuePresentationView("initiative", "Initiative", init) }
            : null;
        var maximumHp = hpUnresolved || invalidHitPointHistory
            ? null : Numeric(values, "hit-points.maximum", provisionalAbilityValues);
        // Current HP is persisted Character Sheet state and does not require a
        // resolved Rules Core maximum in order to remain visible.
        var health = maximumHp is not null || state?.CurrentHitPoints is not null
            ? new[] { new HealthTrackPresentationView(
                "hit-points", "Hit Points", "hit-points",
                Current: state?.CurrentHitPoints, Maximum: maximumHp) }
            : null;

        if (state is not null && state.MutationRevision == build.MutationRevision)
        {
            var dicePools = NativeHitDiceSetup.ReadEntitlements(projection);
            var inputs = state.RulesInputs ?? [];
            var storedDice = inputs.Where(input => input.Kind == CharacterRulesInputKinds.Resource &&
                input.Key.StartsWith(CharacterNativeHealthKeys.HitDiePrefix, StringComparison.Ordinal)).ToArray();
            if (dicePools.Count > 0 && storedDice.Length == dicePools.Count &&
                !inputs.Any(input => CharacterNativeHealthKeys.IsLegacyDice(input.Key)) &&
                storedDice.Select(input => input.Key).Distinct(StringComparer.Ordinal).Count() == storedDice.Length)
            {
                var byKey = storedDice.ToDictionary(input => input.Key, StringComparer.Ordinal);
                if (dicePools.All(pool => byKey.TryGetValue(CharacterNativeHealthKeys.HitDie(pool.OccurrenceId),
                        out var input) && input.IntegerValue is int remaining && remaining >= 0 && remaining <= pool.Maximum))
                    health = [.. (health ?? []), new("hit-dice-native", "Hit Dice", "hit-dice",
                        Current: storedDice.Sum(input => input.IntegerValue!.Value),
                        Maximum: dicePools.Sum(pool => pool.Maximum))];
            }
        }

        var spellcasting = ProjectNativeResources(projection["resources"] as JsonArray);
        string? spellPreviewIssue = null;
        JsonNode? managedOrdinaryProjection = null;
        var managedMagicRows = (state?.RulesInputs ?? [])
            .Where(input => CharacterNativeMagicKeys.IsManaged(input.Key)).ToArray();
        if (!routineStateUnavailable && ReadText(metadata["capabilities"], "spellcastingPreview") ==
            "read-only-source-scoped-subset")
        {
            try
            {
                var profile = (state?.RulesInputs ?? []).Where(input =>
                        input.Kind == CharacterRulesInputKinds.Choice &&
                        input.Key == "spellcasting.resource-system")
                    .OrderByDescending(input => input.UpdatedAt).FirstOrDefault()?.TextValue;
                int? mask = null;
                var castingRequest = request;
                if (managedMagicRows.Length > 0)
                {
                    if (managedMagicRows.Length != 1 ||
                        managedMagicRows[0].Key != CharacterOrdinaryCastingState.Key ||
                        managedMagicRows[0].Kind != CharacterRulesInputKinds.StringFact ||
                        managedMagicRows[0].TextValue is not string encoded ||
                        (state?.RulesInputs ?? []).Any(row => CharacterOrdinaryCastingState.IsLegacyOrdinary(row.Key)))
                        throw new RulesCoreGatewayException("Conflicting managed ordinary casting state.");
                    var managed = CharacterOrdinaryCastingState.Decode(encoded);
                    if (profile is not null && profile != managed.Profile)
                        throw new RulesCoreGatewayException("Saved ordinary casting profile is inconsistent.");
                    profile = managed.Profile;
                    mask = managed.HighTierMask;
                    // Only the scoped casting projection receives managed balances;
                    // the old generic resource projection is not a second pool.
                    var balances = new Dictionary<string, int>(currentResources, StringComparer.Ordinal);
                    if (managed.Profile == "spell-points")
                        balances.Add("resource.spell-points", managed.Points!.Value);
                    else
                        for (int i = 0; i < managed.SlotsByTier!.Count; i++)
                            balances.Add("resource.spell-slot." + (i + 1), managed.SlotsByTier[i]);
                    var input = JsonNode.Parse(request.GetRawText())!.AsObject();
                    input["currentResources"] = JsonSerializer.SerializeToNode(balances, JsonOptions);
                    castingRequest = JsonSerializer.SerializeToElement(input, JsonOptions);
                }
                var previewInput = new JsonObject
                {
                    ["character"] = JsonNode.Parse(castingRequest.GetRawText()),
                    ["ordinaryProfile"] = profile
                };
                if (mask is int usageMask) previewInput["highTierMask"] = usageMask;
                var preview = await gateway.PreviewNativeSpellcastingAsync(
                    JsonSerializer.SerializeToElement(previewInput, JsonOptions), cancellationToken);
                if (ReadText(preview, "rulesetId") != rulesetId ||
                    ReadText(preview, "fingerprint") != fingerprint ||
                    ReadInt(preview, "contractVersion") != 1 ||
                    preview["committed"]?.GetValue<bool>() != false ||
                    preview["effectiveMechanicsReady"]?.GetValue<bool>() != false ||
                    preview["result"] is not JsonObject casting ||
                    casting["previewOnly"]?.GetValue<bool>() != true)
                    throw new RulesCoreGatewayException("Invalid native spellcasting preview.");
                var ordinary = casting["ordinary"];
                if (managedMagicRows.Length > 0 &&
                    ReadText(ordinary, "status") == "resolved" &&
                    ordinary?["ordinary"] is JsonObject ordinaryState &&
                    NativeOrdinaryCastingPlanTranslator.MatchesProjection(
                        CharacterOrdinaryCastingState.Decode(managedMagicRows[0].TextValue!), ordinaryState))
                    managedOrdinaryProjection = ordinaryState.DeepClone();
                // Replace legacy ordinary projections rather than display two
                // profiles. Preserve independent Pact/Sorcery resource controls.
                var independent = (spellcasting ?? []).Where(p =>
                    p.Key != "native.spell-slots" && p.Key != "native.resource.spell-points").ToList();
                if (ReadText(ordinary, "status") is "resolved" or "unresolved" &&
                    ordinary?["ordinary"]?["resources"] is JsonArray ordinaryResources)
                    independent.AddRange(ProjectNativeResources(ordinaryResources,
                        readOnlyPreview: true) ?? []);
                if (ReadText(ordinary, "status") != "resolved")
                    spellPreviewIssue = ReadText(ordinary, "reason") ?? "ordinary-casting-unresolved";
                // Fixed grant summaries retain their source occurrence. Do not
                // turn them into editable known-spell entries or innate grants.
                if (casting["access"]?["classProfiles"] is JsonArray classProfiles)
                    foreach (var classProfile in classProfiles.OfType<JsonObject>())
                    {
                        var occurrence = ReadText(classProfile, "occurrenceId");
                        var classId = ReadText(classProfile, "classId");
                        if (string.IsNullOrWhiteSpace(occurrence) || string.IsNullOrWhiteSpace(classId))
                            continue;
                        var fields = new List<DisplayFieldPresentationView>();
                        if (ReadInt(classProfile, "maximumOrdinaryAccessLevel") is int tier)
                            fields.Add(new("access-tier", "Maximum spell access level", tier.ToString()));
                        if (ReadInt(classProfile, "ordinaryCantripsKnown") is int cantrips)
                            fields.Add(new("cantrip-limit", "Ordinary cantrips known", cantrips.ToString()));
                        if (ReadInt(classProfile, "ordinarySpellsKnown") is int known)
                            fields.Add(new("known-limit", "Ordinary spells known", known.ToString()));
                        if (ReadText(classProfile, "repertoireStatus") is string repertoire)
                            fields.Add(new("repertoire", "Repertoire", repertoire == "host-repertoire-unresolved"
                                ? "Host repertoire unresolved" : repertoire));
                        if (casting["access"]?["fixedClassSpells"] is JsonArray fixedSpells)
                            foreach (var spell in fixedSpells.OfType<JsonObject>().Where(spell =>
                                ReadText(spell, "occurrenceId") == occurrence &&
                                ReadText(spell, "status") == "eligible"))
                                if (ReadText(spell, "spellId") is string spellId)
                                    fields.Add(new("fixed:" + spellId, "Fixed grant preview",
                                        FormatSpellAccessPreview(spell, spellId)));
                        independent.Add(new("native.casting-source." + occurrence,
                            Display(classId.Replace("class.", "").Replace('-', ' ')) + " Spellcasting",
                            CastingSource: classId, CastingAbility: ReadText(classProfile, "castingAbility"),
                            Metadata: fields));
                    }
                // Repertoire previews are independent of the older selected
                // class profile (currently Warlock-only). Never drop a class
                // just because it does not use that independent resource.
                if (casting["access"]?["classRepertoires"] is JsonArray repertoires)
                    foreach (var repertoire in repertoires.OfType<JsonObject>())
                    {
                        var occurrence = ReadText(repertoire, "occurrenceId");
                        var classId = ReadText(repertoire, "classId");
                        if (string.IsNullOrWhiteSpace(occurrence) || string.IsNullOrWhiteSpace(classId))
                            continue;
                        var key = "native.casting-source." + occurrence;
                        var index = independent.FindIndex(p => p.Key == key && p.CastingSource == classId);
                        var fields = (index >= 0 ? independent[index].Metadata ?? [] : []).ToList();
                        if (ReadText(repertoire, "reason") == "class-repertoire-primary-method-required" &&
                            projection["grantedFeatures"] is JsonArray boundFeatures &&
                            boundFeatures.Any(feature => ReadText(feature, "sourceId") == classId &&
                                ReadText(feature, "kind") == "artistic-expression"))
                        {
                            fields.Add(new("source-repertoire-status", "Spell selections", "See Verified spell access"));
                            var boundProfile = new SpellcastingProfilePresentationView(key,
                                Display(classId.Replace("class.", "").Replace('-', ' ')) + " Spellcasting",
                                CastingSource: classId, Metadata: fields);
                            if (index >= 0) independent[index] = independent[index] with { Metadata = fields };
                            else independent.Add(boundProfile);
                            continue;
                        }
                        if (ReadText(repertoire, "status") is string repertoireStatus)
                            fields.Add(new("source-repertoire-status", "Source repertoire preview", repertoireStatus));
                        if (ReadText(repertoire, "knowledgePolicy") is string knowledge)
                            fields.Add(new("source-knowledge", "Knowledge policy", knowledge));
                        if (ReadInt(repertoire, "maximumAccessLevel") is int access && !fields.Any(f => f.Key == "access-tier"))
                            fields.Add(new("access-tier", "Maximum spell access level", access.ToString()));
                        if (ReadInt(repertoire, "cantripLimit") is int cantripLimit && !fields.Any(f => f.Key == "cantrip-limit"))
                            fields.Add(new("cantrip-limit", "Cantrip selection limit", cantripLimit.ToString()));
                        if (ReadInt(repertoire, "leveledSpellLimit") is int spellLimit && !fields.Any(f => f.Key == "known-limit"))
                            fields.Add(new("known-limit", "Leveled spell selection limit", spellLimit.ToString()));
                        if (ReadText(repertoire, "reason") is string reason)
                            fields.Add(new("repertoire-reason", "Unresolved repertoire", reason));
                        if (repertoire["eligibleCandidates"] is JsonArray candidates)
                            fields.Add(new("candidate-count", "Eligible reference candidates (preview)", candidates.Count.ToString()));
                        if (repertoire["recordedSelections"] is JsonArray selections)
                            foreach (var selection in selections.OfType<JsonObject>())
                                if (ReadText(selection, "spellId") is string selected &&
                                    ReadText(selection, "status") is string status &&
                                    !fields.Any(f => f.Key == "selection:" + selected))
                                    fields.Add(new("selection:" + selected, "Recorded selection preview",
                                        Display(selected.Replace("spell.", "").Replace('-', ' ')) + " · " + status +
                                        (ReadText(selection, "reason") is string issue ? " · " + issue : "")));
                        // Keep fixed grants distinct. Avoid rendering an entire
                        // full-list repertoire as hundreds of metadata fields;
                        // the actual owner acquisition view remains gated.
                        if (repertoire["grantedSpells"] is JsonArray granted)
                        {
                            fields.Add(new("granted-count", "Projected repertoire grants", granted.Count.ToString()));
                            if (granted.Count <= 20)
                                foreach (var grant in granted.OfType<JsonObject>())
                                    if (ReadText(grant, "spellId") is string spellId &&
                                        !fields.Any(f => f.Key == "fixed:" + spellId || f.Key == "grant:" + spellId))
                                        fields.Add(new("grant:" + spellId, "Repertoire grant preview",
                                            FormatSpellAccessPreview(grant, spellId)));
                        }
                        if (index >= 0) independent[index] = independent[index] with { Metadata = fields };
                        else if (!independent.Any(p => p.Key == key))
                            independent.Add(new(key, Display(classId.Replace("class.", "").Replace('-', ' ')) + " Spellcasting",
                                CastingSource: classId, Metadata: fields));
                    }
                spellcasting = independent.Count == 0 ? null : independent.ToArray();
            }
            catch (Exception ex) when (ex is RulesCoreGatewayException or InvalidOperationException
                or System.Text.Json.JsonException or ArgumentException)
            {
                managedOrdinaryProjection = null;
                spellPreviewIssue = "preview-unavailable";
                // A claimed capability with an unavailable response must not
                // silently restore legacy writable ordinary resource controls.
                spellcasting = spellcasting?.Where(p => p.Key != "native.spell-slots" &&
                    p.Key != "native.resource.spell-points").ToArray();
            }
        }
        if (managedMagicRows.Length > 0 && managedOrdinaryProjection is null)
        {
            spellPreviewIssue ??= "managed-casting-projection-unavailable";
            spellcasting = spellcasting?.Where(p => p.Key != "native.spell-slots" &&
                p.Key != "native.resource.spell-points").ToArray();
        }
        var presentedTraining = ReadTrainingPresentation(projection, trainingCatalog);
        var classSkillChoices = ReadClassSkillChoices(projection, classSkillPrefix);
        var duplicateSkillChoices = ReadDuplicateSkillChoices(projection, duplicateSkillPrefix);
        // A choice without a submitted value is not an earned modifier.
        // Keep the choice visible but distinguish an actual rejected target.
        var pendingDuplicateTargets = duplicateSkillChoices.Where(choice => choice.State == "invalid" &&
                choice.SelectedValue is not null)
            .Select(choice => choice.SelectedValue!).ToHashSet(StringComparer.Ordinal);
        var effectiveSourceSkills = projection["effectiveSkillGrants"] as JsonArray;
        var classSkillSources = classSkillChoices.Where(choice => choice.State == "resolved" &&
            choice.SelectedValue is not null).ToArray();
        var pendingClassTargets = classSkillChoices.Where(choice => choice.State == "invalid" &&
                choice.SelectedValue is not null)
            .Select(choice => choice.SelectedValue!).ToHashSet(StringComparer.Ordinal);
        HashSet<string>? TargetSet(JsonNode? targetList) => targetList is JsonArray targets
            ? targets.OfType<JsonValue>().Where(value => value.TryGetValue<string>(out _))
                .Select(value => value.GetValue<string>()).ToHashSet(StringComparer.Ordinal)
            : null;
        var prospectiveLifeTargets = TargetSet(savedSourceResult?["unresolvedTrainingTargetIds"]);
        // Preserve the older conservative contract on an old deployment.
        // A new contract's explicit null means unknown coverage, not no effect.
        var pendingLifeTargets = savedSourceResult is JsonObject sourceResult &&
            sourceResult.ContainsKey("unresolvedAppliedTrainingTargetIds")
            ? TargetSet(sourceResult["unresolvedAppliedTrainingTargetIds"])
            : prospectiveLifeTargets;
        var classTrainingUnavailable = classEntries.Length > 0 &&
            (projection["classSkillChoices"] is not JsonArray ||
             classSkillChoices.Any(choice => choice.State == "source-unavailable") ||
             projection["issues"] is JsonArray classTrainingIssues && classTrainingIssues.Any(issue =>
                 ReadText(issue, "code") is "class-skill-multiclass-unresolved" or
                    "class-skill-definition-unavailable" or "class-skill-option-unavailable"));
        // Unknown provenance is not an excuse to relabel every row. Only
        // actual dependencies, including unresolved eligible choices, qualify
        // the known value. Persistent Competency level never depends on ASI
        // or an activity's governing ability.
        string? TrainingDependency(NativeTrainingSummary item)
        {
            if (item.IsFamily) return null;
            var isCompetency = item.Kind == "competency";
            if (routineStateUnavailable) return "Saved training state is unavailable; reload the character.";
            if (!verifiedTraining)
            {
                if (lifeExperiencePending && pendingLifeTargets is null)
                    return "Saved Life Experience training could not be evaluated; review the selected Upbringing or Background.";
                if (pendingLifeTargets?.Contains(item.Id) == true)
                    return "An unresolved Life Experience training choice can affect this value.";
                // The existing Origin training coverage describes Skill
                // modifiers, not the independent persistent Competency level.
                if (!isCompetency && !composeSkillModifiers && originSkillModifiers.Any(grant => grant.SkillId == item.Id))
                    return "The active native rules do not support ordinary earned Skill modifier composition; update Rules Core.";
                if (!isCompetency && hasCommittedOrigin && coverage?.TrainingTotals != true)
                    return "An established Origin contribution to this Skill value is not fully projected.";
                if (isCompetency && !composeSourceCompetencies &&
                    competencySourceGrants.Any(grant => ReadText(grant, "targetId") == item.Id))
                    return "The active native rules do not support ordinary earned Competency composition; update Rules Core.";
                if (isCompetency && ReadText(values[item.Id + ".level"], "status") == "unsupported")
                    return ReadText(values[item.Id + ".level"], "reason") ?? "Native Competency composition is unavailable.";
                if (!isCompetency && (classTrainingUnavailable ||
                    pendingClassTargets.Contains(item.Id) && Numeric(values, item.Id + ".proficient") != 1))
                    return "Complete or review the native Class Skill proficiency selections.";
                if (!isCompetency && (pendingDuplicateTargets.Contains(item.Id) &&
                    Numeric(values, item.Id + ".proficient") != 1 ||
                    !composeSourceSkills && duplicateSourceSkills.Count > 0 && Numeric(values, item.Id + ".proficient") != 1))
                    return "A duplicate Origin/Life Experience proficiency needs a replacement Skill.";
                if (!isCompetency && composeSourceSkills && effectiveSourceSkills is null)
                    return "Native source Skill composition could not be resolved.";
                if (!isCompetency && ReadText(values[item.Id + ".proficient"], "status") == "unsupported")
                    return ReadText(values[item.Id + ".proficient"], "reason") ??
                        "The earned Skill proficiency could not be resolved.";
            }
            // Unmapped records and manual conditions have their own
            // diagnostics; they do not imply an omitted modifier on every row.
            // Do not interpret a non-native Class Skill input as an earned
            // proficiency. Only the current native selected slots apply.
            if (!isCompetency && ReadText(values[item.Id + ".total"], "status") == "provisional")
                return "Complete the outstanding ability improvement to finalize this Skill modifier.";
            return null;
        }
        var calculatedTraining = new CompetencyCollectionPresentationView(
            presentedTraining.Select(item => {
                // Unknown training identities can influence training totals, not
                // the independently resolved class proficiency or base abilities.
                var isCompetency = item.Kind == "competency";
                var activityTotal = trainingUnresolved
                    ? null : Numeric(values, item.Id + ".total", provisionalAbilityValues);
                var level = isCompetency ? Numeric(values, item.Id + ".level") : null;
                var total = item.IsFamily ? null : isCompetency ? level : activityTotal;
                var dependency = TrainingDependency(item);
                if (dependency is null && item.ComponentIds is { Count: > 0 })
                    foreach (var child in presentedTraining.Where(child => item.ComponentIds.Contains(child.Id)))
                        if (TrainingDependency(child) is { } componentDependency)
                        { dependency = child.Name + ": " + componentDependency; break; }
                var taskAbility = isCompetency
                    ? declaredCompetencyAbilities.GetValueOrDefault(item.Id) ??
                        (verifiedTraining ? verified!.Competencies!.GetValueOrDefault(item.Id)?.Ability : null)
                    : null;
                return new CompetencyPresentationView(
                    item.Id, item.Name, (object?)total ?? "—",
                    FormattedValue: item.IsFamily ? null : total is null ? "Unresolved" :
                        dependency is not null ? (isCompetency ? $"{total.Value} (baseline)" :
                            $"{total.Value:+0;-0;0} (baseline)") :
                        isCompetency ? total.Value.ToString() : $"{total.Value:+0;-0;0}",
                    Kind: item.Kind,
                    // Native Skills have no rank track. Competencies have a
                    // single effective level rather than a duplicate rank total.
                    Ranks: null,
                    // Composite totals derive from child results; an old task declaration
                    // for the parent must not masquerade as its governing ability.
                    GoverningAbility: isCompetency ? null : item.ComponentIds?.Count > 0 ? item.GoverningAbility :
                        declaredSkillAbilities.GetValueOrDefault(item.Id) ??
                        (verifiedTraining ? verified!.Skills!.GetValueOrDefault(item.Id)?.Ability : null) ??
                        item.GoverningAbility,
                    Training: item.IsFamily || isCompetency ? null :
                        Numeric(values, item.Id + ".proficient") is int skillProficiency
                            ? skillProficiency == 1 ? "proficient" : "not proficient"
                            : trained.Contains(item.Id) ? "proficient" : dependency is null && total is not null ? "not proficient" : null,
                    SourceAttributions: sourceGrants.Where(grant => ReadText(grant, "targetId") == item.Id &&
                        (!composeSourceSkills || isCompetency))
                        .Select(grant => new SourceAttributionPresentationView(
                            ReadText(grant, "occurrenceId") + ":" + ReadText(grant, "grantPath"),
                            ReadText(grant, "sourceId") ?? "Life Experiences",
                            Detail: isCompetency
                                ? "Native source benefit; granted levels: " + (ReadInt(grant, "ranks") ?? 0) +
                                    (grant["proficient"]?.GetValue<bool>() == true
                                        ? "; retired proficiency benefit requires review" : "")
                                : "Native source Skill proficiency",
                            PresentationRequired: true))
                        .Concat(originSkillGrants.Where(grant => !composeSourceSkills && grant.SkillId == item.Id)
                            .Select(grant => new SourceAttributionPresentationView(
                                "origin-grant:" + grant.GrantId, grant.SourceId,
                                Detail: "Origin Skill proficiency; " + grant.OccurrencePath,
                                PresentationRequired: true)))
                        .Concat(originSkillModifiers.Where(grant => grant.SkillId == item.Id && composeSkillModifiers)
                            .Select(grant => new SourceAttributionPresentationView(
                                "origin-modifier:" + grant.GrantId + ":" + grant.SkillId, grant.SourceId,
                                Detail: "Native Origin fixed Skill modifier: +" + grant.Amount,
                                PresentationRequired: true)))
                        .Concat((effectiveSourceSkills ?? new JsonArray()).OfType<JsonObject>()
                            .Where(grant => ReadText(grant, "skillId") == item.Id)
                            .Select(grant => new SourceAttributionPresentationView(
                                ReadText(grant, "occurrenceId") ?? item.Id,
                                ReadText(grant, "sourceId") ?? "Origin or Life Experiences",
                                Detail: "Native composed Skill proficiency",
                                PresentationRequired: true)))
                        .Concat(classSkillSources.Where(choice => choice.SelectedValue == item.Id)
                            .Select(choice => new SourceAttributionPresentationView(
                                choice.ChoiceKey, choice.SourceConceptKey ?? "Class",
                                Detail: "Native Class Skill proficiency",
                                PresentationRequired: true))).ToArray(),
                    Family: item.IsFamily ? item.Id : item.FamilyId,
                    SupportsRanks: isCompetency && item.SupportsRanks != false,
                    IsFamily: item.IsFamily,
                    ChildCompetencyKeys: item.IsFamily
                        ? presentedTraining.Where(child => child.FamilyId == item.Id)
                            .Select(child => child.Id).ToArray()
                        : item.ComponentIds,
                    PresentationCategory: item.Kind is "skill" or "skill-family" ? "skill" : "competency",
                    RankInputKey: isCompetency && item.SupportsRanks != false ? item.Id : null,
                    AllocatedRanks: isCompetency && item.SupportsRanks != false
                        ? allocatedRanks.GetValueOrDefault(item.Id) : null,
                    ActivityCheckModifier: isCompetency ? activityTotal : null,
                    ActivityCheckAbility: taskAbility,
                    TrainingDependency: dependency,
                    LevelName: isCompetency && dependency is null && level is not null
                        ? ReadText(values[item.Id + ".level"], "levelName") : null,
                    MaximumLevel: isCompetency ? ReadInt(values[item.Id + ".level"], "maximumLevel") : null,
                    MaximumAllocatedRanks: isCompetency && dependency is null && !verifiedTraining
                        ? Numeric(values, item.Id + ".allocation-maximum") : null,
                    AssociatedAbilities: isCompetency ? item.AssociatedAbilities : null,
                    AssociatedTools: isCompetency ? item.AssociatedTools : null,
                    Description: item.Description);
            }).ToArray(),
            presentedTraining.Where(item => item.ComponentIds?.Count > 0)
                .Select(item => new CompetencyRelationshipPresentationView(
                    item.Id, item.ComponentIds!, Composition: item.Composition)).ToArray());
        var trainingBaseline = calculatedTraining.Entries.Any(entry => entry.TrainingDependency is not null);
        var resolvedWalkingSpeed = originIntrinsics?.BaseWalkingSpeedFeet is null || routineStateUnavailable ||
            unmodeledNativeConditions || encumbranceEnabled &&
                ReadText(projection["encumbrance"], "status") is not ("unencumbered" or "encumbered" or "heavily-encumbered")
            ? null : ResolvedMovement(values, "movement.walk");
        var defenses = new List<DefensePresentationView>();
        if (defenseContributions is not null && !allocationWithholdsValues)
            foreach (var (key, label) in new[] { ("ac.normal", "Armor Class"), ("ac.touch", "Touch AC"),
                ("ac.flat-footed", "Flat-Footed AC"), ("ac.touch-flat-footed", "Exposed Touch AC"),
                ("ac.base", "Base AC") })
                if (Numeric(values, key, provisionalAbilityValues) is int number)
                    defenses.Add(new(key, label, number));
        // Native class configuration is independent of unrelated partial mechanics.
        // Forward the evaluator's requirements, not the presence of a class ID.
        var configuration = ReadNativeClassConfiguration(projection, nativeChoices.HasUnmappedChoices);
        if (classHistoryReview is not null)
            configuration = configuration with
            {
                Status = "unavailable",
                Issues = configuration.Issues.Concat(new[] {
                    "Historical class decisions require review. Existing advancement receipts are unchanged. (" +
                    classHistoryReview + ")" }).ToArray()
            };
        if (configuration.Status is "resolved" or "incomplete")
        {
            // The projection alone does not check every option prerequisite.
            // Revalidate saved selections without treating them as new acquisitions.
            foreach (var id in nativeChoices.Ids)
            {
                try
                {
                    var eligibility = await NativeCharacterOptionSelections.EvaluateAsync(
                        gateway, request, id, id, cancellationToken);
                    if (eligibility.Status == "eligible") continue;
                    configuration = configuration with
                    {
                        Status = configuration.Status == "unavailable" || eligibility.Status != "ineligible"
                            ? "unavailable" : "invalid",
                        Issues = configuration.Issues.Concat(
                            new[] { id + ": " + string.Join("; ", eligibility.Requirements) }).ToArray()
                    };
                }
                catch (RulesCoreGatewayException)
                {
                    configuration = configuration with
                    {
                        Status = "unavailable",
                        Issues = configuration.Issues.Concat(
                            new[] { id + ": Native eligibility could not be verified." }).ToArray()
                    };
                }
            }
        }
        var abilityChoices = ReadAbilityImprovementChoices(projection, improvementPrefix);
        var classFeatures = ReadGrantedFeatures(projection, classEntries
            .Where(entry => entry.Level.HasValue)
            .Select(entry => (entry.RuleConceptKey, entry.Id.ToString("D"), entry.Level!.Value)));
        var equipmentChoices = NativeEquipmentChoicePresentation.ReadChoices(projection,
            classEntries.Select(entry => (entry.RuleConceptKey, entry.Id.ToString("D"))), state, classFeatures);
        var ruleChoices = abilityChoices.Concat(classSkillChoices).Concat(duplicateSkillChoices)
            .Concat(equipmentChoices).ToArray();
        // Preserve Core's reason for each unavailable numeric target. Missing
        // values are never turned into executable zero modifiers.
        var unavailableChecks = new List<UnavailableCheckPresentationView>();
        void ExplainCheck(string key, string label, string nativeKey, bool withheld, string fallback,
            string? ability = null)
        {
            if (!withheld && Numeric(values, nativeKey, provisionalAbilityValues) is not null) return;
            var reason = ReadText(values[nativeKey], "reason");
            if (ability is not null && !(effectiveScores ?? abilities).ContainsKey(ability))
                reason = "Enter the " + Display(ability) + " base score in Guided Setup > Abilities.";
            else if (withheld)
                reason = routineStateUnavailable ? "Saved routine state is unavailable; reload the character." :
                    allocationWithholdsValues ? "Complete the outstanding ability improvement in Advancement." :
                    originCatalogChanged || originRevisionUnverified ? "Review and revalidate the committed Origin against the active rules." :
                    hasCommittedOrigin && coverage is null ? "The committed Origin contribution is not available from Rules Core." :
                    unmodeledNativeConditions ? "Native condition effects are unavailable; review the active conditions." :
                    fallback;
            else if (reason == "Proficiency bonus unresolved.")
                reason = "The native Class proficiency progression is unavailable; review Class and Advancement.";
            unavailableChecks.Add(new(key, label, reason ?? fallback));
        }
        foreach (var ability in Abilities)
            ExplainCheck("ability:" + ability, Display(ability) + " Check",
                "ability." + ability + ".modifier", abilityUnresolved, "Review the unresolved Origin ability contribution.", ability);
        foreach (var save in Saves)
            ExplainCheck("save:save." + save, Display(save) + " Save", "save." + save,
                savesUnresolved, "The governing ability or native saving throw progression is unavailable.",
                save switch { "fortitude" => "constitution", "reflex" => "dexterity", "will" => "wisdom", _ => save });
        ExplainCheck("initiative", "Initiative", "initiative", initiativeUnresolved,
            "Review the active Origin or conditions affecting initiative.", "dexterity");
        foreach (var item in presentedTraining.Where(item => !item.IsFamily && item.Kind != "competency"))
            ExplainCheck("training:" + item.Id, item.Name, item.Id + ".total", trainingUnresolved,
                TrainingDependency(item) ?? (item.ComponentIds is { Count: > 0 }
                    ? "Review the required component Skills; native composite proficiency may be unavailable."
                    : "Review this native Skill's training profile and governing ability."), item.GoverningAbility);
        var lifeFeatures = ReadLifeFeatures(savedSourceResult);
        var establishedFeatures = classFeatures is null && lifeFeatures is null
            ? null : (classFeatures ?? []).Concat(lifeFeatures ?? []).ToArray();
        var nativeArmor = projection["armorPreview"];
        var nativeShield = projection["shieldPreview"];
        var armorCapability = ReadText(metadata["capabilities"], "verifiedOrdinaryArmorTraining");
        string? armorAuthorityDiagnostic = null;
        var independentlyResolvedArmor = false;
        // This is server-owned, revision-bound input assembled from the
        // persisted build, life choices and revalidated Origin, not a browser
        // assertion of the absence of training. Do not compose incomplete sources.
        var savedArmorSources = armorCapability == "owner-sources-v1" &&
            savedTrainingSources is not null && decisionPrimary is not null &&
            originIntrinsics is not null && !unknownFoundation && !manualRuleBaseline &&
            !unknownTraining && !manualConditions && savedSourceResult is not null &&
            classEntries.Length == 1 && resourceAction is null;
        JsonObject? verifiedActions = null;
        JsonObject? verifiedSpellAccuracy = null;
        JsonObject? verifiedEquipment = null;
        var armorHolding = ReadText(nativeArmor, "holdingId");
        var armorStatus = ReadText(nativeArmor, "status");
        var needsArmorTraining = armorHolding is not null && armorStatus == "training-unresolved";
        var ordinaryAttackSupported = ReadText(metadata["capabilities"], "ordinaryAttackAccuracy") ==
            "owner-source-spell-basis-v1";
        // Do not certify an ability baseline that omitted Origin effects or
        // outstanding advancement decisions.
        var completeAttackInputs = ordinaryAttackSupported && !abilityUnresolved &&
            !classAbilityAllocationUnresolved && !unmodeledNativeConditions &&
            (!encumbranceEnabled || encumbrance is not null);
        var needsAttackTraining = savedArmorSources && ordinaryAttackSupported && armorPreview is not null &&
            armorStatus is ("no-armor" or "resolved" or "training-unresolved");
        if (state is not null && committedOriginRevision is long armorOriginRevision &&
            (needsArmorTraining && (armorCapability == "owner-revision-v1" || savedArmorSources) || needsAttackTraining))
        {
            var authoritative = await NativeVerifiedTrainingReader.ResolveAsync(gateway, build, state, rulesetId,
                fingerprint, armorOriginRevision, effectiveScores ?? abilities, classEntries, nativeChoices.Ids, cancellationToken, armorPreview,
                savedArmorSources ? savedTrainingSources : null,
                savedArmorSources ? decisionPrimary! with { AttackInputsComplete = completeAttackInputs } : null,
                projectedArmorHoldingId: armorHolding);
            armorAuthorityDiagnostic = authoritative.Diagnostic;
            verifiedEquipment = authoritative.VerifiedEquipment;
            if (armorHolding is null && armorStatus == "no-armor")
            {
                verifiedActions = authoritative.VerifiedActions;
                verifiedSpellAccuracy = authoritative.VerifiedSpellAccuracy;
            }
            else if (authoritative is { Armor: { } verifiedArmor, ArmorCoverage: { } armorCoverage } &&
                ReadText(verifiedArmor, "equipmentTypeId") == ReadText(nativeArmor, "equipmentTypeId") &&
                ReadInt(verifiedArmor, "armorCheckPenalty") == ReadInt(nativeArmor, "armorCheckPenalty") &&
                projection["inventory"]?["items"] is JsonArray projectedItems &&
                projectedItems.OfType<JsonObject>().SingleOrDefault(item =>
                    ReadText(item, "occurrenceId") == armorHolding) is { } projectedItem)
            {
                // Keep the current physical projection. The independently verified
                // response supplies only the binary training and roll effects.
                projectedItem["equipmentCoverage"] = armorCoverage.DeepClone();
                var refreshed = (JsonObject)nativeArmor!.DeepClone();
                foreach (var key in new[] { "status", "proficient", "attackRollAdjustment", "affectedSkillDisadvantage" })
                    refreshed[key] = verifiedArmor[key]?.DeepClone();
                nativeArmor = refreshed;
                independentlyResolvedArmor = true;
                verifiedActions = authoritative.VerifiedActions;
                verifiedSpellAccuracy = authoritative.VerifiedSpellAccuracy;
                armorAuthorityDiagnostic = null;
            }
            else
                armorAuthorityDiagnostic ??= "unverified-authority:armor-training";
        }
        var inventory = inventoryInput is null || state is null ? null :
            NativeInventoryPresentation.Read(projection["inventory"], state.InventoryItemOccurrences, nativeArmor, nativeShield,
                projection["encumbrance"], encumbranceEnabled);
        var projectedEquipment = new HashSet<Guid>();
        if (armorPreview is not null && ReadText(nativeArmor, "status") is "resolved" or "training-unresolved" &&
            Guid.TryParseExact(ReadText(nativeArmor, "holdingId"), "D", out var projectedArmor))
            projectedEquipment.Add(projectedArmor);
        if (shieldPreview is not null && ReadText(nativeShield, "status") == "resolved" &&
            Guid.TryParseExact(ReadText(nativeShield, "holdingId"), "D", out var projectedShield))
            projectedEquipment.Add(projectedShield);
        if (state is not null)
            manualEquipment = state.InventoryItemOccurrences.Any(item =>
                item.IsAttuned || item.IsEquipped && !projectedEquipment.Contains(item.Id));
        var knownAttackInputs = completeAttackInputs && !manualRuleBaseline && !manualConditions &&
            !unknownFoundation && !unknownTraining && inventory is not null && state is not null &&
            !state.InventoryItemOccurrences.Any(item => item.IsAttuned ||
                item.IsEquipped && !projectedEquipment.Contains(item.Id) &&
                inventory.ItemOccurrences?.SingleOrDefault(row => row.OccurrenceId == item.Id)?.Facts?
                    .Any(fact => fact.Key == "equipment-category" && fact.Value == "weapon") != true);
        var damageAbilities = !abilityUnresolved && !classAbilityAllocationUnresolved && !manualRuleBaseline
            ? Abilities.Where(ability => Numeric(values, "ability." + ability + ".modifier") is not null)
                .ToDictionary(ability => ability, ability => Numeric(values, "ability." + ability + ".modifier")!.Value)
            : null;
        var actions = NativeActionPresentation.Read(projection["actionProjection"], classFeatures, inventory,
            verifiedActions, ReadText(nativeArmor, "status") == "no-armor" ? 0 :
                ReadText(nativeArmor, "status") == "resolved" ? ReadInt(nativeArmor, "attackRollAdjustment") : null,
            ordinaryAttackSupported, damageAbilities, knownAttackInputs);
        var senses = new List<CalculatedMechanicalValuePresentationView>();
        if (lowLightVision is not null)
            senses.Add(new("sense.low-light-vision", "Low-Light Vision",
                "Dim Light perceived as Bright Light; Darkness unchanged",
                SourceAttributions: [SenseSource(lowLightVision.GrantId, lowLightVision.SourceId,
                    lowLightVision.OccurrencePath)]));
        if (darkvision is not null)
            senses.Add(new("sense.darkvision", "Darkvision",
                darkvision.RequiresSunlightSensitivity
                    ? $"{darkvision.RangeFeet} ft; Sunlight Sensitivity in direct, unprotected sunlight"
                    : $"{darkvision.RangeFeet} ft",
                SourceAttributions: [SenseSource(darkvision.GrantId, darkvision.SourceId,
                    darkvision.OccurrencePath)]));
        foreach (var sense in tremorsense ?? [])
        {
            var materials = string.Join(" or ", sense.ContactMaterials);
            var rule = sense.Activation == "passive"
                ? $"{sense.RangeFeet} ft; requires shared contact with {materials}"
                : $"{sense.RangeFeet} ft for {sense.DurationMinutes} min; Bonus Action while touching {materials}; proficiency bonus uses per Long Rest";
            senses.Add(new("sense.tremorsense:" + sense.GrantId, "Tremorsense", rule,
                SourceAttributions: [SenseSource(sense.GrantId, sense.SourceId, sense.OccurrencePath)]));
        }
        static SourceAttributionPresentationView SenseSource(string grant, string source, string path) =>
            new("origin-grant:" + grant, "Native Species/Ancestry trait",
                Detail: source + path, PresentationRequired: true);

        var mechanics = new CharacterMechanicsPresentationView(
            Actions: actions?.Actions,
            ActionProjectionStatus: actions?.Status,
            OrdinarySpellAccuracy: NativeActionPresentation.ReadSpellBasis(verifiedSpellAccuracy,
                ReadText(nativeArmor, "status") == "no-armor" ? 0 :
                ReadText(nativeArmor, "status") == "resolved" ? ReadInt(nativeArmor, "attackRollAdjustment") : null),
            Inventory: inventory,
            ArmorRolls: ReadArmorRolls(nativeArmor),
            Defenses: defenses.Count == 0 ? null : new DefenseGroupPresentationView(defenses,
                defenses.Any(d => d.Key == "ac.normal") ? "ac.normal" : null),
            AbilityValues: abilityValues.Count == 0 ? null : abilityValues,
            Training: NativeTrainingCardProjection.Read(training,
                verifiedEquipment?["trainingSummary"] is null ? projection["effectiveEquipment"] : verifiedEquipment,
                savedSourceResult),
            SavingThrows: savingThrows.Count == 0 ? null : savingThrows,
            CombatFundamentals: combat,
            HealthTracks: health,
            Competencies: calculatedTraining,
            Features: establishedFeatures,
            SpellcastingProfiles: spellcasting,
            Senses: senses.Count == 0 ? null : senses,
            Movement: resolvedWalkingSpeed is { } walk
                ? [new CalculatedMechanicalValuePresentationView(
                    "movement.walk", "Walking Speed", walk, Unit: "ft")]
                : null,
            CharacterMetadata: originIntrinsics is null
                ? null : IntrinsicMetadata(originIntrinsics),
            RuleChoices: ruleChoices.Length == 0 ? null : ruleChoices,
            NativeClassConfiguration: configuration,
            UnavailableChecks: unavailableChecks);
        var diagnosticCodes = new List<string>();
        if (classHistoryReview is not null) diagnosticCodes.Add("class:" + classHistoryReview);
        if (spellPreviewIssue is not null) diagnosticCodes.Add("spellcasting:" + spellPreviewIssue);
        if (originCatalogChanged) diagnosticCodes.Add("ruleset-fingerprint-mismatch:origin");
        if (hasCommittedOrigin && coverage is null) diagnosticCodes.Add("unverified-authority:origin-coverage");
        if (originIntrinsics is { BaseWalkingSpeedFeet: null })
            diagnosticCodes.Add("construct:operating-movement-unresolved");
        if (routineStateUnavailable) diagnosticCodes.Add("missing-input:routine-state");
        if (manualEquipment) diagnosticCodes.Add("manual-adjudication:equipment");
        if (inventoryInput is not null && inventory is null)
            diagnosticCodes.Add("native-inventory:projection-unavailable");
        if (armorAuthorityDiagnostic is not null) diagnosticCodes.Add(armorAuthorityDiagnostic);
        // The owner reply is applied to the worn armor only. Other inventory
        // and whole-character equipment diagnostics still describe the ordinary projection.
        if (projection["effectiveEquipment"] is JsonObject equipmentProjection &&
            ReadText(equipmentProjection, "coverageScope") != "composed")
            diagnosticCodes.Add("equipment:source-coverage-partial");
        if (equipmentChoices.Any(choice => choice.State != "resolved"))
            diagnosticCodes.Add("equipment:class-choices-pending");
        if (manualConditions) diagnosticCodes.Add("manual-adjudication:conditions");
        if (manualRulesInputs) diagnosticCodes.Add("manual-adjudication:unmapped-rules-inputs");
        if (nativeChoices.HasUnmappedChoices) diagnosticCodes.Add("native-option:invalid-saved-choice");
        if (invalidHitPointHistory) diagnosticCodes.Add("missing-input:invalid-hit-point-history");
        if (originHp is not null && !supportsOriginHp)
            diagnosticCodes.Add("origin:hit-point-composition-unavailable");
        if (invalidAbilityIdentities) diagnosticCodes.Add("invalid-input:ability-score-identities");
        if (lifeExperiencePending && !verifiedTraining && pendingLifeTargets is null)
            diagnosticCodes.Add("life-experiences:training-unavailable");
        if (!verifiedTraining && prospectiveLifeTargets is { Count: > 0 })
            diagnosticCodes.Add("life-experiences:training-choices-pending");
        if (!verifiedTraining && pendingLifeTargets is { Count: > 0 })
            diagnosticCodes.Add("life-experiences:applied-training-unresolved");
        if (classSkillChoices.Any(choice => choice.State == "incomplete"))
            diagnosticCodes.Add("class:skill-choices-pending");
        if (unknownTraining)
            diagnosticCodes.Add("training:unknown-saved-identity");
        if ((state?.RulesInputs ?? []).Any(input =>
                input.Kind == CharacterRulesInputKinds.CompetencyRank && skillIds.Contains(input.Key) ||
                input.Kind == CharacterRulesInputKinds.Training && competencyIds.Contains(input.Key)))
            diagnosticCodes.Add("training:retired-native-inputs-ignored");
        if (defenseContributions is null) diagnosticCodes.Add(validManualDefense
            ? "missing-input:defense-contributions" : "invalid-input:manual-defense-contribution");
        if (verifiedInputs is not null && verified is null) diagnosticCodes.Add("unverified-authority:primary-input-snapshot");
        if (classAbilityAllocationUnresolved) diagnosticCodes.Add(provisionalAbilityValues
            ? "provisional:class-ability-allocation" : "unverified-authority:class-ability-allocation");
        if (!verifiedTraining)
            foreach (var id in composeSourceSkills
                ? duplicateSkillChoices.Where(choice => choice.State != "resolved").Select(choice => choice.ChoiceKey)
                : duplicateSourceSkills)
                diagnosticCodes.Add("training-duplicate-choice-required:" + id);
        if (trainingUnresolved) diagnosticCodes.Add("unverified-authority:training");
        else if (trainingBaseline) diagnosticCodes.Add("baseline:training-composition-pending");
        if (projection["issues"] is JsonArray nativeIssues)
            foreach (var issue in nativeIssues)
                if (ReadText(issue, "code") is { Length: > 0 } code &&
                    !(independentlyResolvedArmor && code == "armor-training-unresolved"))
                    diagnosticCodes.Add("native-projection:" + code);
        var partial = originIntrinsics is { BaseWalkingSpeedFeet: null } ||
            hasCommittedOrigin && (coverage is null || !coverage.AbilityScores ||
            !coverage.SavingThrows || !coverage.Initiative || !coverage.MaximumHitPoints ||
            !coverage.TrainingTotals || !coverage.Defenses) ||
            unmodeledSelections || manualRuleBaseline || manualEquipment ||
            manualConditions || trainingUnresolved || trainingBaseline || unknownTraining ||
            !verifiedTraining && (prospectiveLifeTargets is { Count: > 0 } ||
                classSkillChoices.Any(choice => choice.State != "resolved") ||
                duplicateSkillChoices.Any(choice => choice.State != "resolved")) ||
            invalidHitPointHistory || invalidAbilityIdentities ||
            ReadText(projection, "status") != "resolved" ||
            (projection["issues"] is JsonArray issues && issues.Count != 0) ||
            (projection["requiredChoices"] is JsonArray choices && choices.Count != 0);
        // Only retain exact, nonprovisional health dependencies for the
        // server-side recovery consumer. This is not a client display baseline.
        JsonNode? restProjection = null;
        if (state is not null && state.MutationRevision is >= 0 &&
            state.MutationRevision == build.MutationRevision &&
            !hpUnresolved && !abilityUnresolved && !classAbilityAllocationUnresolved &&
            !manualRuleBaseline && !manualConditions && state.Conditions.Count == 0 &&
            (managedMagicRows.Length == 0 || managedOrdinaryProjection is not null) &&
            maximumHp is > 0 && !invalidHitPointHistory &&
            configuration.Status == "resolved" &&
            ReadText(values["hit-points.maximum"], "status") == "resolved" &&
            ReadText(values["ability.constitution.modifier"], "status") == "resolved" &&
            ReadText(projection["hitDieEntitlements"], "status") == "resolved")
        {
            restProjection = new JsonObject
            {
                ["contractVersion"] = projection["contractVersion"]?.DeepClone(),
                ["rulesetId"] = projection["rulesetId"]?.DeepClone(),
                ["fingerprint"] = projection["fingerprint"]?.DeepClone(),
                ["status"] = projection["status"]?.DeepClone(),
                ["values"] = new JsonObject
                {
                    ["hit-points.maximum"] = values["hit-points.maximum"]?.DeepClone(),
                    ["ability.constitution.modifier"] = values["ability.constitution.modifier"]?.DeepClone()
                },
                ["featureIds"] = projection["featureIds"]?.DeepClone(),
                ["resources"] = projection["resources"]?.DeepClone(),
                ["requiredChoices"] = projection["requiredChoices"]?.DeepClone(),
                ["issues"] = projection["issues"]?.DeepClone(),
                ["hitDieEntitlements"] = projection["hitDieEntitlements"]?.DeepClone(),
                ["ordinaryCasting"] = managedOrdinaryProjection?.DeepClone()
            };
            // Server-only resolved score inputs for operations that require
            // effective abilities. Do not reconstruct from base scores when
            // Origin/allocations are involved. The rest consumer ignores them.
            if (hasCommittedOrigin && originProjection is not null && Abilities.All(a =>
                ReadText(values["ability." + a + ".score"], "status") == "resolved" &&
                Numeric(values, "ability." + a + ".score") is not null))
                restProjection["effectiveAbilityScores"] = JsonSerializer.SerializeToNode(
                    Abilities.ToDictionary(a => a, a => Numeric(values, "ability." + a + ".score")!.Value), JsonOptions);
        }
        return new(partial ? "partial" : "resolved", mechanics,
            partial
                ? manualRuleBaseline || manualNativeCondition
                    ? "Calculated values exclude unmapped routine effects, unavailable conditions, or invalid class choices. Review those inputs and adjudicate any missing effects."
                    : hasCommittedOrigin
                    ? originRevisionUnverified
                        ? "The verified Origin revision is missing, invalid, or does not match the committed Origin. Origin-dependent values are withheld pending revalidation."
                        : originCatalogChanged
                            ? "Native rules changed after Origin verification. Origin-dependent values are withheld pending revalidation; independently calculated Class values remain available."
                        : originIntrinsics is null
                            ? "The committed Origin's Species/Ancestry characteristics and trait effects have not been verified for native character projection."
                            : coverage is null
                                ? "Verified base Species/Ancestry characteristics, supported passive senses and any resolved native movement are shown. Other Origin traits and dependent mechanics remain unresolved."
                                : classAbilityAllocationUnresolved
                                    ? provisionalAbilityValues
                                        ? "Ability-dependent numbers are provisional until outstanding class ability improvements are applied."
                                        : "Class ability improvement allocation is unresolved. Class progression and independently verified values remain available."
                                    : "Native values are calculated from saved inputs. Review the specific unresolved choices or effects before relying on missing totals."
                    : "Native Rules Core calculated only supported values. Unmapped selections, missing inputs, or rule effects remain unresolved."
                : null,
            classNames, diagnosticCodes.Distinct(StringComparer.Ordinal).ToArray(),
            Numeric(values, "advancement.total-level"), fingerprint, restProjection, decisionPrimary, resourceChange);
    }

    private static IReadOnlyList<CalculatedMechanicalValuePresentationView>
        IntrinsicMetadata(VerifiedOriginIntrinsics intrinsics) =>
        [
            new("origin.base-creature-type", "Base Creature Type",
                intrinsics.CreatureType,
                SourceAttributions: IntrinsicGrantSource(intrinsics.CreatureTypeGrant)),
            new("origin.base-size", "Base Size", intrinsics.Size,
                SourceAttributions: IntrinsicGrantSource(intrinsics.SizeGrant)),
            .. (intrinsics.BaseWalkingSpeedFeet is int walk
                ? new CalculatedMechanicalValuePresentationView[] {
                    new("origin.base-walk-speed", "Base Walking Speed", walk, Unit: "ft",
                        SourceAttributions: IntrinsicGrantSource(intrinsics.WalkingSpeedGrant)) }
                : [])
        ];

    private static ArmorRollPresentationView? ReadArmorRolls(JsonNode? armor)
    {
        var status = ReadText(armor, "status");
        if (status is null or "no-armor") return null;
        var affected = (armor?["affectedSkillIds"] as JsonArray)?.Deserialize<string[]>(JsonOptions) ?? [];
        var penalty = status == "resolved" ? ReadInt(armor, "attackRollAdjustment") : null;
        if (status == "unresolved" || penalty is null)
            return new(false, null, affected);
        return new(true, penalty, armor?["affectedSkillDisadvantage"]?.GetValue<bool>() == true ? affected : []);
    }

    // Attribution describes the Origin baseline, not effective movement.
    // Rules Core still evaluates conditions and other movement effects.
    private static IReadOnlyList<SourceAttributionPresentationView>?
        IntrinsicGrantSource(VerifiedOriginIntrinsicGrant? grant) =>
        grant is null ? null :
        [new SourceAttributionPresentationView(
            "origin-grant:" + grant.GrantId, "Native Species/Ancestry intrinsic",
            Detail: grant.SourceId + grant.OccurrencePath,
            PresentationRequired: true)];

    private sealed record NativeTrainingSummary(
        string Id, string Name, string Kind, string? GoverningAbility = null,
        string? FamilyId = null, IReadOnlyList<string>? ComponentIds = null,
        string? Composition = null, bool IsFamily = false, bool? SupportsRanks = null,
        IReadOnlyList<string>? AssociatedAbilities = null,
        IReadOnlyList<string>? AssociatedTools = null,
        IReadOnlyList<string>? Description = null);

    private static IReadOnlyList<NativeTrainingSummary> ReadTrainingPresentation(
        JsonNode projection, IReadOnlyList<NativeTrainingSummary> identities)
    {
        // Older native responses remain readable during coordinated deployment.
        // Structure is supplied by Core, never reconstructed from display names.
        if (projection["training"] is null) return identities;
        if (projection["training"] is not JsonArray entries)
            throw new RulesCoreGatewayException("Native training presentation is invalid.");
        NativeTrainingSummary[] items;
        try
        {
            items = entries.Select(entry => entry?.Deserialize<NativeTrainingSummary>(JsonOptions)
                ?? throw new JsonException("Missing training entry.")).ToArray();
        }
        catch (JsonException)
        {
            throw new RulesCoreGatewayException("Native training presentation is invalid.");
        }
        var byId = items.Where(item => !string.IsNullOrWhiteSpace(item.Id))
            .DistinctBy(item => item.Id).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var known = identities.ToDictionary(item => item.Id, StringComparer.Ordinal);
        if (byId.Count != items.Length ||
            identities.Any(item => !byId.TryGetValue(item.Id, out var presented) ||
                presented.Kind != item.Kind || presented.Name != item.Name) ||
            items.Any(item => string.IsNullOrWhiteSpace(item.Name) ||
                (item.IsFamily ? item.Kind != "skill-family" || !item.Id.StartsWith("skill.", StringComparison.Ordinal)
                    : !known.ContainsKey(item.Id)) ||
                (item.FamilyId is not null && (!byId.TryGetValue(item.FamilyId, out var family) || !family.IsFamily)) ||
                item.ComponentIds?.Any(id => id == item.Id || !byId.TryGetValue(id, out var child) ||
                    child.Kind != item.Kind || child.IsFamily) == true))
            throw new RulesCoreGatewayException("Native training presentation does not match its catalog.");
        return items;
    }

    private static async Task<IReadOnlyList<NativeTrainingSummary>> LoadNativeTrainingCatalogAsync(
        INativeRulesCoreGateway gateway, string rulesetId, string fingerprint,
        CancellationToken cancellationToken)
    {
        var result = new List<NativeTrainingSummary>();
        foreach (var category in new[] { "skill", "competency" })
        {
            for (var offset = 0; offset < 500; offset += 100)
            {
                var page = await gateway.SearchNativeOptionsAsync(
                    fingerprint, category, null, 100, offset, cancellationToken);
                if (ReadText(page, "rulesetId") != rulesetId ||
                    ReadText(page, "fingerprint") != fingerprint ||
                    page["options"] is not JsonArray entries)
                    throw new RulesCoreGatewayException(
                        "Native Skill/Competency catalog does not match the active snapshot.");
                foreach (var entry in entries)
                {
                    var id = ReadText(entry, "id");
                    var name = ReadText(entry, "name");
                    if (ReadText(entry, "kind") != category ||
                        string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
                        throw new RulesCoreGatewayException(
                            "Native Skill/Competency catalog contains an invalid summary.");
                    result.Add(new(id, name, category));
                }
                if (entries.Count < 100) break;
                if (offset == 400)
                    throw new RulesCoreGatewayException(
                        "Native Skill/Competency catalog exceeds the supported page limit.");
            }
        }
        if (result.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != result.Count)
            throw new RulesCoreGatewayException("Native Skill/Competency identities are duplicated.");
        return result;
    }

    /// <summary>
    /// Render only resource systems that the native class projection actually
    /// grants. A missing current value stays unconfigured; recovery is never
    /// inferred for resources whose native schedule is unsupported.
    /// </summary>
    private static IReadOnlyList<SpellcastingProfilePresentationView>? ProjectNativeResources(
        JsonArray? resources, bool readOnlyPreview = false)
    {
        if (resources is null || resources.Count == 0) return null;
        var groups = new Dictionary<string, List<SpellcastingResourcePresentationView>>(
            StringComparer.Ordinal);
        foreach (var resource in resources)
        {
            var id = ReadText(resource, "id");
            var maximum = ReadInt(resource, "maximum");
            if (string.IsNullOrWhiteSpace(id) ||
                !id.StartsWith("resource.", StringComparison.Ordinal) ||
                maximum is null or < 0)
                continue;
            var (family, label) = id switch
            {
                "resource.pact-magic" => ("pact-magic", "Pact Magic"),
                "resource.sorcery-points" => ("sorcery-points", "Sorcery Points"),
                _ when id.StartsWith("resource.spell-slot.", StringComparison.Ordinal) =>
                    ("spell-slots", "Spell Slots"),
                _ => (id, Display(id["resource.".Length..].Replace('-', ' ')))
            };
            if (!groups.TryGetValue(family, out var entries))
            {
                entries = [];
                groups.Add(family, entries);
            }
            var level = ReadInt(resource, "spellLevel");
            var resourceLabel = family == "spell-slots" && level is > 0
                ? "Level " + level + " Slots" : label;
            var current = ReadInt(resource, "current");
            var recovery = ReadText(resource, "recovery");
            entries.Add(new SpellcastingResourcePresentationView(
                id, resourceLabel, current is null ? "unconfigured" : "resolved",
                Current: current, Maximum: maximum,
                RecoveryProcedureKey: recovery is "short-rest" or "long-rest" or "short-or-long-rest"
                    ? recovery : null,
                SpellLevel: level is >= 0 and <= 100 ? level : null,
                ReadOnlyPreview: readOnlyPreview));
        }
        if (groups.Count == 0) return null;
        return groups.Select(group => new SpellcastingProfilePresentationView(
            "native." + group.Key,
            group.Key switch {
                "pact-magic" => "Pact Magic",
                "sorcery-points" => "Sorcery Points",
                "spell-slots" => "Spell Slots",
                _ => group.Value[0].Label
            },
            ResourceSystem: new DisplayFieldPresentationView(
                "native-resource-system", "Resource System", group.Key),
            Resources: group.Value)).ToArray();
    }

    private static IReadOnlyList<CharacterFeaturePresentationView>? ReadLifeFeatures(JsonNode? sourceResult)
    {
        if (sourceResult?["resolvedFeatureGrants"] is not JsonArray grants) return null;
        var features = new List<CharacterFeaturePresentationView>();
        foreach (var grant in grants.OfType<JsonObject>())
        {
            if (ReadText(grant, "kind") != "manual-feature" ||
                ReadText(grant, "sourceId") is not { Length: > 0 } source ||
                ReadText(grant, "occurrenceId") is not { Length: > 0 } occurrence ||
                ReadText(grant, "grantPath") is not { Length: > 0 } path ||
                grant["authoredEffect"] is not JsonObject effect ||
                ReadText(effect, "name") is not { Length: > 0 } name) continue;
            var key = "life-feature:" + occurrence + ":" + path;
            features.Add(new(key, name, "life-feature", "established",
                SourceConceptKey: source, GrantingSourceKind: "Life Experiences",
                Effects: ReadText(effect, "description") is { Length: > 0 } description
                    ? [new("description", "Rules", description),
                       new("execution", "Execution", "Manual adjudication")] : null,
                SourceAttributions: [new(key, source, Detail: path, PresentationRequired: true)]));
        }
        return features;
    }

    // The exact-fingerprint projection has already validated progression.
    // Do not turn arbitrary selected IDs, or descriptive effects, into executable grants.
    internal static IReadOnlyList<CharacterFeaturePresentationView>? ReadGrantedFeatures(JsonNode projection,
        IEnumerable<(string ClassId, string OccurrenceId, int Level)> tracks)
    {
        if (projection["grantedFeatures"] is not JsonArray features ||
            projection["featureIds"] is not JsonArray ids)
            return null;
        var grantedIds = ids.OfType<JsonValue>()
            .Where(value => value.TryGetValue<string>(out _))
            .Select(value => value.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var result = new List<CharacterFeaturePresentationView>();
        var classTracks = tracks.ToArray();
        var ambiguousIds = features.OfType<JsonObject>().Select(f => ReadText(f, "id"))
            .OfType<string>().GroupBy(id => id, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var feature in features.OfType<JsonObject>())
        {
            if (ReadText(feature, "id") is not { Length: > 0 } id ||
                !grantedIds.Contains(id) || ambiguousIds.Contains(id) ||
                ReadText(feature, "name") is not { Length: > 0 } name ||
                ReadText(feature, "kind") is not { Length: > 0 } kind)
                continue;
            var source = ReadText(feature, "sourceId");
            var occurrence = ReadText(feature, "classOccurrenceId");
            var level = ReadInt(feature, "acquisitionLevel");
            var parent = ReadText(feature, "parentFeatureId");
            var decision = ReadText(feature, "acquisitionDecisionId");
            var decisionLevel = ReadInt(feature, "decisionAcquisitionLevel");
            // A legacy descriptor without occurrence metadata must still
            // identify a uniquely owned class. An explicitly malformed modern
            // field must not be interpreted as an omitted legacy field.
            if (source is not { Length: > 0 } ||
                feature["classOccurrenceId"] is not null && string.IsNullOrWhiteSpace(occurrence) ||
                feature["acquisitionLevel"] is not null && level is null ||
                feature["parentFeatureId"] is not null && string.IsNullOrWhiteSpace(parent) ||
                feature["acquisitionDecisionId"] is not null && string.IsNullOrWhiteSpace(decision) ||
                feature["decisionAcquisitionLevel"] is not null && decisionLevel is null ||
                classTracks.Count(t => t.ClassId == source &&
                    (occurrence is null || t.OccurrenceId == occurrence) &&
                    (level is null ? occurrence is null : level >= 1 && level <= t.Level)) != 1 ||
                parent is not null && occurrence is null ||
                (decision is null) != (decisionLevel is null) ||
                decision is not null && (occurrence is null || level is null ||
                    decisionLevel is not >= 1 || decisionLevel > level))
                continue;
            grantedIds.Remove(id);
            var effects = new List<DisplayFieldPresentationView>();
            if (ReadText(feature, "description") is { Length: > 0 } description)
                effects.Add(new("description", "Rules", description));
            if (feature["executionDependencies"] is JsonNode dependencies)
            {
                var parsed = new List<DisplayFieldPresentationView>();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                if (dependencies is JsonArray { Count: > 0 and <= 32 } rows)
                    foreach (var row in rows.OfType<JsonObject>())
                    {
                        if (ReadText(row, "key") is not { Length: > 0 and <= 80 } key ||
                            key.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-') ||
                            !keys.Add(key) || ReadText(row, "reason") is not { Length: > 0 and <= 500 } reason ||
                            string.IsNullOrWhiteSpace(reason) || reason != reason.Trim() || reason.Any(char.IsControl))
                            continue;
                        parsed.Add(new("execution-dependency." + key, "Execution pending", reason));
                    }
                if (dependencies is JsonArray { Count: > 0 } all && parsed.Count == all.Count)
                    effects.AddRange(parsed);
                else
                    effects.Add(new("execution-dependency.unavailable", "Execution pending",
                        "Native execution dependency metadata could not be resolved."));
            }
            result.Add(new(id, name, kind, "established",
                SourceConceptKey: source, GrantingSourceKind: "Class progression",
                AcquisitionLevel: level,
                Effects: effects.Count == 0 ? null : effects.ToArray(),
                ParentFeatureId: parent, ClassOccurrenceId: occurrence,
                AcquisitionDecisionId: decision, DecisionAcquisitionLevel: decisionLevel));
        }
        // Reject dangling or cyclic relationships, including descendants of
        // invalid grants. The catalog classification is presentation data.
        var byId = result.ToDictionary(feature => feature.Key, StringComparer.Ordinal);
        return result.Where(HasValidAncestry).ToArray();

        bool HasValidAncestry(CharacterFeaturePresentationView feature)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { feature.Key };
            var current = feature;
            while (current.ParentFeatureId is string parentId)
            {
                if (!seen.Add(parentId) || !byId.TryGetValue(parentId, out var parent) ||
                    parent.ClassOccurrenceId != feature.ClassOccurrenceId ||
                    parent.SourceConceptKey != feature.SourceConceptKey ||
                    parent.AcquisitionLevel > current.AcquisitionLevel)
                    return false;
                current = parent;
            }
            return true;
        }
    }

    private static string FormatSpellAccessPreview(JsonObject spell, string spellId)
    {
        var facts = spell["facts"];
        var values = new List<string> { Display(spellId.Replace("spell.", "").Replace('-', ' ')) };
        if (ReadInt(facts, "level") is int tier) values.Add(tier == 0 ? "Cantrip" : "Level " + tier);
        if (spell["compatibleMethods"] is JsonArray methods)
        {
            string[] labels = ["Component", "Vocal", "Inscribed", "Material", "Ritual"];
            var compatible = methods.OfType<JsonValue>().Select(v =>
                v.TryGetValue<int>(out var method) && method >= 0 && method < labels.Length ? labels[method] : null)
                .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            if (compatible.Length > 0) values.Add(string.Join(" / ", compatible));
        }
        if (ReadText(spell, "status") is string status) values.Add(status);
        if (ReadText(spell, "reason") is string reason) values.Add(reason);
        return string.Join(" · ", values);
    }

    private static string Display(string key) =>
        char.ToUpperInvariant(key[0]) + key[1..];

    private static string? ReadText(JsonNode? node, string key)
    {
        try { return node?[key]?.GetValue<string>(); }
        catch (InvalidOperationException) { return null; }
    }

    private static int? ReadInt(JsonNode? node, string key)
    {
        try { return node?[key]?.GetValue<int>(); }
        catch (InvalidOperationException) { return null; }
    }

    private static object? ResolvedMovement(JsonObject values, string key)
    {
        if (Numeric(values, key) is int whole) return whole;
        var entry = values[key];
        if (ReadText(entry, "status") != "resolved" ||
            entry?["exactValue"] is not JsonValue fractional ||
            !fractional.TryGetValue<decimal>(out var feet) || feet < 0 || feet > int.MaxValue)
            return null;
        return feet;
    }

    private static int? Numeric(JsonObject values, string key, bool allowProvisional = false)
    {
        try
        {
            var entry = values[key];
            var status = ReadText(entry, "status");
            return status == "resolved" || (allowProvisional && status == "provisional")
                ? entry?["value"]?.GetValue<int>()
                : null;
        }
        catch (InvalidOperationException) { return null; }
    }
}
