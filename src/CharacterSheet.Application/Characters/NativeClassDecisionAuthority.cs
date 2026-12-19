using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Server-only input. Primary is the source-qualified ordinary
/// native projection request, not a browser-supplied training total.
/// Resolved outcomes are always read from existing earned class receipts.</summary>
public sealed record NativeClassDecisionContext(Guid CharacterId, long CharacterRevision,
    long OriginRevision, string RulesetId, string Fingerprint, string ClassId,
    Guid? ExistingOccurrenceId, Guid ProposedOccurrenceId, int TargetLevel,
    JsonElement Primary, IReadOnlyDictionary<string, string> Selections,
    string Operation = "advance", NativeBoundResourceAction? ResourceAction = null);

public sealed record NativeBoundResourceAction(string ResourceId, int? Spend, int? Rest);

/// <summary>Exact raw primary request from the ordinary owner-held
/// presentation composition. This is never a public response or saved grant.
/// Incomplete source training is not acquisition-time evidence.</summary>
public sealed record NativeClassDecisionPrimarySnapshot(Guid CharacterId, long CharacterRevision,
    long OriginRevision, string RulesetId, string Fingerprint, JsonElement Primary,
    bool TrainingSourcesComplete, JsonNode? TrainingProjection = null,
    JsonNode? LifeTraining = null, bool AttackInputsComplete = false);

public interface INativeClassDecisionAuthority
{
    Task<JsonNode?> ResolveAsync(NativeClassDecisionContext context, CancellationToken token);
    Task<JsonNode?> PlanGeneralFeatAsync(NativeClassDecisionContext context,
        NativeGeneralFeatSelection? selection, CancellationToken token) => Task.FromResult<JsonNode?>(null);
}

public sealed record NativeGeneralFeatSelection(string EventId, string OpportunityId,
    string FeatId, string? AbilityAllocation = null, string? TrainingAllocation = null);

public sealed record NativeClassDecisionHistory(int ClassLevel,
    IReadOnlyList<CharacterResolvedClassDecision> Decisions);

public static class NativeClassDecisionHistoryReader
{
    public static IReadOnlyList<NativeClassDecisionHistory>? Read(NativeClassDecisionContext context,
        IReadOnlyList<CharacterEarnedClassLevelReceipt> receipts, IReadOnlyList<string> accepted)
    {
        try
        {
            if (context.ProposedOccurrenceId == Guid.Empty || context.CharacterRevision < 0 ||
                context.TargetLevel is < 1 or > 20 || context.Operation is not ("advance" or "project") ||
                context.Operation == "project" && context.ExistingOccurrenceId != context.ProposedOccurrenceId ||
                context.ExistingOccurrenceId is Guid existing && existing != context.ProposedOccurrenceId ||
                context.ExistingOccurrenceId is null && context.TargetLevel != 1 ||
                receipts.Count > 16384 || accepted.Count > 16384 ||
                accepted.Distinct(StringComparer.Ordinal).Count() != accepted.Count ||
                receipts.Any(r => r is null || r.ExpectedRevision >= context.CharacterRevision ||
                    !accepted.Contains(r.EventId, StringComparer.Ordinal)) ||
                receipts.Select(r => (r.OccurrenceId, r.ClassLevel)).Distinct().Count() != receipts.Count ||
                receipts.Select(r => r.EventId).Distinct(StringComparer.Ordinal).Count() != receipts.Count)
                return null;
            var rows = receipts.Where(r => r.OccurrenceId == context.ProposedOccurrenceId)
                .OrderBy(r => r.ClassLevel).ToArray();
            var count = context.TargetLevel - (context.Operation == "advance" ? 1 : 0);
            if (rows.Length != count || !rows.Select(r => r.ClassLevel).SequenceEqual(Enumerable.Range(1, count)))
                return null;
            var history = new List<NativeClassDecisionHistory>();
            foreach (var row in rows)
            {
                _ = row.Encode();
                if (row.ClassId != context.ClassId || row.Decisions is not { } decisions ||
                    decisions.RulesetId != context.RulesetId ||
                    decisions.ExpectedOriginRevision is not long origin || origin < 0 || origin > context.OriginRevision)
                    return null;
                history.Add(new(row.ClassLevel, decisions.Outcomes));
            }
            return history;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException or FormatException)
        { return null; }
    }
}


// The existing advancement form transports opaque choice keys. Earned values
// never enter routine option persistence; only level-one draft proposals do.
public static class NativeClassDecisionPlanning
{
    public const string Prefix = "native-decision.";
    public static IReadOnlyDictionary<string, string> OrdinaryOptions(IReadOnlyDictionary<string, string>? input) =>
        (input ?? new Dictionary<string, string>()).Where(p => !p.Key.StartsWith(Prefix, StringComparison.Ordinal))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);

    public static Dictionary<string, string>? Selections(string classId, IReadOnlyDictionary<string, string>? input)
    {
        var prefix = Prefix + classId + ".";
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in input ?? new Dictionary<string, string>())
        {
            if (!pair.Key.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            if (!pair.Key.StartsWith(prefix, StringComparison.Ordinal) || pair.Key.Length > 160 ||
                pair.Key.Length <= prefix.Length || pair.Key.Any(c => !(char.IsAsciiLetterLower(c) ||
                    char.IsAsciiDigit(c) || c is '.' or '-' or '_' or ':')) ||
                string.IsNullOrWhiteSpace(pair.Value) || pair.Value.Length > 160 ||
                pair.Value != pair.Value.Trim() || pair.Value.Any(char.IsControl)) return null;
            result.Add(pair.Key[prefix.Length..], pair.Value);
        }
        return result;
    }

    public static Dictionary<string, string> CombineDraftSelections(CharacterStateView? draft, string classId,
        IReadOnlyDictionary<string, string> supplied)
    {
        var prefix = Prefix + classId + ".";
        var saved = (draft?.RulesInputs ?? []).Where(x => x.Kind == CharacterRulesInputKinds.Choice &&
            x.Key.StartsWith(prefix, StringComparison.Ordinal) && x.TextValue is not null)
            .ToDictionary(x => x.Key[prefix.Length..], x => x.TextValue!, StringComparer.Ordinal);
        foreach (var p in supplied) saved[p.Key] = p.Value;
        return saved;
    }

    public static CharacterStateView WithOrdinaryOptions(CharacterStateView state,
        IReadOnlyDictionary<string, string> options)
    {
        var inputs = (state.RulesInputs ?? []).Where(row => row.Kind != CharacterRulesInputKinds.Choice ||
            !options.ContainsKey(row.Key)).ToList();
        inputs.AddRange(options.Select(pair => new CharacterRulesInputStateView(Guid.Empty,
            CharacterRulesInputKinds.Choice, pair.Key, null, null, pair.Value, default, default)));
        return state with { RulesInputs = inputs };
    }

    public static bool InitialTrainingReady(NativeClassDecisionPrimarySnapshot primary)
    {
        var projection = primary.TrainingProjection;
        return primary.OriginRevision > 0 && primary.TrainingSourcesComplete &&
            projection?["classSkillChoices"] is JsonArray classes &&
            projection["skillDuplicateChoices"] is JsonArray duplicates &&
            classes.Concat(duplicates).All(choice => choice?["status"]?.GetValue<string>() == "resolved") &&
            projection["issues"] is JsonArray issues &&
            !issues.Any(issue => issue?["code"]?.GetValue<string>() is "hit-point-history-incomplete" or
                "hit-point-input-required" or "class-derived-results-withheld");
    }

    public static Guid ProposedOccurrence(CharacterBuildView build, string classId)
    {
        // Request-local stable identity for review/apply of a new track, not
        // a second persistence key. No class/character may reuse another track.
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            build.CharacterId.ToString("D") + ":" + build.MutationRevision + ":" + classId));
        return new Guid(bytes.AsSpan(0, 16));
    }

    public static IReadOnlyList<RulesCore.RulesCoreCharacterChoiceView> ReadChoices(string classId, JsonArray offered,
        IReadOnlyDictionary<string, string> selected)
    {
        var result = new List<RulesCore.RulesCoreCharacterChoiceView>();
        foreach (var entry in offered)
        {
            if (entry?["key"]?.GetValue<string>() is not { Length: > 0 } key ||
                entry["displayName"]?.GetValue<string>() is not { Length: > 0 } label ||
                entry["options"] is not JsonArray choices)
                throw new RulesCore.RulesCoreGatewayException("Native acquisition choice is invalid.");
            var options = choices.Select(option => new RulesCore.RulesCoreCharacterChoiceOptionView(
                option!["value"]!.GetValue<string>(), option["displayName"]!.GetValue<string>(), null,
                EligibilityStatus: option["status"]!.GetValue<string>())).ToArray();
            var value = selected.GetValueOrDefault(key);
            result.Add(new(Prefix + classId + "." + key, classId, label, "class-decision",
                value is null ? "required" : options.Any(o => o.Value == value && o.EligibilityStatus == "eligible")
                    ? "resolved" : "invalid", options, value, classId, new([], [], [])));
        }
        return result;
    }
}
