using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeMagicAdvancementTranslatorTests
{
    [Fact]
    public void ResolvedClassDecisionsBindTheSameOccurrenceRevisionAndAtomicBatch()
    {
        var character = Guid.NewGuid();
        var track = Guid.NewGuid();
        var owner = Guid.NewGuid().ToString("D");
        var fingerprint = new string('a', 64);
        var now = DateTimeOffset.UtcNow;
        var build = new CharacterBuildView(character, "ready", false, [], [],
            [new(track, 0, "class", "class.example", null, now, now, 1)], MutationRevision: 7);
        var state = new CharacterStateView(character, false, 8, new(0, 0), [], [], [],
            RulesInputs: [], MutationRevision: 7);
        var review = new CharacterAdvancementPlanView("advance-class", track, "class.example",
            "Example", true, 1, 2, 1, 2, true, 5, "ready", true, [], [], [], [],
            NativeFingerprint: fingerprint, RequiresResolvedDecisions: true);
        var request = new CharacterClassAdvancementRequest(ClassAdvancementEntryId: track, HitDieValue: 5);
        var response = System.Text.Json.JsonSerializer.SerializeToNode(new
        {
            contractVersion = 1, rulesetId = "first-party-001", fingerprint,
            characterId = character, committed = false,
            result = new { status = "resolved", plan = new
            {
                expectedCharacterRevision = 7L, expectedOriginRevision = 4L,
                rulesetId = "first-party-001", fingerprint, classConceptKey = "class.example",
                advancementOccurrenceId = track, proposedOccurrenceId = track, targetLevel = 2,
                decisions = new[] { new { decisionId = "feature-choice", outcome = new { feature = "feature.example" } } }
            } }
        })!;
        CharacterVerifiedIntegerBatch? Translate(JsonNode? evidence) =>
            NativeMagicAdvancementTranslator.Translate(state, build, review, request, track, "earned",
                new(owner, fingerprint, -1, null, evidence));
        Assert.Null(Translate(null));
        var batch = Assert.IsType<CharacterVerifiedIntegerBatch>(Translate(response));
        Assert.Equal(4L, batch.ExpectedOriginRevision);
        Assert.Equal("feature-choice", Assert.Single(batch.Advancement!.Decisions!.Outcomes).DecisionId);
        Assert.Equal("feature.example", Assert.Single(batch.Advancement.Decisions.Outcomes)
            .Outcome.GetProperty("feature").GetString());
        var mismatched = response.DeepClone();
        mismatched["result"]!["plan"]!["proposedOccurrenceId"] = Guid.NewGuid().ToString("D");
        Assert.Null(Translate(mismatched));
        mismatched = response.DeepClone();
        mismatched["result"]!["plan"]!["targetLevel"] = 3;
        Assert.Null(Translate(mismatched));
        mismatched = response.DeepClone();
        mismatched["result"]!["plan"]!["expectedCharacterRevision"] = 6;
        Assert.Null(Translate(mismatched));
        mismatched = response.DeepClone();
        mismatched["result"]!["plan"]!["expectedOriginRevision"] = null;
        Assert.Null(Translate(mismatched));
        mismatched = response.DeepClone();
        mismatched["result"]!["status"] = "choice-required";
        Assert.Null(Translate(mismatched));
        mismatched = response.DeepClone();
        mismatched["characterId"] = Guid.NewGuid().ToString("D");
        Assert.Null(Translate(mismatched));
    }

    [Fact]
    public void FirstEntitlementAndUnchangedCapacityRequireExactReviewedAdvancement()
    {
        var character = Guid.NewGuid();
        var track = Guid.NewGuid();
        var owner = Guid.NewGuid().ToString("D");
        var fingerprint = new string('a', 64);
        var now = DateTimeOffset.UtcNow;
        var build = new CharacterBuildView(character, "ready", false, [], [],
            [new(track, 0, "class", "class.example", null, now, now, 1)], MutationRevision: 7);
        var state = new CharacterStateView(character, false, 8, new(0, 0), [], [], [],
            RulesInputs: [], MutationRevision: 7);
        var review = new CharacterAdvancementPlanView("advance-class", track, "class.example",
            "Example", true, 1, 2, 1, 2, true, 5, "ready", true, [], [], [], []);
        var request = new CharacterClassAdvancementRequest(ClassAdvancementEntryId: track, HitDieValue: 5);
        var plan = JsonNode.Parse("""
            {"status":"resolved","committed":false,"rulesetId":"first-party-001",
             "eventId":"earned","expectedRevision":7,"operation":0,
             "next":{"status":"resolved","profile":0,"effectiveLevel":1,"maximumTier":1,
             "resources":[{"id":"resource.spell-points","maximum":4,"current":4,"recovery":"long-rest"}],
             "highTierMask":0}}
            """)!;
        plan["ownerId"] = owner;
        plan["characterId"] = character.ToString("D");
        plan["fingerprint"] = fingerprint;
        var decision = new NativeMagicAdvancementDecision(owner, fingerprint, 0, plan);
        CharacterVerifiedIntegerBatch? Translate(NativeMagicAdvancementDecision d) =>
            NativeMagicAdvancementTranslator.Translate(state, build, review, request, track, "earned", d);
        var batch = Assert.IsType<CharacterVerifiedIntegerBatch>(Translate(decision));
        Assert.Equal(track, batch.Advancement!.OccurrenceId);
        Assert.Equal(2, batch.Advancement.NextLevel);
        Assert.Null(batch.Advancement.ExpectedOrdinary);
        Assert.Equal(4, batch.OrdinaryCasting!.Next.Points);
        Assert.Null(Translate(decision with { OwnerId = character.ToString("D") }));
        Assert.Null(NativeMagicAdvancementTranslator.Translate(state, build with { MutationRevision = 6 },
            review, request, track, "earned", decision));

        var current = batch.OrdinaryCasting.Next with { Points = 2 };
        state = state with { RulesInputs = [
            new(Guid.NewGuid(), CharacterRulesInputKinds.StringFact,
                CharacterOrdinaryCastingState.Key, null, null, current.Encode(), now, now)] };
        Assert.Null(Translate(decision));
        Assert.Null(Translate(new(owner, fingerprint, -1, null)));
        plan["operation"] = 2;
        plan["next"]!["resources"]![0]!["current"] = 2;
        plan["previous"] = plan["next"]!.DeepClone();
        var unchanged = Assert.IsType<CharacterVerifiedIntegerBatch>(Translate(new(owner, fingerprint, 2, plan)));
        Assert.Null(unchanged.OrdinaryCasting);
        Assert.Equal(current.Encode(), unchanged.Advancement!.ExpectedOrdinary!.Encode());
    }
}
