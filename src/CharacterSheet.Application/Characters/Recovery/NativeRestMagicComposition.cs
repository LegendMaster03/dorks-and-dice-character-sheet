using System.Security.Cryptography;
using System.Text;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Server-only event evidence from a completed rest producer that
/// independently knows the game clock and reviewed rest-effect policies.
/// The owner short-rest declaration does not establish these facts.</summary>
public sealed record VerifiedRestMagicDisposition(string OccurrenceId, string PolicyId, int Disposition);
public sealed record VerifiedRestMagicEvidence(long ScopeRevision, long StartTick, long EndTick,
    string ClockPolicyId, IReadOnlyList<VerifiedRestMagicDisposition> BeforeClockAdvance);

public interface INativeRestMagicComposer
{
    Task<CharacterVerifiedIntegerBatch?> ComposeAsync(CharacterStateView saved,
        VerifiedCompletedRestSnapshot completed, CharacterVerifiedIntegerBatch recovery, CancellationToken token);
}

public static class NativeRestMagicComposition
{
    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    // The explicit first supported order is all independently resolved
    // pre-clock dispositions, followed by the authoritative end tick.
    // Other event orders must use a separately reviewed producer/adapter.
    public static IReadOnlyList<VerifiedMagicLifecycleCommand>? Commands(CharacterStateView saved,
        VerifiedCompletedRestSnapshot completed, CharacterMagicLifecycleState scope)
    {
        var evidence = completed.MagicLifecycle;
        if (evidence is null || saved.ReadOnly || saved.MutationRevision != completed.CharacterRevision ||
            completed.CharacterRevision < 0 || !Id(completed.RestEventId) ||
            scope.ScopeId != saved.CharacterId.ToString("D") || scope.RulesetId != completed.RulesetId ||
            scope.Fingerprint != completed.Fingerprint || scope.Revision != evidence.ScopeRevision ||
            scope.Tick != evidence.StartTick || evidence.EndTick <= evidence.StartTick ||
            !Id(evidence.ClockPolicyId) || evidence.BeforeClockAdvance is not { Count: <= 1000 } decisions ||
            decisions.Any(d => d is null || !Id(d.OccurrenceId) || !Id(d.PolicyId) || d.Disposition is not (0 or 1)) ||
            decisions.Select(d => d.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != decisions.Count ||
            scope.Revision > long.MaxValue - decisions.Count - 2) return null;
        scope.EncodeStored();
        var live = scope.Occurrences.Where(o => o.Phase != CharacterMagicEffectPhase.Terminated)
            .Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        // No silent omission even for an occurrence that would expire during
        // the rest. Preserve and terminate are explicit adjudicated choices.
        if (!live.SetEquals(decisions.Select(d => d.OccurrenceId))) return null;
        var commands = new List<VerifiedMagicLifecycleCommand>();
        var correlation = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(completed.RestEventId)));
        string Child(int index) => "rest-magic:" + correlation + ":" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var decision in decisions)
            commands.Add(new(Child(commands.Count), scope.Revision + commands.Count,
                VerifiedMagicLifecycleKind.Rest, evidence.StartTick, scope.ScopeId, decision.PolicyId,
                TargetId: decision.OccurrenceId, Disposition: decision.Disposition, EvidenceId: completed.RestEventId));
        commands.Add(new(Child(commands.Count), scope.Revision + commands.Count,
            VerifiedMagicLifecycleKind.Rest, evidence.EndTick, scope.ScopeId, evidence.ClockPolicyId,
            Disposition: 0, EvidenceId: completed.RestEventId));
        return commands;
    }
}
