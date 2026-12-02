using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

public sealed record NativeMagicRollIntent(string RollTargetId);
public sealed record NativeMagicRollContribution(string Status, int? Addition = null,
    IReadOnlyList<int>? Rolls = null, string? DefinitionId = null, string? OccurrenceId = null,
    string? Reason = null);

/// <summary>Read-only contextual roll contribution from actual saved D/C
/// state. No client payload, contribution, rule approval, dice count, or
/// scope snapshot is accepted. Core supplies the requirement and addition;
/// the host produces the raw random dice as for an ordinary digital roll.</summary>
public sealed class SiteNativeMagicRollService(CharacterStateService states,
    ICharacterStateStore store, SiteNativeMagicPlanClient client)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private sealed record Quote(string OccurrenceId, string DefinitionId, string ComponentId,
        int DiceCount, int Faces, int Flat);

    public async Task<NativeMagicRollContribution> ResolveAsync(Guid characterId,
        NativeMagicRollIntent intent, CancellationToken token)
    {
        NativeMagicRollContribution Fail(string reason) => new("unresolved", Reason: reason);
        if (intent?.RollTargetId is not { Length: > 0 and <= 160 } target ||
            target != target.Trim() || target.Any(char.IsControl))
            return Fail("roll-target-invalid");
        string? property = target.StartsWith("save:", StringComparison.Ordinal) ? "saving-throw" :
            target.StartsWith("ability:", StringComparison.Ordinal) || target.StartsWith("training:", StringComparison.Ordinal) ||
            target == "initiative" ? "ability-check" : null;
        if (property is null) return Fail("roll-target-unsupported");
        try
        {
            var loaded = await states.GetAsync(characterId, token);
            if (loaded.Status != CharacterStateAccessStatus.Ready ||
                loaded.View is not { ReadOnly: false, MutationRevision: >= 0 } saved)
                return Fail("character-unavailable");
            var snapshot = await store.GetMagicLifecycleAsync(characterId, token);
            var scopeId = characterId.ToString("D");
            if (snapshot is not null && snapshot.ScopeId != scopeId)
                return Fail("magic-scope-invalid");
            async Task<bool> Fresh() =>
                (await store.GetAsync(characterId, token))?.MutationRevision == saved.MutationRevision;
            // No signature or configured magic policy is needed for a truly
            // empty local scope. Never substitute zero for an unresolved read.
            if (snapshot is null || !snapshot.Occurrences.Any(o => o.Phase == CharacterMagicEffectPhase.Active &&
                o.RecipientIds.Contains(scopeId, StringComparer.Ordinal)))
                return await Fresh() ? new("resolved", 0, []) : Fail("character-revision-changed");
            snapshot.EncodeStored();
            var identity = await client.IdentifyAsync(characterId, token);
            if (identity is not { } owner || owner.Fingerprint != snapshot.Fingerprint)
                return Fail("ongoing-magic-authority-unavailable");
            var caps = new NativeMagicOwnerCapabilities(owner.OwnerId, owner.Fingerprint, false, false, false);
            var scope = JsonSerializer.SerializeToElement(snapshot, Wire);
            var bindings = JsonSerializer.SerializeToElement(snapshot.PersistentPayloads, Wire);
            var eventId = "magic-roll:" + Guid.NewGuid().ToString("D");
            NativeVerifiedMagicEvidence Evidence(int[]? rolls) => new("modifier", eventId,
                new(Lifecycle: scope, ModifierBindings: bindings,
                    ModifierCommand: JsonSerializer.SerializeToElement(new {
                        eventId, scopeRevision = snapshot.Revision, targetId = scopeId,
                        propertyId = property, rollTargetId = target, rolls
                    }, Wire)));
            var result = await client.PlanAsync(caps, saved, Evidence(null), token);
            if (result is null) return Fail("ongoing-magic-review-or-stacking-unresolved");
            if (result["quote"] is null)
                return result["addition"]?.GetValue<int>() == 0 && await Fresh()
                    ? new("resolved", 0, []) : Fail("magic-roll-quote-invalid");
            var quote = result["quote"]?.Deserialize<Quote>(Wire);
            if (quote is null || quote.DiceCount is < 0 or > 100 || quote.Faces is < 1 or > 1000 ||
                result["addition"] is not null ||
                !snapshot.PersistentPayloads.Any(p => p.OccurrenceId == quote.OccurrenceId &&
                    p.Plan.DefinitionId == quote.DefinitionId && p.Plan.Components.Any(c => c.Id == quote.ComponentId)))
                return Fail("magic-roll-quote-invalid");
            var rolls = Enumerable.Range(0, quote.DiceCount)
                .Select(_ => RandomNumberGenerator.GetInt32(1, quote.Faces + 1)).ToArray();
            var resolved = await client.PlanAsync(caps, saved, Evidence(rolls), token);
            if (resolved?["quote"]?.Deserialize<Quote>(Wire) != quote ||
                resolved["addition"]?.GetValue<int>() is not int addition ||
                addition is < -1_000_000 or > 1_000_000 ||
                resolved["rolls"]?.Deserialize<int[]>(Wire) is not { } actual ||
                !actual.SequenceEqual(rolls) || !await Fresh())
                return Fail("magic-roll-result-unresolved");
            return new("resolved", addition, actual, quote.DefinitionId, quote.OccurrenceId);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException or
            NotSupportedException or RulesCoreGatewayException or FormatException or OverflowException)
        { return Fail("ongoing-magic-roll-unavailable"); }
    }
}
