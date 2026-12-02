using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeCastingTransitionTranslatorTests
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    [Fact]
    public void PreflightAndInitiationDoNotPayAndCompletionRequiresExactEffect()
    {
        var character = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        var identity = new CharacterMagicCastIdentity(character.ToString("D"), "cast", "first-party-001",
            fingerprint, "grant", Guid.NewGuid().ToString("D"), "spell.example", "base",
            0, 1, 0, character.ToString("D"), null, 0);
        var context = new CharacterMagicCastContext(identity, "class.example", "wisdom", 1, 1, new("action", 1, 0));
        var current = new CharacterOrdinaryCastingState("spell-points", 7, 0);
        var now = DateTimeOffset.UtcNow;
        var saved = new CharacterStateView(character, false, 10, new(0, 0), [], [], [],
            RulesInputs: [new(Guid.NewGuid(), CharacterRulesInputKinds.StringFact,
                CharacterOrdinaryCastingState.Key, null, null, current.Encode(), now, now)], MutationRevision: 4);
        var preflight = JsonSerializer.SerializeToNode(new { status = "resolved", committed = false, context }, Wire)!;
        var preview = NativeCastingTransitionTranslator.Translate(saved, fingerprint, new(identity, 4, 0, null), preflight);
        Assert.Equal("preview", preview.Status);
        Assert.Null(preview.Batch);
        var initiated = new CharacterMagicCastEvent(context, CharacterMagicCastState.Initiated, 4, "action", "payment");
        var initiate = preflight.DeepClone();
        initiate["nextEvent"] = JsonSerializer.SerializeToNode(initiated, Wire);
        var start = NativeCastingTransitionTranslator.Translate(saved, fingerprint, new(identity, 4, 1, null), initiate);
        Assert.Equal("resolved", start.Status);
        Assert.Null(start.Batch!.OrdinaryCasting);
        saved = saved with { MutationRevision = 5 };
        var complete = preflight.DeepClone();
        complete["nextEvent"] = JsonSerializer.SerializeToNode(initiated with { State = CharacterMagicCastState.Completed }, Wire);
        complete["completionHandoff"] = JsonSerializer.SerializeToNode(new { context, expectedRevision = 5 }, Wire);
        complete["completionPayment"] = JsonSerializer.SerializeToNode(new OrdinaryCastingPlan("resolved",
            [new("resource.spell-points", 7, 5)]), Wire);
        complete["completionMaterials"] = new JsonArray();
        var input = new VerifiedCastingTransitionInput(identity, 5, 2, initiated);
        Assert.Null(NativeCastingTransitionTranslator.Translate(saved, fingerprint, input, complete).Batch);
        var outcome = new VerifiedLocalCastingOutcome(context, 5, ["effect"], []);
        var translated = NativeCastingTransitionTranslator.Translate(saved, fingerprint, input, complete, outcome);
        Assert.Equal("resolved", translated.Status);
        Assert.Equal(5, translated.Batch!.OrdinaryCasting!.Next.Points);
        Assert.Contains("effect", translated.Batch.EventIds);
        Assert.Null(NativeCastingTransitionTranslator.Translate(saved, fingerprint, input, complete,
            outcome with { ExpectedRevision = 4 }).Batch);
        Assert.Null(NativeCastingTransitionTranslator.Translate(saved, fingerprint, input with {
            PriorEvent = initiated with { State = CharacterMagicCastState.Interrupted, SettlementPending = true }
        }, complete, outcome).Batch);
    }
}
