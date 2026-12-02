using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeOwnerShortRestPreparationTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Occurrence = Guid.NewGuid();
    private static readonly string Fingerprint = new('a', 64);
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static CharacterStateView State() => new(Owner, false, 8, new(0, 0), [], [], [],
        RulesInputs: [
            new(Guid.NewGuid(), CharacterRulesInputKinds.Resource, CharacterNativeHealthKeys.HitDie(Occurrence), 2, null, null, Now, Now),
            new(Guid.NewGuid(), CharacterRulesInputKinds.Resource, "resource.pact-magic", 0, null, null, Now, Now)
        ], MutationRevision: 7);
    private static VerifiedNativeRestPrimarySnapshot Primary() => new(Owner, 7, 1, Fingerprint,
        JsonSerializer.SerializeToNode(new
        {
            contractVersion = 1, rulesetId = "first-party-001", fingerprint = Fingerprint,
            status = "partial", values = new Dictionary<string, object>
            {
                ["hit-points.maximum"] = new { status = "resolved", value = 20 },
                ["ability.constitution.modifier"] = new { status = "resolved", value = 2 }
            },
            featureIds = Array.Empty<string>(), requiredChoices = Array.Empty<string>(), issues = Array.Empty<object>(),
            hitDieEntitlements = new { status = "resolved", pools = new[] {
                new { occurrenceId = Occurrence.ToString("D"), sourceId = "class.warlock", faces = 8, maximum = 3 }
            }},
            resources = new[] { new { id = "resource.pact-magic", current = 0, maximum = 2, recovery = "short-or-long-rest" } }
        })!);
    private static NativeOwnerShortRestDeclaration Declaration() =>
        new(Guid.NewGuid(), true, true, true, [new(Occurrence, 5)]);
    private static NativeOwnerShortRestPolicy Policy() => new(true, 0);

    [Fact]
    public void BuildsExactEvidenceWithoutCalculatingOrAcceptingHealingAmounts()
    {
        var declaration = Declaration();
        var result = NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(), declaration, Policy());
        var completed = Assert.IsType<VerifiedCompletedRestSnapshot>(result.Completed);
        Assert.Equal("rest:" + declaration.EventId.ToString("D"), completed.RestEventId);
        Assert.Equal(7L, completed.CharacterRevision);
        Assert.Equal(1L, completed.ExpectedOriginRevision);
        Assert.True(completed.RequireNoInnateSpellLedger);
        Assert.Equal(8, completed.Context.GetProperty("health").GetProperty("currentHitPoints").GetInt32());
        Assert.Equal(5, completed.Command.GetProperty("hitDieSpends")[0].GetProperty("roll").GetInt32());
        Assert.Equal(0, completed.Command.GetProperty("healingContributions").GetArrayLength());
        Assert.Equal(0, completed.Command.GetProperty("policy").GetProperty("minimumDieHealing").GetInt32());
    }

    [Fact]
    public void RefusesUnapprovedPolicyUnconfirmedDeclarationStaleRevisionAndInvalidRolls()
    {
        var d = Declaration();
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(), d, new(false, 0)).Completed);
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(), d, new(true, null)).Completed);
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(), d with { OrdinaryHealingEligible = false }, Policy()).Completed);
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(), d with { NoAdditionalRecoveryEffects = false }, Policy()).Completed);
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State() with { MutationRevision = 8 }, Primary(), d, Policy()).Completed);
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(), d with { HitDice = [new(Occurrence, 9)] }, Policy()).Completed);
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(), d with { HitDice = [new(Occurrence, 1), new(Occurrence, 1), new(Occurrence, 1)] }, Policy()).Completed);
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State() with { RulesInputs = [] }, Primary(), d, Policy()).Completed);
    }
}
