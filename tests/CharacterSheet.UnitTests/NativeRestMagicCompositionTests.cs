using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeRestMagicCompositionTests
{
    [Fact]
    public void RequiresExactClockAndAllLiveDecisionsWithStableCorrelatedChildIds()
    {
        var character = Guid.NewGuid();
        var id = character.ToString("D");
        var fp = new string('a', 64);
        var saved = new CharacterStateView(character, false, 8, new(0, 0), [], [], [], MutationRevision: 7);
        var occurrence = new CharacterMagicOccurrence("occurrence", "effect.fixture", "class.fixture",
            "source", "creation", id, [id], 1, 1, CharacterMagicEffectPhase.Active, 0, 60,
            [new("concentration", 0, id, "reviewed-policy")], null, null, []);
        var scope = new CharacterMagicLifecycleState("first-party-001", fp, id, 1, 10,
            [occurrence], [], [new("creation", new string('b', 64), null)]);
        var evidence = new VerifiedRestMagicEvidence(1, 10, 70, "clock-policy",
            [new(occurrence.Id, "effect-policy", 0)]);
        var completed = new VerifiedCompletedRestSnapshot("rest-fixture", 7, "first-party-001", fp,
            JsonSerializer.SerializeToElement(new { }), JsonSerializer.SerializeToElement(new { }),
            MagicLifecycle: evidence);
        var commands = NativeRestMagicComposition.Commands(saved, completed, scope)!;
        Assert.Equal(2, commands.Count);
        Assert.Equal(10, commands[0].Tick);
        Assert.Equal("occurrence", commands[0].TargetId);
        Assert.Equal(70, commands[1].Tick);
        Assert.Null(commands[1].TargetId);
        Assert.Equal(2, commands[1].ExpectedRevision);
        Assert.All(commands, c => Assert.Equal("rest-fixture", c.EvidenceId));
        Assert.Equal(commands.Select(c => c.EventId),
            NativeRestMagicComposition.Commands(saved, completed, scope)!.Select(c => c.EventId));
        Assert.Null(NativeRestMagicComposition.Commands(saved, completed with { MagicLifecycle = null }, scope));
        Assert.Null(NativeRestMagicComposition.Commands(saved, completed with {
            MagicLifecycle = evidence with { BeforeClockAdvance = [] } }, scope));
        Assert.Null(NativeRestMagicComposition.Commands(saved, completed with {
            MagicLifecycle = evidence with { StartTick = 9 } }, scope));
        Assert.Null(NativeRestMagicComposition.Commands(saved with { MutationRevision = 8 }, completed, scope));
        Assert.Null(NativeRestMagicComposition.Commands(saved, completed with {
            MagicLifecycle = evidence with { BeforeClockAdvance = [new(occurrence.Id, "effect-policy", 2)] } }, scope));
    }
}
