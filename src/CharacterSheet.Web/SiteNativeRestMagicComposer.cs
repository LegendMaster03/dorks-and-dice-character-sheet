using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

/// <summary>Stages real D planner results under the same saved root as a
/// completed rest. Only the trusted server completed-rest snapshot supplies
/// clock/disposition evidence; the browser never binds that contract.</summary>
public sealed class SiteNativeRestMagicComposer(ICharacterStateStore store, SiteNativeMagicPlanClient client,
    IConfiguration configuration) : INativeRestMagicComposer
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<CharacterVerifiedIntegerBatch?> ComposeAsync(CharacterStateView saved,
        VerifiedCompletedRestSnapshot completed, CharacterVerifiedIntegerBatch recovery, CancellationToken token)
    {
        var owner = await client.IdentifyAsync(saved.CharacterId, token);
        if (owner is not { } identity || identity.Fingerprint != completed.Fingerprint ||
            recovery.ExpectedRevision != saved.MutationRevision ||
            recovery.EventIds.FirstOrDefault() != completed.RestEventId || recovery.MagicLifecycle is not null)
            return null;
        var prior = await store.GetMagicLifecycleAsync(saved.CharacterId, token);
        if (prior is null || NativeRestMagicComposition.Commands(saved, completed, prior) is not { } commands)
            return null;
        // Host configuration confirms the producer's policy and clock unit.
        // It does not set a duration or pick a disposition on its behalf.
        var reviewed = configuration.GetSection("CharacterAuthority:ReviewedRestMagicPolicies").GetChildren()
            .Select(x => x.Value).OfType<string>().Take(1000).ToHashSet(StringComparer.Ordinal);
        if (commands.Any(c => !reviewed.Contains(c.PolicyId))) return null;
        var caps = new NativeMagicOwnerCapabilities(identity.OwnerId, identity.Fingerprint, false, false, true);
        var current = prior;
        var steps = new List<VerifiedMagicLifecycleStep>();
        foreach (var command in commands)
        {
            var evidence = new NativeVerifiedMagicEvidence("lifecycle", command.EventId,
                new(Lifecycle: JsonSerializer.SerializeToElement(current, Wire),
                    LifecycleCommand: JsonSerializer.SerializeToElement(command, Wire)));
            var result = await client.PlanAsync(caps, saved, evidence, token);
            if (result is null) return null;
            var step = new VerifiedMagicLifecycleStep(command, result);
            // Validate each result against its exact prior before staging
            // the next. The final translation also validates the whole chain.
            var checkedStep = NativeMagicLifecyclePlanTranslator.Translate(saved, identity.Fingerprint,
                current, current, [step]);
            if (checkedStep.Batch?.MagicLifecycle?.Next is not { } next) return null;
            current = next;
            steps.Add(step);
        }
        var composed = NativeMagicLifecyclePlanTranslator.Translate(saved, identity.Fingerprint,
            prior, prior, steps, recovery);
        return composed.Batch;
    }
}
