using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeCharacterRestPlanTranslatorTests
{
    private static readonly Guid Character = Guid.NewGuid();
    private static readonly Guid Occurrence = Guid.NewGuid();
    private static readonly string Fingerprint = new('a', 64);
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static CharacterStateView Saved() => new(Character, false, 8, new(0, 0), [], [], [],
        RulesInputs:
        [
            new(Guid.NewGuid(), CharacterRulesInputKinds.Resource, CharacterNativeHealthKeys.HitDie(Occurrence), 2, null, null, Now, Now),
            new(Guid.NewGuid(), CharacterRulesInputKinds.Resource, "resource.pact-magic", 0, null, null, Now, Now),
            new(Guid.NewGuid(), CharacterRulesInputKinds.Resource, CharacterNativeHealthKeys.TemporaryHitPoints, 4, null, null, Now, Now),
            new(Guid.NewGuid(), CharacterRulesInputKinds.StringFact, CharacterNativeHealthKeys.TemporaryGrant, null, null, "grant", Now, Now)
        ], MutationRevision: 7);

    private static JsonNode Plan()
    {
        object Health(int hp, int dice, long revision, bool temp) => new
        {
            ownerId = Character.ToString("D"), revision, maximumHitPoints = 30, currentHitPoints = hp,
            temporaryHitPoints = temp ? new { grantId = "grant", remaining = 4 } : null,
            dead = false, stableAtZero = false,
            hitDice = new[] { new { entitlement = new { occurrenceId = Occurrence.ToString("D"),
                sourceId = "class.warlock", faces = 8, maximum = 3 }, remaining = dice } }
        };
        return JsonSerializer.SerializeToNode(new
        {
            contractVersion = 1, rulesetId = "first-party-001", fingerprint = Fingerprint,
            characterId = Character, characterRevision = 7, restEventId = "rest", committed = false,
            supportedScope = "verified-class-health-rest", eventIds = new[] { "rest", "die", "art" },
            previousHealth = Health(8, 2, 7, true),
            previousResources = new[] { new { id = "resource.pact-magic", maximum = 2, current = 0, recovery = "short-or-long-rest" } },
            result = new { status = "resolved", health = Health(18, 1, 8, false),
                resources = new[] { new { status = "resolved", resourceId = "resource.pact-magic", current = 2, maximum = 2 } },
                hitDiceSpent = 1, hitPointsRegained = 10, recoveredFromZero = false }
        })!;
    }

    [Fact]
    public void TranslatesExactHealthAndResourceValuesWithAllEventReceipts()
    {
        var result = NativeCharacterRestPlanTranslator.Translate(Saved(), Fingerprint, "rest", Plan());
        var batch = Assert.IsType<CharacterVerifiedIntegerBatch>(result.Batch);
        Assert.Equal(7L, batch.ExpectedRevision);
        Assert.Equal(3, batch.EventIds.Count);
        Assert.Equal(18, batch.Mutations.Single(x => x.Target == CharacterIntegerStateMutationTarget.CurrentHitPoints).Amount);
        Assert.Equal(2, batch.Mutations.Single(x => x.ResourceKey == "resource.pact-magic").Amount);
        Assert.Equal(1, batch.HealthInputs!.Single(x => x.Key == CharacterNativeHealthKeys.HitDie(Occurrence)).Next!.IntegerValue);
        Assert.Null(batch.HealthInputs!.Single(x => x.Key == CharacterNativeHealthKeys.TemporaryGrant).Next);
    }

    [Fact]
    public void ManagedOrdinaryRecoveryRequiresExactSavedProfileAndJoinsSharedRestBatch()
    {
        var ordinary = new CharacterOrdinaryCastingState("spell-points", 30, 1);
        var saved = Saved();
        saved = saved with { RulesInputs = saved.RulesInputs!.Append(
            new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.StringFact,
                CharacterOrdinaryCastingState.Key, null, null, ordinary.Encode(), Now, Now)).ToArray() };
        var plan = Plan();
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(saved, Fingerprint, "rest", plan).Batch);
        plan["rest"] = 1;
        plan["previousOrdinaryCasting"] = JsonNode.Parse("""
            {"status":"resolved","profile":0,"effectiveLevel":20,"maximumTier":9,
             "resources":[{"id":"resource.spell-points","maximum":133,"current":30,"recovery":"long-rest"}],
             "highTierMask":1}
            """);
        plan["result"]!["ordinaryCasting"] = JsonNode.Parse("""
            {"status":"resolved","mutations":[{"resourceId":"resource.spell-points","expected":30,"next":133}],
             "tierUsage":{"expectedMask":1,"nextMask":0},"previewOnly":true}
            """);
        var batch = Assert.IsType<CharacterVerifiedIntegerBatch>(
            NativeCharacterRestPlanTranslator.Translate(saved, Fingerprint, "rest", plan).Batch);
        Assert.Equal(ordinary.Encode(), batch.OrdinaryCasting!.Expected!.Encode());
        Assert.Equal(133, batch.OrdinaryCasting.Next.Points);
        Assert.Equal(0, batch.OrdinaryCasting.Next.HighTierMask);
        Assert.Contains(batch.Mutations, m => m.ResourceKey == "resource.pact-magic");
        plan["result"]!["ordinaryCasting"]!["tierUsage"] = null;
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(saved, Fingerprint, "rest", plan).Batch);
        plan["rest"] = 0;
        plan["result"]!["ordinaryCasting"]!["mutations"] = new JsonArray();
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(Saved(), Fingerprint, "rest", plan).Batch);
        var shortBatch = Assert.IsType<CharacterVerifiedIntegerBatch>(
            NativeCharacterRestPlanTranslator.Translate(saved, Fingerprint, "rest", plan).Batch);
        Assert.Null(shortBatch.OrdinaryCasting);
        plan["previousOrdinaryCasting"]!["resources"]![0]!["current"] = 29;
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(saved, Fingerprint, "rest", plan).Batch);
    }

    [Fact]
    public void RejectsStaleSnapshotTamperedIdentityAndChangedEntitlement()
    {
        var plan = Plan();
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(Saved() with { MutationRevision = 8 }, Fingerprint, "rest", plan).Batch);
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(Saved() with { CurrentHitPoints = 9 }, Fingerprint, "rest", plan).Batch);
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(Saved(), Fingerprint, "different", plan).Batch);
        plan["result"]!["health"]!["hitDice"]![0]!["entitlement"]!["faces"] = 12;
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(Saved(), Fingerprint, "rest", plan).Batch);
    }

    [Fact]
    public void RejectsUninitializedPoolsAndZeroStateWithoutInventingBalances()
    {
        var saved = Saved();
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(saved with { RulesInputs = [] }, Fingerprint, "rest", Plan()).Batch);
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(saved with { CurrentHitPoints = 0 }, Fingerprint, "rest", Plan()).Batch);
        var plan = Plan();
        plan["result"]!["resources"]![0]!["current"] = 3;
        Assert.Null(NativeCharacterRestPlanTranslator.Translate(saved, Fingerprint, "rest", plan).Batch);
    }
}
