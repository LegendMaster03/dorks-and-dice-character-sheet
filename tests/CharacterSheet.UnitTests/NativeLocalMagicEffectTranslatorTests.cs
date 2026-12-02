using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeLocalMagicEffectTranslatorTests
{
    [Fact]
    public void UsesResolvedHealthStateAndRefusesUnownedOrUnsupportedOutcomes()
    {
        var character = Guid.NewGuid();
        string owner = character.ToString("D");
        var identity = new CharacterMagicCastIdentity(owner, "cast", "first-party-001",
            new string('a', 64), "grant", Guid.NewGuid().ToString("D"), "spell.example",
            "base", 0, 1, 0, owner, null, 0);
        var context = new CharacterMagicCastContext(identity, "class.example", "wisdom", 1, 1, new("action", 1, 0));
        var saved = new CharacterStateView(character, false, 10, new(0, 0), [], [], [],
            RulesInputs: [], MutationRevision: 5);
        var before = JsonNode.Parse("""
            {"ownerId":"","revision":5,"maximumHitPoints":15,"currentHitPoints":10,
             "dead":false,"stableAtZero":false,"hitDice":[]}
            """)!;
        before["ownerId"] = owner;
        var next = before.DeepClone();
        next["revision"] = 6;
        next["currentHitPoints"] = 15;
        string eventId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new[] { "cast", owner, "heal" }))));
        var response = JsonNode.Parse("""
            {"status":"resolved","castId":"cast","definitionId":"effect.example","sourceRelease":"srd",
             "sourcePage":1,"persistent":[],"targets":[{"targetId":"","deliveryOutcome":"full",
             "outcomes":[{"targetId":"","componentId":"heal","kind":1,"amount":8,
             "healthCommand":{"eventId":"","expectedRevision":5,"operation":0,"amount":8},
             "healthResult":{"status":"resolved","hitPointsRegained":5,"recoveredFromZero":false}}]}]}
            """)!;
        var target = response["targets"]![0]!;
        target["targetId"] = owner;
        var effect = target["outcomes"]![0]!;
        effect["targetId"] = owner;
        effect["healthCommand"]!["eventId"] = eventId;
        effect["healthResult"]!["state"] = next;
        VerifiedLocalCastingOutcome? Translate() => NativeLocalMagicEffectTranslator.Translate(
            saved, context, "effect.example", "srd", 1, response, before);
        var plan = Assert.IsType<VerifiedLocalCastingOutcome>(Translate());
        Assert.Equal(15, Assert.Single(plan.Mutations).Amount);
        Assert.Equal(10, Assert.Single(plan.Mutations).ExpectedValue);
        Assert.Contains(eventId, plan.EventIds);
        effect["kind"] = 0;
        Assert.Null(Translate());
        effect["kind"] = 1;
        response["persistent"] = new JsonArray(new JsonObject());
        Assert.Null(Translate());
        response["persistent"] = new JsonArray();
        target["targetId"] = Guid.NewGuid().ToString("D");
        Assert.Null(Translate());
    }
}
