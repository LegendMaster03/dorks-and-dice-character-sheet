using CharacterSheet.Application.Characters;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeOrdinaryCastingPlanTranslatorTests
{
    [Fact]
    public void PointAndTierHistoryTranslateTogetherWithoutMutatingSavedState()
    {
        var saved = new CharacterOrdinaryCastingState("spell-points", 30, 0);
        var plan = new OrdinaryCastingPlan("resolved",
            [new("resource.spell-points", 30, 21)], new(0, 1));
        var result = NativeOrdinaryCastingPlanTranslator.Translate(saved, plan);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(saved.Encode(), result.Change!.Expected!.Encode());
        Assert.Equal(21, result.Change.Next.Points);
        Assert.Equal(1, result.Change.Next.HighTierMask);
        Assert.Equal(30, saved.Points);
        Assert.Equal(0, saved.HighTierMask);
        Assert.Null(NativeOrdinaryCastingPlanTranslator.Translate(saved,
            plan with { TierUsage = new(1, 2) }).Change);
        Assert.Null(NativeOrdinaryCastingPlanTranslator.Translate(saved,
            plan with { Mutations = [new("resource.pact-magic", 30, 21)] }).Change);
        Assert.Null(NativeOrdinaryCastingPlanTranslator.Translate(saved,
            new("resolved", [])).Change);
        Assert.Equal(saved.Encode(), CharacterOrdinaryCastingState.Decode(saved.Encode()).Encode());
    }

    [Fact]
    public void VerifiedOperationTranslationRequiresExactIdentityAndSavedState()
    {
        var owner = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        var now = DateTimeOffset.UtcNow;
        var saved = new CharacterStateView(owner, false, 8, new(0, 0), [], [], [],
            RulesInputs: [], MutationRevision: 7);
        var plan = JsonNode.Parse("""
            {"status":"resolved","committed":false,"rulesetId":"first-party-001",
             "eventId":"init","expectedRevision":7,"operation":0,
             "next":{"status":"resolved","profile":0,"effectiveLevel":5,"maximumTier":3,
             "resources":[{"id":"resource.spell-points","maximum":27,"current":27,"recovery":"long-rest"}],
             "highTierMask":0}}
            """)!;
        plan["ownerId"] = owner.ToString("D");
        plan["fingerprint"] = fingerprint;
        var init = Assert.IsType<CharacterVerifiedIntegerBatch>(
            NativeOrdinaryCastingPlanTranslator.TranslateOperation(saved, fingerprint, "init", 0, plan));
        Assert.Null(init.OrdinaryCasting!.Expected);
        Assert.Equal(27, init.OrdinaryCasting.Next.Points);
        Assert.Null(NativeOrdinaryCastingPlanTranslator.TranslateOperation(saved,
            fingerprint, "other", 0, plan));
        var current = init.OrdinaryCasting.Next;
        saved = saved with { RulesInputs = [
            new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.StringFact,
                CharacterOrdinaryCastingState.Key, null, null, current.Encode(), now, now)] };
        Assert.Null(NativeOrdinaryCastingPlanTranslator.TranslateOperation(saved, fingerprint, "init", 0, plan));
        plan["previous"] = plan["next"]!.DeepClone();
        plan["eventId"] = "cast";
        plan["operation"] = 1;
        plan["grantId"] = "source:ordinary-spellcasting";
        plan["next"]!["resources"]![0]!["current"] = 22;
        plan["expenditure"] = JsonNode.Parse("""
            {"status":"resolved","previewOnly":true,
             "mutations":[{"resourceId":"resource.spell-points","expected":27,"next":22}]}
            """);
        var spend = Assert.IsType<CharacterVerifiedIntegerBatch>(
            NativeOrdinaryCastingPlanTranslator.TranslateOperation(saved, fingerprint, "cast", 1, plan));
        Assert.Equal(27, spend.OrdinaryCasting!.Expected!.Points);
        Assert.Equal(22, spend.OrdinaryCasting.Next.Points);
        Assert.Equal("cast", Assert.Single(spend.EventIds));
        plan["previous"]!["resources"]![0]!["current"] = 26;
        Assert.Null(NativeOrdinaryCastingPlanTranslator.TranslateOperation(saved, fingerprint, "cast", 1, plan));
    }

    [Fact]
    public void VerifiedAdvancementUsesExactOwnerAndCoreNextBalancesForBothProfiles()
    {
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid().ToString("D");
        var fingerprint = new string('a', 64);
        var now = DateTimeOffset.UtcNow;
        var current = new CharacterOrdinaryCastingState("spell-points", 7, 0);
        CharacterStateView Saved(CharacterOrdinaryCastingState state) =>
            new(character, false, 10, new(0, 0), [], [], [],
                RulesInputs: [new(Guid.NewGuid(), CharacterRulesInputKinds.StringFact,
                    CharacterOrdinaryCastingState.Key, null, null, state.Encode(), now, now)],
                MutationRevision: 4);
        var plan = JsonNode.Parse("""
            {"status":"resolved","committed":false,"rulesetId":"first-party-001",
             "eventId":"advance","expectedRevision":4,"operation":2,
             "previous":{"status":"resolved","profile":0,"effectiveLevel":2,"maximumTier":1,
                "resources":[{"id":"resource.spell-points","maximum":8,"current":7,"recovery":"long-rest"}],"highTierMask":0},
             "next":{"status":"resolved","profile":0,"effectiveLevel":3,"maximumTier":2,
                "resources":[{"id":"resource.spell-points","maximum":14,"current":13,"recovery":"long-rest"}],"highTierMask":0}}
            """)!;
        plan["ownerId"] = owner;
        plan["characterId"] = character.ToString("D");
        plan["fingerprint"] = fingerprint;
        var result = NativeOrdinaryCastingPlanTranslator.TranslateVerifiedAdvancement(Saved(current),
            owner, fingerprint, "advance", plan);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(13, result.Change!.Next.Points);
        Assert.Equal(7, result.Change.Expected!.Points);
        Assert.Equal("unresolved", NativeOrdinaryCastingPlanTranslator.TranslateVerifiedAdvancement(
            Saved(current), character.ToString("D"), fingerprint, "advance", plan).Status);
        plan["next"]!["resources"]![0]!["current"] = 7;
        var unchanged = NativeOrdinaryCastingPlanTranslator.TranslateVerifiedAdvancement(Saved(current),
            owner, fingerprint, "advance", plan);
        Assert.Equal("resolved", unchanged.Status);
        Assert.Null(unchanged.Change);
        plan["previous"] = JsonNode.Parse("""
            {"status":"resolved","profile":1,"effectiveLevel":2,"maximumTier":1,
             "resources":[{"id":"resource.spell-slot.1","maximum":3,"current":1,"recovery":"long-rest"}]}
            """);
        plan["next"] = JsonNode.Parse("""
            {"status":"resolved","profile":1,"effectiveLevel":3,"maximumTier":2,
             "resources":[{"id":"resource.spell-slot.1","maximum":4,"current":2,"recovery":"long-rest"},
                          {"id":"resource.spell-slot.2","maximum":2,"current":2,"recovery":"long-rest"}]}
            """);
        var slots = new CharacterOrdinaryCastingState("spell-slots", SlotsByTier: [1]);
        var slotResult = NativeOrdinaryCastingPlanTranslator.TranslateVerifiedAdvancement(Saved(slots),
            owner, fingerprint, "advance", plan);
        Assert.Equal("resolved", slotResult.Status);
        Assert.Equal(new[] { 2, 2 }, slotResult.Change!.Next.SlotsByTier);
        Assert.Equal("unresolved", NativeOrdinaryCastingPlanTranslator.TranslateVerifiedAdvancement(
            Saved(current), owner, fingerprint, "advance", plan).Status);
    }

    [Fact]
    public void SlotsPreserveUnchangedTiersAndRefuseMixedProfiles()
    {
        var saved = new CharacterOrdinaryCastingState("spell-slots", SlotsByTier: [3, 1, 0]);
        var result = NativeOrdinaryCastingPlanTranslator.Translate(saved,
            new("resolved", [new("resource.spell-slot.2", 1, 0)]));
        Assert.Equal("resolved", result.Status);
        Assert.Equal(new[] { 3, 0, 0 }, result.Change!.Next.SlotsByTier);
        Assert.Equal(new[] { 3, 1, 0 }, saved.SlotsByTier);
        Assert.Equal("unresolved", NativeOrdinaryCastingPlanTranslator.Translate(saved,
            new("resolved", [new("resource.spell-slot.4", 0, 1)])).Status);
        Assert.Equal("unresolved", NativeOrdinaryCastingPlanTranslator.Translate(saved,
            new("resolved", [], new(0, 1))).Status);
        Assert.Throws<ArgumentException>(() => (saved with { Points = 4 }).Encode());
    }
}
