using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Server-owned class/ordinary-resource request. This is NOT a
/// complete effective creature projection and must never be used to certify
/// casting ability, physiology, conditions or action eligibility.</summary>
public sealed record NativeMagicClassInput(JsonObject Character, CharacterOrdinaryCastingState? Managed,
    string? SelectedProfile)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static readonly string[] Abilities =
        ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"];

    public static NativeMagicClassInput? Build(CharacterBuildView build, CharacterStateView saved,
        string fingerprint, CharacterAdvancementPlanView? reviewed = null,
        CharacterClassAdvancementRequest? request = null, Guid? occurrence = null)
    {
        try
        {
            if (build.ReadOnly || saved.ReadOnly || build.CharacterId != saved.CharacterId ||
                build.MutationRevision != saved.MutationRevision || saved.MutationRevision is not >= 0 ||
                fingerprint is not { Length: 64 } || !fingerprint.All(char.IsAsciiHexDigitLower) ||
                build.BaseAbilityScoreInputs.Count != Abilities.Length ||
                Abilities.Any(key => build.BaseAbilityScoreInputs.Count(x => x.AbilityKey == key) != 1) ||
                build.ProgressionEntries.Count > 100 ||
                build.ProgressionEntries.Any(x => x.Kind != CharacterBuildAdvancementKinds.Class ||
                    x.Id == Guid.Empty || x.Level is not (> 0 and <= 20) ||
                    !x.RuleConceptKey.StartsWith("class.", StringComparison.Ordinal)) ||
                build.ProgressionEntries.Select(x => x.Id).Distinct().Count() != build.ProgressionEntries.Count ||
                build.ProgressionEntries.Select(x => x.RuleConceptKey).Distinct(StringComparer.Ordinal).Count() != build.ProgressionEntries.Count)
                return null;
            var tracks = build.ProgressionEntries.Select(x => new {
                classId = x.RuleConceptKey, level = x.Level!.Value, occurrenceId = x.Id.ToString("D") }).ToList();
            var inputs = (saved.RulesInputs ?? []).ToList();
            if (reviewed is not null)
            {
                if (request is null || occurrence is not Guid id || id == Guid.Empty || !reviewed.CanApply ||
                    request.ConfigureCurrentLevel || reviewed.NativeFingerprint != fingerprint ||
                    reviewed.TargetClassLevel != reviewed.CurrentClassLevel + 1)
                    return null;
                var index = tracks.FindIndex(x => x.occurrenceId == id.ToString("D"));
                if (reviewed.CurrentClassLevel == 0 ? index >= 0 :
                    index < 0 || tracks[index].classId != reviewed.ClassConceptKey ||
                    tracks[index].level != reviewed.CurrentClassLevel)
                    return null;
                var next = new { classId = reviewed.ClassConceptKey, level = reviewed.TargetClassLevel,
                    occurrenceId = id.ToString("D") };
                if (index >= 0) tracks[index] = next;
                else tracks.Add(next);
                foreach (var choice in request.SelectedOptions ?? new Dictionary<string, string>())
                {
                    inputs.RemoveAll(x => x.Kind == CharacterRulesInputKinds.Choice && x.Key == choice.Key);
                    inputs.Add(new(Guid.Empty, CharacterRulesInputKinds.Choice, choice.Key,
                        null, null, choice.Value, default, default));
                }
            }
            var choices = NativeCharacterOptionSelections.FromState(saved with { RulesInputs = inputs });
            if (choices.HasUnmappedChoices ||
                inputs.Any(x => CharacterOrdinaryCastingState.IsLegacyOrdinary(x.Key))) return null;
            var magic = inputs.Where(x => CharacterNativeMagicKeys.IsManaged(x.Key)).ToArray();
            if (magic.Length > 1 || magic.Any(x => x.Key != CharacterOrdinaryCastingState.Key ||
                x.Kind != CharacterRulesInputKinds.StringFact || x.TextValue is null)) return null;
            var managed = magic.Length == 0 ? null : CharacterOrdinaryCastingState.Decode(magic[0].TextValue!);
            var profileRows = inputs.Where(x => x.Key == "spellcasting.resource-system").ToArray();
            if (profileRows.Length > 1 || profileRows.Any(x => x.Kind != CharacterRulesInputKinds.Choice ||
                x.TextValue is not ("spell-points" or "spell-slots")) ||
                managed is not null && profileRows.Length > 0 && profileRows[0].TextValue != managed.Profile)
                return null;
            var resources = inputs.Where(x => x.Kind == CharacterRulesInputKinds.Resource &&
                !CharacterNativeHealthKeys.IsManaged(x.Key) && !CharacterNativeHealthKeys.IsLegacyDice(x.Key) &&
                !CharacterNativeHealthKeys.IsLegacyTemporary(x.Key)).ToDictionary(x => x.Key,
                    x => x.IntegerValue ?? throw new ArgumentException("Missing resource balance."), StringComparer.Ordinal);
            if (managed?.Profile == "spell-points") resources.Add("resource.spell-points", managed.Points!.Value);
            if (managed?.SlotsByTier is { } slots)
                for (var i = 0; i < slots.Count; i++) resources.Add("resource.spell-slot." + (i + 1), slots[i]);
            const string improvementPrefix = "native-asi.";
            var improvements = inputs.Where(x => x.Kind == CharacterRulesInputKinds.Choice &&
                x.Key.StartsWith(improvementPrefix, StringComparison.Ordinal)).ToDictionary(
                x => x.Key[improvementPrefix.Length..], x => x.TextValue ??
                    throw new ArgumentException("Missing ability allocation."), StringComparer.Ordinal);
            var learned = new List<object>();
            foreach (var choice in inputs.Where(x => x.Kind == CharacterRulesInputKinds.KnownSpell || CharacterNativeMagicKeys.IsLearned(x.Key)))
            {
                if (choice.Kind != CharacterRulesInputKinds.KnownSpell || choice.TextValue is not null ||
                    choice.IntegerValue is not null || choice.BooleanValue is not null ||
                    !CharacterNativeMagicKeys.TryReadLearned(choice.Key, out var source, out var spell)) return null;
                learned.Add(new { occurrenceId = source.ToString("D"), spellId = spell });
            }
            var character = JsonSerializer.SerializeToNode(new {
                rulesetId = "first-party-001", fingerprint,
                abilityScores = build.BaseAbilityScoreInputs.ToDictionary(x => x.AbilityKey, x => x.Score, StringComparer.Ordinal),
                abilityScoresAreBaseInputs = true, includeProvisionalAbilityValues = false,
                abilityImprovements = improvements, advancements = tracks, selectedOptions = choices.Ids,
                currentResources = resources, learnedSpellSelections = learned
            }, Wire)!.AsObject();
            return new(character, managed, managed?.Profile ?? profileRows.SingleOrDefault()?.TextValue);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException or OverflowException)
        { return null; }
    }

    public JsonObject? VerifiedSpellState(CharacterStateView saved,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> accepted, bool openSpellAccess,
        IReadOnlyList<CharacterEarnedClassLevelReceipt>? earned = null)
    {
        try
        {
            if (history.Count > 16384 || accepted.Count > 16384 ||
                accepted.Distinct(StringComparer.Ordinal).Count() != accepted.Count ||
                history.Any(x => x.ExpectedRevision >= saved.MutationRevision ||
                    !accepted.Contains(x.EventId, StringComparer.Ordinal)))
                return null;
            var active = CharacterSpellAcquisitionReceipt.Replay(history);
            var scoped = (saved.RulesInputs ?? []).Where(r => r.Kind == CharacterRulesInputKinds.KnownSpell || CharacterNativeMagicKeys.IsLearned(r.Key)).ToArray();
            if (scoped.Length != active.Count ||
                active.Any(x => !scoped.Any(r => r.Key ==
                CharacterNativeMagicKeys.Learned(x.OccurrenceId, x.SpellId!) &&
                r.Kind == CharacterRulesInputKinds.KnownSpell && r.TextValue is null &&
                r.IntegerValue is null && r.BooleanValue is null))) return null;
            var methodGrants = ReadEarnedGrants(saved, accepted, earned ?? [], MethodGrantDecision);
            var additionalGrants = ReadEarnedGrants(saved, accepted, earned ?? [], AcquisitionGrantDecision);
            if (methodGrants is null || additionalGrants is null) return null;
            // External opportunity receipts must match the independently
            // earned grant, not merely a spell choice or class name. The
            // grant must predate the acquisition event.
            foreach (var receipt in history.Where(r => r.GrantOccurrenceId is not null))
            {
                if (!additionalGrants.Any(g => g.GrantOccurrenceId == receipt.GrantOccurrenceId &&
                    g.SourceId == receipt.GrantSourceId && g.TargetClassId == receipt.ClassId &&
                    g.TargetOccurrenceId == receipt.OccurrenceId.ToString("D") &&
                    g.GrantedAtClassLevel == receipt.ClassLevel) ||
                    !(earned ?? []).Any(r => r.OccurrenceId == receipt.OccurrenceId &&
                        r.ClassId == receipt.ClassId && r.ClassLevel == receipt.ClassLevel &&
                        r.ExpectedRevision < receipt.ExpectedRevision))
                    return null;
            }
            return JsonSerializer.SerializeToNode(new {
                acquired = active.Select(x => new { acquisitionEventId = x.EventId, classId = x.ClassId,
                    occurrenceId = x.OccurrenceId.ToString("D"), spellId = x.SpellId, opportunityId = x.OpportunityId }),
                consumedOpportunityIds = history.Select(x => x.OpportunityId),
                acceptedEventIds = accepted, openSpellAccess, methodGrants, additionalGrants
            }, Wire)!.AsObject();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException)
        { return null; }
    }

    // This identity is shared with Core's resolved acquisition decision.
    // The Sheet never supplies method enums or infers a method from a class.
    private const string MethodGrantDecision = "casting-method-grant";
    private const string AcquisitionGrantDecision = "spell-acquisition-grants";
    private sealed record ClassGrant(string SourceId, string GrantOccurrenceId,
        string TargetClassId, string TargetOccurrenceId, int GrantedAtClassLevel);

    private IReadOnlyList<ClassGrant>? ReadEarnedGrants(CharacterStateView saved,
        IReadOnlyList<string> accepted, IReadOnlyList<CharacterEarnedClassLevelReceipt> earned, string decisionId)
    {
        if (saved.MutationRevision is not long revision || earned.Count > 16384 ||
            earned.Any(r => r is null || r.ExpectedRevision >= revision ||
                !accepted.Contains(r.EventId, StringComparer.Ordinal)) ||
            earned.Select(r => (r.OccurrenceId, r.ClassLevel)).Distinct().Count() != earned.Count ||
            earned.Select(r => r.EventId).Distinct(StringComparer.Ordinal).Count() != earned.Count ||
            Character["advancements"] is not JsonArray tracks) return null;
        var grants = new List<ClassGrant>();
        foreach (var receipt in earned)
        {
            // Decode/Encode validates both legacy receipts and the new payload.
            // Historical fingerprints are preserved; Core independently
            // revalidates the source against the currently loaded catalog.
            _ = receipt.Encode();
            if (receipt.Decisions is not { } decisions) continue;
            if (decisions.RulesetId != Character["rulesetId"]?.GetValue<string>()) return null;
            if (!AppendGrants(grants, decisions, decisionId, receipt.ClassId,
                receipt.OccurrenceId, receipt.ClassLevel, tracks)) return null;
        }
        return ValidGrants(grants, decisionId) ? grants : null;
    }

    private static bool ValidGrants(IReadOnlyList<ClassGrant> grants, string decisionId) =>
        grants.Count <= (decisionId == MethodGrantDecision ? 128 : 4096) &&
        grants.Select(g => g.GrantOccurrenceId).Distinct(StringComparer.Ordinal).Count() == grants.Count &&
        grants.Select(g => (g.SourceId, g.TargetOccurrenceId,
            decisionId == MethodGrantDecision ? 0 : g.GrantedAtClassLevel)).Distinct().Count() == grants.Count;

    private static bool AppendGrants(List<ClassGrant> grants, CharacterEarnedClassDecisions decisions,
        string decisionId, string classId, Guid occurrence, int level, JsonArray tracks)
    {
        foreach (var decision in decisions.Outcomes.Where(d => d.DecisionId == decisionId))
        {
            if (decisionId == MethodGrantDecision)
            {
                var grant = ReadGrant(decision.Outcome, classId, occurrence, level, tracks);
                if (grant is null) return false;
                grants.Add(grant);
                continue;
            }
            if (decision.Outcome.ValueKind != JsonValueKind.Object ||
                decision.Outcome.EnumerateObject().Count() != 1 ||
                !decision.Outcome.TryGetProperty("grants", out var rows) ||
                rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > 64)
                return false;
            foreach (var row in rows.EnumerateArray())
            {
                var grant = ReadGrant(row, classId, occurrence, level, tracks);
                if (grant is null) return false;
                grants.Add(grant);
            }
        }
        return true;
    }

    private static ClassGrant? ReadGrant(JsonElement outcome, string classId,
        Guid occurrence, int level, JsonArray tracks)
    {
        if (outcome.ValueKind != JsonValueKind.Object ||
            outcome.Deserialize<ClassGrant>(Wire) is not { } grant ||
            outcome.EnumerateObject().Count() != 5 ||
            !Id(grant.SourceId) || !Id(grant.GrantOccurrenceId) || grant.TargetClassId != classId ||
            grant.TargetOccurrenceId != occurrence.ToString("D") || grant.GrantedAtClassLevel != level ||
            !tracks.Any(t => t?["classId"]?.GetValue<string>() == classId &&
                t["occurrenceId"]?.GetValue<string>() == grant.TargetOccurrenceId &&
                t["level"]?.GetValue<int>() >= level)) return null;
        return grant;
    }

    // Detached next state for an independently resolved class decision plan.
    // Never turn a proposed method into an accepted receipt before commit.
    public JsonObject? WithProspectiveClassGrants(JsonObject prior, CharacterEarnedClassDecisions decisions,
        string classId, Guid occurrence, int level)
    {
        try
        {
            if (Character["advancements"] is not JsonArray tracks ||
                decisions.RulesetId != Character["rulesetId"]?.GetValue<string>() ||
                prior["methodGrants"]?.Deserialize<ClassGrant[]>(Wire) is not { } existing ||
                prior["additionalGrants"]?.Deserialize<ClassGrant[]>(Wire) is not { } additional)
                return null;
            var grants = existing.ToList();
            var acquisitionGrants = additional.ToList();
            if (!AppendGrants(grants, decisions, MethodGrantDecision, classId, occurrence, level, tracks) ||
                !AppendGrants(acquisitionGrants, decisions, AcquisitionGrantDecision, classId, occurrence, level, tracks) ||
                !ValidGrants(grants, MethodGrantDecision) || !ValidGrants(acquisitionGrants, AcquisitionGrantDecision))
                return null;
            var next = prior.DeepClone().AsObject();
            next["methodGrants"] = JsonSerializer.SerializeToNode(grants, Wire);
            next["additionalGrants"] = JsonSerializer.SerializeToNode(acquisitionGrants, Wire);
            return next;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException)
        { return null; }
    }

    private static bool Id(string? value) => value is { Length: > 0 and <= 256 } &&
        value == value.Trim() && !value.Any(char.IsControl);
}
