using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeMagicVoluntaryEndTests
{
    [Fact]
    public void OnlyExactReviewedOwnedConcentrationCanEndAtCurrentScopeTick()
    {
        var character = Guid.NewGuid();
        var actor = Guid.NewGuid().ToString("D");
        var id = character.ToString("D");
        var fp = new string('a', 64);
        var saved = new CharacterStateView(character, false, 8, new(0, 0), [], [], [], MutationRevision: 7);
        var occurrence = new CharacterMagicOccurrence("occurrence", "effect.fixture", "class.fixture",
            "source", "creation", id, [id], 1, 1, CharacterMagicEffectPhase.Active, 0, 60,
            [new("concentration", 0, id, "reviewed-policy")], null, null, []);
        var scope = new CharacterMagicLifecycleState("first-party-001", fp, id, 1, 10,
            [occurrence], [], [new("creation", new string('b', 64), null)]);
        var policies = new HashSet<string> { "reviewed-policy" };
        var intent = new NativeMagicVoluntaryEndIntent(Guid.NewGuid(), occurrence.Id, 7, 1);
        var command = Assert.IsType<VerifiedMagicLifecycleCommand>(
            NativeMagicVoluntaryEnd.Prepare(saved, actor, fp, scope, intent, policies));
        Assert.Equal(VerifiedMagicLifecycleKind.VoluntaryEnd, command.Kind);
        Assert.Equal(10, command.Tick);
        Assert.Equal("concentration", command.MaintenanceId);
        Assert.Equal("reviewed-policy", command.PolicyId);
        Assert.Equal(occurrence.Id, command.TargetId);
        Assert.Equal(NativeMagicVoluntaryEnd.EventId(intent.RequestId), command.EventId);
        Assert.Null(NativeMagicVoluntaryEnd.Prepare(saved, actor, fp, scope, intent with { ExpectedScopeRevision = 0 }, policies));
        Assert.Null(NativeMagicVoluntaryEnd.Prepare(saved with { ReadOnly = true }, actor, fp, scope, intent, policies));
        Assert.Null(NativeMagicVoluntaryEnd.Prepare(saved, actor, fp, scope, intent, new HashSet<string>()));
        Assert.Null(NativeMagicVoluntaryEnd.Prepare(saved, actor, fp, scope with {
            Occurrences = [occurrence with { Phase = CharacterMagicEffectPhase.Terminated, EndReason = "voluntary" }]
        }, intent, policies));
    }
}
