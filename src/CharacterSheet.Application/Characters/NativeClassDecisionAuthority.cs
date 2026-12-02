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
    string Operation = "advance");

/// <summary>Exact raw primary request from the ordinary owner-held
/// presentation composition. This is never a public response or saved grant.
/// Incomplete source training is not acquisition-time evidence.</summary>
public sealed record NativeClassDecisionPrimarySnapshot(Guid CharacterId, long CharacterRevision,
    long OriginRevision, string RulesetId, string Fingerprint, JsonElement Primary,
    bool TrainingSourcesComplete);

public interface INativeClassDecisionAuthority
{
    Task<JsonNode?> ResolveAsync(NativeClassDecisionContext context, CancellationToken token);
}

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
