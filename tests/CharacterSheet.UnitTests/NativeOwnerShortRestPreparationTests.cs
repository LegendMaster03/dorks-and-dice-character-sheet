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

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("invalid", false)]
    public void FirstPartyShortRestUsesOneHpMinimumWithAnExplicitAvailabilityOptOut(string? setting, bool enabled)
    {
        var policy = NativeOwnerShortRestPolicy.FirstParty(setting);
        Assert.Equal(enabled, policy.Enabled);
        Assert.Equal(1, policy.MinimumDieHealing);
        var prepared = NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(), Declaration(), policy);
        if (enabled)
            Assert.Equal(1, prepared.Completed!.Command.GetProperty("policy").GetProperty("minimumDieHealing").GetInt32());
        else
            Assert.Null(prepared.Completed);
    }

    [Fact]
    public void RestIdentifiesAnUnsavedPactBalanceWithoutTreatingZeroAsMissing()
    {
        var state = State();
        var primary = Primary();
        var shortRest = Declaration();
        var longRest = new NativeOwnerLongRestDeclaration(Guid.NewGuid(), 7, true, true);
        Assert.NotNull(NativeOwnerShortRestPreparationBuilder.Prepare(state, primary, shortRest, Policy()).Completed);
        Assert.NotNull(NativeOwnerShortRestPreparationBuilder.PrepareLong(state, primary, longRest).Completed);
        var withoutPact = state with { RulesInputs = state.RulesInputs!
            .Where(input => input.Key != "resource.pact-magic").ToArray() };
        primary.Projection["resources"]!.AsArray()[0]!.AsObject()["current"] = null;
        var blockedShort = NativeOwnerShortRestPreparationBuilder.Prepare(withoutPact, primary, shortRest, Policy());
        var blockedLong = NativeOwnerShortRestPreparationBuilder.PrepareLong(withoutPact, primary, longRest);
        Assert.Null(blockedShort.Completed);
        Assert.Null(blockedLong.Completed);
        Assert.Equal("resource-balance-not-recorded", blockedShort.Reason);
        Assert.Equal("resource.pact-magic", blockedShort.SetupResourceKey);
        Assert.Equal("resource.pact-magic", blockedLong.SetupResourceKey);
        var conflict = NativeOwnerShortRestPreparationBuilder.Prepare(state, primary, shortRest, Policy());
        Assert.Null(conflict.Completed);
        Assert.Null(conflict.SetupResourceKey);
    }

    [Fact]
    public void HitDiceSetupRequiresExplicitCurrentBalancesAndNeverReplacesAnExistingPool()
    {
        var state = State();
        var primary = Primary();
        var declaration = new NativeHitDiceSetupDeclaration(Guid.NewGuid(), 7, [new(Occurrence, 0)]);
        Assert.Empty(NativeHitDiceSetup.Inspect(state, primary));
        Assert.Null(NativeHitDiceSetup.Plan(state, primary, declaration));
        state = state with { RulesInputs = state.RulesInputs!.Where(
            x => x.Key != CharacterNativeHealthKeys.HitDie(Occurrence)).ToArray() };
        var assigned = Assert.Single(NativeHitDiceSetup.Inspect(state, primary));
        Assert.Equal(3, assigned.Maximum);
        Assert.Equal(8, assigned.Faces);
        var batch = Assert.IsType<CharacterVerifiedIntegerBatch>(NativeHitDiceSetup.Plan(state, primary, declaration));
        Assert.Equal(1, batch.ExpectedOriginRevision);
        var change = Assert.Single(batch.HealthInputs!);
        Assert.Null(change.Expected);
        Assert.Equal(0, change.Next!.IntegerValue);
        Assert.Null(NativeHitDiceSetup.Plan(state, primary, declaration with { ExpectedRevision = 6 }));
        Assert.Null(NativeHitDiceSetup.Plan(state, primary, declaration with { Balances = [] }));
        Assert.Null(NativeHitDiceSetup.Plan(state, primary, declaration with { Balances = [new(Occurrence, 4)] }));
        Assert.Null(NativeHitDiceSetup.Plan(state, primary, declaration with { Balances = [new(Guid.NewGuid(), 1)] }));
    }

    [Fact]
    public void LongRestUsesCorePolicyAndAcceptsNoAmountsFromTheOwner()
    {
        var declaration = new NativeOwnerLongRestDeclaration(Guid.NewGuid(), 7, true, true);
        var primary = Primary();
        primary.Projection["values"]!.AsObject().Remove("ability.constitution.modifier");
        var result = NativeOwnerShortRestPreparationBuilder.PrepareLong(State(), primary, declaration);
        var completed = Assert.IsType<VerifiedCompletedRestSnapshot>(result.Completed);
        Assert.Equal(1, completed.Context.GetProperty("rest").GetInt32());
        var policy = completed.Command.GetProperty("policy");
        Assert.Equal(NativeOwnerShortRestPreparationBuilder.LongRestPolicyId, policy.GetProperty("ruleId").GetString());
        Assert.True(policy.GetProperty("restoreFullHitPoints").GetBoolean());
        Assert.Empty(policy.GetProperty("recoverHitDice").EnumerateArray());
        Assert.Empty(completed.Command.GetProperty("hitDieSpends").EnumerateArray());
        Assert.Null(NativeOwnerShortRestPreparationBuilder.PrepareLong(State(), primary,
            declaration with { ExpectedRevision = 6 }).Completed);
        Assert.Null(NativeOwnerShortRestPreparationBuilder.PrepareLong(State(), primary,
            declaration with { CompletedQualifyingRest = false }).Completed);
    }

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
    public void ManagedCastingEvidenceRequiresExactSavedProjectionAndDoesNotIncludeLegacyPoolTwice()
    {
        var state = State();
        var managed = new CharacterOrdinaryCastingState("spell-points", 30, 1);
        state = state with { RulesInputs = state.RulesInputs!.Append(
            new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.StringFact,
                CharacterOrdinaryCastingState.Key, null, null, managed.Encode(), Now, Now)).ToArray() };
        var primary = Primary();
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(
            state, primary, Declaration(), Policy()).Completed);
        primary.Projection["ordinaryCasting"] = JsonNode.Parse("""
            {"status":"resolved","profile":0,"effectiveLevel":20,"maximumTier":9,
             "resources":[{"id":"resource.spell-points","maximum":133,"current":30,"recovery":"long-rest"}],
             "highTierMask":1}
            """);
        primary.Projection["resources"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"resource.spell-slot.1","maximum":4,"current":null,"recovery":"unsupported"}
            """));
        var completed = Assert.IsType<VerifiedCompletedRestSnapshot>(
            NativeOwnerShortRestPreparationBuilder.Prepare(state, primary, Declaration(), Policy()).Completed);
        Assert.Equal(1, completed.Context.GetProperty("ordinaryCasting").GetProperty("highTierMask").GetInt32());
        Assert.Equal(30, completed.Context.GetProperty("ordinaryCasting").GetProperty("resources")[0]
            .GetProperty("current").GetInt32());
        primary.Projection["ordinaryCasting"]!["highTierMask"] = 0;
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(
            state, primary, Declaration(), Policy()).Completed);
    }

    [Fact]
    public void SharedHealthEvidencePreservesExactPriorWithoutRestOrCastingDeclaration()
    {
        var state = State();
        var primary = Primary();
        var verified = Assert.IsType<NativeVerifiedHealthSnapshot>(
            NativeVerifiedHealthSnapshotBuilder.Prepare(state, primary).Snapshot);
        Assert.Equal(8, verified.Health.GetProperty("currentHitPoints").GetInt32());
        Assert.Equal(20, verified.Health.GetProperty("maximumHitPoints").GetInt32());
        Assert.Equal(2, verified.Health.GetProperty("hitDice")[0].GetProperty("remaining").GetInt32());
        Assert.Equal(2, verified.PoolBalances[Occurrence].Remaining);
        Assert.Null(NativeVerifiedHealthSnapshotBuilder.Prepare(state with { MutationRevision = 8 }, primary).Snapshot);
        Assert.Null(NativeVerifiedHealthSnapshotBuilder.Prepare(state with { RulesInputs = [] }, primary).Snapshot);
        Assert.Null(NativeVerifiedHealthSnapshotBuilder.Prepare(state with { CurrentHitPoints = 0 }, primary).Snapshot);
    }

    [Fact]
    public void RefusesUnapprovedPolicyUnconfirmedDeclarationStaleRevisionAndInvalidRolls()
    {
        var d = Declaration();
        Assert.Null(NativeOwnerShortRestPreparationBuilder.Prepare(State(), Primary(),
            d with { ExpectedRevision = Primary().CharacterRevision + 1 }, Policy()).Completed);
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
