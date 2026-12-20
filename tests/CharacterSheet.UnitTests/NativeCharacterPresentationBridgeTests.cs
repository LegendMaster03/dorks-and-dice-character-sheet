using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.RulesCore;

namespace CharacterSheet.UnitTests;

public sealed class NativeCharacterPresentationBridgeTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-30T00:00:00Z");
    private const string Fingerprint = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public async Task EmptyBuildIsUnconfiguredWithoutAnyCoreRequest()
    {
        var gateway = new FixtureGateway();
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(), null, CancellationToken.None);

        Assert.Equal("unconfigured", result.Status);
        Assert.Null(result.Mechanics);
        Assert.Equal(0, gateway.Calls);
    }

    [Fact]
    public async Task ManualTrainingAndUpbringingAloneReachNativeProjection()
    {
        var gateway = new FixtureGateway { IncludeCompetencyLevelMetadata = true };
        var build = Build();
        var state = new CharacterStateView(build.CharacterId, false, null,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [new(Guid.NewGuid(), CharacterRulesInputKinds.CompetencyRank,
                "competency.alchemy", 3, null, null, Now, Now)]);
        var manual = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state, CancellationToken.None);
        var manualAlchemy = manual.Mechanics!.Competencies!.Entries.Single(x => x.Key == "competency.alchemy");
        Assert.Equal(3, manualAlchemy.EffectiveValue);
        Assert.Equal("Core-defined test name", manualAlchemy.LevelName);
        Assert.Equal(9, manualAlchemy.MaximumLevel);
        Assert.Equal(7, manualAlchemy.MaximumAllocatedRanks);
        Assert.Null(manualAlchemy.Ranks);
        Assert.Equal(3, manualAlchemy.AllocatedRanks);
        using var presented = JsonDocument.Parse(JsonSerializer.Serialize(manualAlchemy,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.False(presented.RootElement.TryGetProperty("ranks", out _));
        Assert.False(presented.RootElement.TryGetProperty("earnedRanks", out _));
        var life = JsonNode.Parse("""
            {"rulesetId":"first-party-001","result":{"resolvedTrainingGrants":[
              {"kind":"skill-training","targetId":"skill.arcana","proficient":true,
               "sourceId":"upbringing.test","occurrenceId":"test","grantPath":"test/arcana"}],
              "unresolvedTrainingTargetIds":["competency.alchemy"],
              "unresolvedAppliedTrainingTargetIds":[]}}
            """)!.AsObject();
        life["fingerprint"] = Fingerprint;
        var upbringing = await NativeCharacterPresentationBridge.ProjectAsync(gateway,
            build with { UpbringingId = "upbringing.test" }, state with { RulesInputs = [] },
            CancellationToken.None, savedLifeTraining: life);
        Assert.True(gateway.LastSkillProficient);
        var alchemy = upbringing.Mechanics!.Competencies!.Entries.Single(x => x.Key == "competency.alchemy");
        Assert.Equal("0", alchemy.FormattedValue);
        Assert.Null(alchemy.TrainingDependency);
        Assert.Contains("life-experiences:training-choices-pending", upbringing.Diagnostics!);
        life["result"]!["unresolvedAppliedTrainingTargetIds"] = new JsonArray(JsonValue.Create("competency.alchemy"));
        var applied = await NativeCharacterPresentationBridge.ProjectAsync(gateway,
            build with { UpbringingId = "upbringing.test" }, state with { RulesInputs = [] },
            CancellationToken.None, savedLifeTraining: life);
        var unresolved = applied.Mechanics!.Competencies!.Entries.Single(x => x.Key == "competency.alchemy");
        Assert.Equal("0 (baseline)", unresolved.FormattedValue);
        Assert.Null(unresolved.LevelName);
        Assert.Null(unresolved.MaximumAllocatedRanks);
        Assert.Null(unresolved.Ranks);
        Assert.Contains("life-experiences:applied-training-unresolved", applied.Diagnostics!);
    }

    [Fact]
    public async Task AmbiguousAbilityIdentityDoesNotDiscardIndependentScoreInputs()
    {
        var gateway = new FixtureGateway();
        var build = Build() with { BaseAbilityScoreInputs = [
            new(Guid.NewGuid(), "strength", 14, Now, Now),
            new(Guid.NewGuid(), "dexterity", 12, Now, Now),
            new(Guid.NewGuid(), "dexterity", 16, Now, Now),
            new(Guid.NewGuid(), "legacy-ability", 18, Now, Now)
        ] };
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None);
        Assert.Equal(14, gateway.LastAbilityScores["strength"]);
        Assert.Single(gateway.LastAbilityScores);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Contains("invalid-input:ability-score-identities", result.Diagnostics!);
    }

    [Fact]
    public async Task CommittedOriginAloneIsNotSilentlyPresentedAsAnEmptyCharacter()
    {
        var gateway = new FixtureGateway();
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(), null, CancellationToken.None, hasCommittedOrigin: true);

        Assert.Equal("partial", result.Status);
        Assert.Null(result.Mechanics);
        Assert.Contains("Origin", result.Message!, StringComparison.Ordinal);
        Assert.Equal(0, gateway.Calls);
    }

    [Fact]
    public async Task CommittedOriginWithholdsUnprojectedSpeciesEffectsButPreservesClassProficiency()
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1)) with
        {
            BaseAbilityScoreInputs = [
                new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)
            ]
        };

        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None, hasCommittedOrigin: true);

        Assert.Equal("partial", result.Status);
        Assert.NotNull(result.Mechanics);
        Assert.Null(result.Mechanics.AbilityValues);
        Assert.Null(result.Mechanics.SavingThrows);
        Assert.Null(result.Mechanics.CombatFundamentals);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        Assert.Contains("Species/Ancestry", result.Message!, StringComparison.Ordinal);
        Assert.Equal(5, gateway.Calls);
    }

    [Fact]
    public async Task VerifiedNativeOriginAddsOnlyBaseMetadataAndCoreCalculatedWalkingSpeed()
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1))
            with { BaseAbilityScoreInputs = [
                new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)
            ] };
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
                new VerifiedOriginIntrinsics("humanoid", "medium", 30),
                CommittedRevision: 1),
            committedOriginRevision: 1);

        Assert.Equal("partial", result.Status);
        Assert.Equal(30, gateway.LastBaseWalkSpeed);
        Assert.Equal(30, Assert.Single(result.Mechanics!.Movement!).EffectiveValue);
        Assert.Contains(result.Mechanics.CharacterMetadata!, value =>
            value.Key == "origin.base-size" &&
            Equals(value.EffectiveValue, "medium"));
        Assert.Contains(result.Mechanics.CharacterMetadata!, value =>
            value.Key == "origin.base-creature-type" &&
            Equals(value.EffectiveValue, "humanoid"));
        Assert.Null(result.Mechanics.AbilityValues);
        Assert.Null(result.Mechanics.SavingThrows);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
    }

    [Fact]
    public async Task OriginMetadataDoesNotRequireUnrelatedClassInputs()
    {
        var gateway = new FixtureGateway();
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(), null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
                new VerifiedOriginIntrinsics("humanoid", "medium", 30),
                CommittedRevision: 1),
            committedOriginRevision: 1);
        Assert.Equal("partial", result.Status);
        Assert.NotNull(result.Mechanics);
        Assert.Equal(30, Assert.Single(result.Mechanics.Movement!).EffectiveValue);
        Assert.Equal(30, gateway.LastBaseWalkSpeed);
        Assert.True(gateway.Calls >= 4,
            "Even without Class input, effective walking speed must come from the Core kernel.");
        Assert.Contains(result.Mechanics.CharacterMetadata!, value =>
            value.Key == "origin.base-walk-speed" && Equals(value.EffectiveValue, 30));
    }

    [Fact]
    public async Task EffectiveWalkingSpeedCanPreserveFractionalFeetFromCore()
    {
        var gateway = new FixtureGateway { ConditionWalkingSpeed = 12.5m };
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(), null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
                new VerifiedOriginIntrinsics("humanoid", "medium", 25),
                CommittedRevision: 1),
            committedOriginRevision: 1);

        Assert.Equal(25, gateway.LastBaseWalkSpeed);
        var movement = Assert.Single(result.Mechanics!.Movement!);
        Assert.Equal("ft", movement.Unit);
        Assert.Equal(12.5m, Assert.IsType<decimal>(movement.EffectiveValue));
        Assert.Contains(result.Mechanics.CharacterMetadata!, value =>
            value.Key == "origin.base-walk-speed" && Equals(value.EffectiveValue, 25));
    }

    [Fact]
    public async Task NativeConditionsCanWithholdEffectiveWalkWithoutHidingVerifiedBaseOrigin()
    {
        var gateway = new FixtureGateway { ConditionMovementUnresolved = true };
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(), null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
                new VerifiedOriginIntrinsics("humanoid", "medium", 30),
                CommittedRevision: 1),
            committedOriginRevision: 1);

        Assert.Equal("partial", result.Status);
        Assert.Equal(30, gateway.LastBaseWalkSpeed);
        Assert.Null(result.Mechanics!.Movement);
        Assert.Contains(result.Mechanics.CharacterMetadata!, value =>
            value.Key == "origin.base-walk-speed" && Equals(value.EffectiveValue, 30));
    }

    [Fact]
    public async Task UncommittedOriginPreviewCannotSupplyMovementToNativeCharacterKernel()
    {
        var gateway = new FixtureGateway();
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(), null, CancellationToken.None,
            hasCommittedOrigin: false,
            originProjection: new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
                new VerifiedOriginIntrinsics("humanoid", "medium", 30)));

        Assert.Equal("unconfigured", result.Status);
        Assert.Null(result.Mechanics);
        Assert.Equal(0, gateway.Calls);
        Assert.Null(gateway.LastBaseWalkSpeed);
    }

    [Fact]
    public async Task UpdatedNativeCatalogDiscardsFormerOriginScalarsButPreservesClassProgression()
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1));
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: new VerifiedOriginProjectionContext("first-party-001",
                new string('b', 64),
                new VerifiedOriginIntrinsics("humanoid", "medium", 30),
                CommittedRevision: 1),
            committedOriginRevision: 1);

        Assert.Equal("partial", result.Status);
        Assert.Null(gateway.LastBaseWalkSpeed);
        Assert.Null(result.Mechanics!.Movement);
        Assert.Null(result.Mechanics.CharacterMetadata);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        Assert.Contains("rules changed", result.Message!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task VerifiedIntrinsicMetadataRetainsGrantSourcesWithoutCreatingActions()
    {
        var gateway = new FixtureGateway();
        var origin = new VerifiedOriginIntrinsics(
            "humanoid", "medium", 30,
            new("grant:type", "species.orc", "/creatureType"),
            new("grant:size", "species.orc", "/size"),
            new("grant:walk", "species.orc", "/walkingSpeedFeet"));
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(), null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: new VerifiedOriginProjectionContext(
                "first-party-001", Fingerprint, origin, CommittedRevision: 1),
            committedOriginRevision: 1);

        Assert.Equal("partial", result.Status);
        var metadata = result.Mechanics!.CharacterMetadata!;
        var size = Assert.Single(metadata, value => value.Key == "origin.base-size");
        var source = Assert.Single(size.SourceAttributions!);
        Assert.Equal("origin-grant:grant:size", source.Key);
        Assert.Equal("species.orc/size", source.Detail);
        Assert.True(source.PresentationRequired);
        Assert.All(metadata, value => Assert.Single(value.SourceAttributions!));
        Assert.Null(result.Mechanics.Actions);
        Assert.Null(result.Mechanics.SpellcastingProfiles);
    }

    [Fact]
    public async Task StaleCommittedOriginRevisionWithholdsScalarsAndPassiveSense()
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1));
        var origin = new VerifiedOriginIntrinsics("humanoid", "medium", 30);
        var vision = new VerifiedOriginLowLightVision(
            "grant:vision", "species.orc", "/traits/0", "dim", "bright");
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: new VerifiedOriginProjectionContext(
                "first-party-001", Fingerprint, origin, vision, CommittedRevision: 1),
            committedOriginRevision: 2);

        Assert.Equal("partial", result.Status);
        Assert.Null(gateway.LastBaseWalkSpeed);
        Assert.Null(result.Mechanics!.Movement);
        Assert.Null(result.Mechanics.CharacterMetadata);
        Assert.Null(result.Mechanics.Senses);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        Assert.Contains("revision", result.Message!, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(1, Fingerprint, true)]
    [InlineData(2, Fingerprint, false)]
    [InlineData(1, "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", false)]
    public async Task OriginTremorsenseKeepsItsOwnActivationAndSurface(int revision, string fingerprint, bool visible)
    {
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            new FixtureGateway(), Build(new CharacterAdvancementEntryView(
                Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1)),
            null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: new VerifiedOriginProjectionContext(
                "first-party-001", fingerprint, new("humanoid", "medium", 25),
                CommittedRevision: 1,
                Tremorsense: [new("grant:tremor", "species.dwarf", "/traits/0",
                    60, "bonus-action", ["stone"], 10)]),
            committedOriginRevision: revision);

        if (!visible) { Assert.Null(result.Mechanics!.Senses); return; }
        var sense = Assert.Single(result.Mechanics!.Senses!);
        Assert.Equal("Tremorsense", sense.Label);
        Assert.Contains("60 ft for 10 min", Assert.IsType<string>(sense.EffectiveValue));
        Assert.Contains("Bonus Action while touching stone", Assert.IsType<string>(sense.EffectiveValue));
        Assert.Equal("species.dwarf/traits/0", Assert.Single(sense.SourceAttributions!).Detail);
    }

    [Theory]
    [InlineData(null, 1)]   // Caller omitted its authoritative revision.
    [InlineData(1, null)]   // Verified context omitted its revision.
    [InlineData(null, null)]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    [InlineData(1, 2)]      // Both positive, but from different commits.
    public async Task UnverifiedOriginRevisionWithholdsAllOriginEffectsAndKeepsClassValues(
        int? committedRevision, int? contextRevision)
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1));
        var verified = new VerifiedOriginProjectionContext(
            "first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("humanoid", "medium", 30),
            new VerifiedOriginLowLightVision(
                "grant:vision", "species.orc", "/traits/0", "dim", "bright"),
            CommittedRevision: contextRevision);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: verified,
            committedOriginRevision: committedRevision);

        Assert.Equal("partial", result.Status);
        Assert.NotNull(result.Mechanics);
        Assert.Null(gateway.LastBaseWalkSpeed);
        Assert.Null(result.Mechanics.CharacterMetadata); // No creature type, size or base speed.
        Assert.Null(result.Mechanics.Movement);          // No stale effective speed.
        Assert.Null(result.Mechanics.Senses);            // No passive-sense entitlement.
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        Assert.Contains("revision", result.Message!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MatchingPositiveOriginRevisionsPreserveNativeScalarsSenseAndClassProficiency()
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1));
        var verified = new VerifiedOriginProjectionContext(
            "first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("humanoid", "medium", 30),
            new VerifiedOriginLowLightVision(
                "grant:vision", "species.orc", "/traits/0", "dim", "bright"),
            CommittedRevision: 7);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None,
            hasCommittedOrigin: true,
            originProjection: verified,
            committedOriginRevision: 7);

        Assert.Equal("partial", result.Status); // Other Origin traits remain unprojected.
        Assert.Equal(30, gateway.LastBaseWalkSpeed);
        Assert.Equal(30, Assert.Single(result.Mechanics!.Movement!).EffectiveValue);
        Assert.Contains(result.Mechanics.CharacterMetadata!, entry =>
            entry.Key == "origin.base-creature-type" &&
            Equals(entry.EffectiveValue, "humanoid"));
        Assert.Contains(result.Mechanics.CharacterMetadata!, entry =>
            entry.Key == "origin.base-size" &&
            Equals(entry.EffectiveValue, "medium"));
        Assert.Contains(result.Mechanics.CharacterMetadata!, entry =>
            entry.Key == "origin.base-walk-speed" &&
            Equals(entry.EffectiveValue, 30));
        Assert.Equal("sense.low-light-vision", Assert.Single(result.Mechanics.Senses!).Key);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
    }

    [Theory]
    [InlineData("class:wizard")]
    [InlineData("feat:alert")]
    public async Task LegacyOrNonclassProgressionIsNotSilentlyConverted(string key)
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0,
            key.StartsWith("feat:", StringComparison.Ordinal) ? "feat" : "class",
            key, null, Now, Now, 1));
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None);

        Assert.Equal("unavailable", result.Status);
        Assert.Null(result.Mechanics);
        Assert.Contains("not yet mapped", result.Message!, StringComparison.Ordinal);
        Assert.Equal(0, gateway.Calls);
    }

    [Fact]
    public async Task VerifiedNativeClassProjectsOnlyResolvedValuesWithoutChangingSavedBuild()
    {
        var gateway = new FixtureGateway();
        var occurrence = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(occurrence) with
        {
            BaseAbilityScoreInputs = [
                new BaseAbilityScoreInputView(
                    Guid.NewGuid(), "strength", 14, Now, Now),
                new BaseAbilityScoreInputView(
                    Guid.NewGuid(), "dexterity", 12, Now, Now)
            ]
        };
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None);

        Assert.Equal("partial", result.Status);
        Assert.NotNull(result.Mechanics);
        var strength = Assert.Single(result.Mechanics.AbilityValues!, value => value.Key == "strength");
        Assert.Equal(14, strength.EffectiveValue);
        Assert.Equal(2, Assert.Single(strength.RelatedValues!).EffectiveValue);
        Assert.Null(result.Mechanics.Defenses); // No invented armor/equipment contributions.
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        Assert.Equal("class.warlock", occurrence.RuleConceptKey);
        Assert.Equal(1, occurrence.Level);
        Assert.Equal(5, gateway.Calls); // Ruleset, Class, Skill, Competency, projection.
        Assert.Equal("class.warlock", gateway.LastAdvancementClassId);
        Assert.Equal(1, gateway.LastAdvancementLevel);
        Assert.Equal("Warlock", result.NativeClassNames!["class.warlock"]);
    }

    [Fact]
    public async Task UnrepresentedFoundationalSelectionWithholdsDependentCalculations()
    {
        var gateway = new FixtureGateway();
        var now = Now;
        var build = Build(new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, now, now, 1)) with
        {
            BaseAbilityScoreInputs = [
                new BaseAbilityScoreInputView(
                    Guid.NewGuid(), "strength", 14, now, now)
            ],
            FoundationalSelections = [
                new FoundationalRuleSelectionView(
                    Guid.NewGuid(), "species", "species.demo", now, now)
            ]
        };
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None);

        Assert.Equal("partial", result.Status);
        Assert.Equal(2, Assert.Single(result.Mechanics!.Training!).EffectiveValue);
        Assert.Null(result.Mechanics.AbilityValues);
        Assert.Null(result.Mechanics.SavingThrows);
    }

    [Fact]
    public async Task UnknownTrainingKeepsUnrelatedNativeCalculations()
    {
        var gateway = new FixtureGateway();
        var entry = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(entry) with {
            BaseAbilityScoreInputs = [
                new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)
            ]
        };
        var state = new CharacterStateView(Guid.NewGuid(), false, null,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [new CharacterRulesInputStateView(
                Guid.NewGuid(), CharacterRulesInputKinds.Training, "skill.unknown",
                null, true, null, Now, Now)]);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, state, CancellationToken.None);
        Assert.Equal("partial", result.Status);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        Assert.Equal("+3 (baseline)", result.Mechanics.Competencies!.Entries.First(e => e.Key == "skill.arcana").FormattedValue);
        Assert.Equal(0, result.Mechanics.Competencies!.Entries.First(e => e.Key == "competency.alchemy").EffectiveValue);
    }

    [Theory]
    [InlineData("resolved")]
    [InlineData("provisional")]
    [InlineData("unsupported")]
    public async Task AbilityImprovementPresentationUsesCoreAllocationEvidence(string allocationState)
    {
        var gateway = new FixtureGateway { AbilityAllocationState = allocationState };
        var entry = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 4);
        var build = Build(entry) with
        {
            BaseAbilityScoreInputs = [
                new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)
            ]
        };
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None);
        Assert.NotNull(result.Mechanics);
        if (allocationState == "unsupported")
        {
            Assert.Null(result.Mechanics.AbilityValues);
            Assert.Contains("unverified-authority:class-ability-allocation", result.Diagnostics!);
        }
        else
        {
            Assert.Equal(14, Assert.Single(result.Mechanics.AbilityValues!).EffectiveValue);
            Assert.DoesNotContain("unverified-authority:class-ability-allocation", result.Diagnostics!);
            if (allocationState == "provisional")
                Assert.Contains("provisional:class-ability-allocation", result.Diagnostics!);
            else
                Assert.DoesNotContain("provisional:class-ability-allocation", result.Diagnostics!);
        }
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
    }

    [Fact]
    public async Task InvalidHitPointHistoryKeepsCurrentHitPointsAndIndependentClassValues()
    {
        var gateway = new FixtureGateway();
        var occurrence = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(occurrence) with
        {
            BaseAbilityScoreInputs = [
                new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)
            ]
        };
        var state = new CharacterStateView(
            Guid.NewGuid(), false, 7, new CharacterDeathSavesView(0, 0), [], [], [],
            HitPointGains: [new CharacterHitPointGainStateView(
                Guid.NewGuid(), occurrence.Id, 0, 5, Now, Now)]);

        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, state, CancellationToken.None);

        Assert.Equal("partial", result.Status);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        var health = Assert.Single(result.Mechanics.HealthTracks!);
        Assert.Equal(7, health.Current);
        Assert.Null(health.Maximum);
    }

    [Fact]
    public async Task NativeChoicesAreForwardedToProjectionAndUnknownChoicesRemainPartial()
    {
        var gateway = new FixtureGateway();
        var occurrence = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(occurrence);
        var state = new CharacterStateView(
            Guid.NewGuid(), false, null, new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "native-option.class.warlock.patron", null, null,
                    "patron.warlock.fiend", Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "native-option.class.warlock.pact", null, null,
                    "pact.warlock.blade", Now, Now)
            ]);

        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, state, CancellationToken.None);
        Assert.Equal("partial", result.Status);
        Assert.Equal(["patron.warlock.fiend", "pact.warlock.blade"],
            gateway.LastSelectedOptions);
        // Valid native choices are evaluated by Rules Core, and must not be
        // mistaken for unknown legacy input that hides independent numeric facts.
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
    }

    [Fact]
    public async Task StartingEquipmentChoiceDoesNotInvalidateNativeClassOptions()
    {
        var gateway = new FixtureGateway();
        var entry = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var state = new CharacterStateView(Guid.NewGuid(), false, null,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "native-option.class.warlock.patron", null, null,
                    "patron.warlock.fiend", Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "starting-equipment." + entry.Id.ToString("D"), null, null,
                    "gold", Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "native-option.class.warlock.pact", null, null,
                    "pact.warlock.blade", Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "another-sheet-choice", null, null, "value", Now, Now)
            ]);
        var selected = NativeCharacterOptionSelections.FromState(state);
        Assert.False(selected.HasUnmappedChoices);
        Assert.Equal(["patron.warlock.fiend", "pact.warlock.blade"], selected.Ids);

        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(entry), state, CancellationToken.None);
        Assert.Equal("partial", result.Status);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        Assert.Equal(selected.Ids, gateway.LastSelectedOptions);
    }

    [Theory]
    [InlineData("native-option", "patron.warlock.fiend")]
    [InlineData("native-option.", "patron.warlock.fiend")]
    [InlineData("native-option.class.warlock.patron", "  ")]
    public void MalformedNativeChoicesRemainUnmapped(string key, string value)
    {
        var state = new CharacterStateView(Guid.NewGuid(), false, null,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [new CharacterRulesInputStateView(
                Guid.NewGuid(), "choice", key, null, null, value, Now, Now)]);
        var selected = NativeCharacterOptionSelections.FromState(state);
        Assert.True(selected.HasUnmappedChoices);
        Assert.Empty(selected.Ids);
    }

    [Fact]
    public async Task MalformedNativeChoicePreservesIndependentCalculationsButNotClassConfiguration()
    {
        var gateway = new FixtureGateway();
        var entry = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(entry) with { BaseAbilityScoreInputs = [new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)] };
        var state = new CharacterStateView(build.CharacterId, false, null,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [new CharacterRulesInputStateView(
                Guid.NewGuid(), "choice", "native-option.", null, null,
                "source:unknown", Now, Now)]);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, state, CancellationToken.None);
        Assert.Equal("partial", result.Status);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal("unavailable", result.Mechanics.NativeClassConfiguration!.Status);
        Assert.Contains("native-option:invalid-saved-choice", result.Diagnostics!);
        // Native class-level proficiency is independent of invalid class options.
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
    }

    [Fact]
    public async Task UnmappedRoutineFactsAndClassSkillDeclarationsDoNotEraseNativePrimaryValues()
    {
        var gateway = new FixtureGateway();
        var entry = new CharacterAdvancementEntryView(Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(entry) with { BaseAbilityScoreInputs = [
            new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)] };
        var state = new CharacterStateView(build.CharacterId, false, 5,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [
                new CharacterRulesInputStateView(Guid.NewGuid(), "stringFact", "table.note", null, null, "Manual reminder", Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), "classSkill", "skill.arcana", null, true, null, Now, Now)]);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state, CancellationToken.None);
        Assert.Equal("partial", result.Status);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(2, Assert.Single(result.Mechanics.Training!).EffectiveValue);
        Assert.Equal(5, Assert.Single(result.Mechanics.HealthTracks!).Current);
        Assert.Equal("+3 (baseline)", result.Mechanics.Competencies!.Entries.First(e => e.Key == "skill.arcana").FormattedValue);
        Assert.Contains("manual-adjudication:unmapped-rules-inputs", result.Diagnostics!);
    }

    [Fact]
    public void DuplicateOrUnmappedNativeRuleChoicesAreNotAcceptedAsValidSelections()
    {
        var state = new CharacterStateView(Guid.NewGuid(), false, null,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "native-option.class.warlock.patron", null, null,
                    "patron.warlock.fiend", Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "native-option.class.warlock.other", null, null,
                    "patron.warlock.fiend", Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), "choice",
                    "legacy.choice", null, null, "source:unmapped", Now, Now)
            ]);
        var selected = NativeCharacterOptionSelections.FromState(state);
        Assert.True(selected.HasUnmappedChoices);
        Assert.Equal(["patron.warlock.fiend"], selected.Ids);
    }

    [Theory]
    [InlineData("short-rest")]
    [InlineData("long-rest")]
    [InlineData("short-or-long-rest")]
    public async Task NativeResourceProjectionKeepsPactSlotsAndSpellSlotsSeparate(string recovery)
    {
        var gateway = new FixtureGateway { IncludeResources = true, PactRecovery = recovery };
        var occurrence = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var state = new CharacterStateView(
            Guid.NewGuid(), false, null, new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [
                new CharacterRulesInputStateView(Guid.NewGuid(),
                    CharacterRulesInputKinds.Resource, "resource.pact-magic",
                    1, null, null, Now, Now)
            ]);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(occurrence), state, CancellationToken.None);
        var profiles = result.Mechanics!.SpellcastingProfiles!;
        var pact = Assert.Single(profiles, profile => profile.Key == "native.pact-magic");
        var pactResource = Assert.Single(pact.Resources!);
        Assert.Equal("resource.pact-magic", pactResource.Key);
        Assert.Equal(1, pactResource.Current);
        Assert.Equal(2, pactResource.Maximum);
        Assert.Equal(recovery, pactResource.RecoveryProcedureKey);
        var slots = Assert.Single(profiles, profile => profile.Key == "native.spell-slots");
        Assert.Equal("resource.spell-slot.1", Assert.Single(slots.Resources!).Key);
        Assert.Null(Assert.Single(slots.Resources!).RecoveryProcedureKey);
        Assert.Equal(1, gateway.LastCurrentResources["resource.pact-magic"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CastingPreviewReplacesLegacyOrdinaryPoolsWithoutMutatingState(bool fail)
    {
        var gateway = new FixtureGateway
        {
            IncludeResources = true, IncludeSpellPreview = true, FailSpellPreview = fail
        };
        var occurrence = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var state = new CharacterStateView(Guid.NewGuid(), false, null,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [
                new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.Choice,
                    "spellcasting.resource-system", null, null, "spell-points", Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.Resource,
                    "resource.pact-magic", 1, null, null, Now, Now)
            ]);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(occurrence), state, CancellationToken.None);
        var profiles = result.Mechanics!.SpellcastingProfiles!;
        Assert.DoesNotContain(profiles, p => p.Key == "native.spell-slots");
        Assert.Equal(1, Assert.Single(Assert.Single(profiles, p =>
            p.Key == "native.pact-magic").Resources!).Current);
        Assert.Equal("spell-points", gateway.LastSpellPreview.GetProperty("ordinaryProfile").GetString());
        Assert.False(gateway.LastSpellPreview.TryGetProperty("highTierMask", out _));
        if (fail)
            Assert.DoesNotContain(profiles, p => p.Key == "native.resource.spell-points");
        else
        {
            var points = Assert.Single(Assert.Single(profiles, p =>
                p.Key == "native.resource.spell-points").Resources!);
            Assert.True(points.ReadOnlyPreview);
            Assert.Equal(27, points.Maximum);
            Assert.Null(points.Current);
            var source = Assert.Single(profiles, p => p.Key == "native.casting-source." + occurrence.Id.ToString("D"));
            Assert.Null(source.SpellConceptKey);
            Assert.Equal("charisma", source.CastingAbility);
            Assert.Contains(source.Metadata!, m => m.Key == "fixed:spell.eldritch-blast" &&
                m.Value.Contains("Component"));
            Assert.Contains(source.Metadata!, m => m.Key == "source-knowledge" && m.Value == "known");
            Assert.Contains(source.Metadata!, m => m.Key == "candidate-count" && m.Value == "1");
            Assert.Contains(source.Metadata!, m => m.Key == "selection:spell.example" && m.Value.Contains("unresolved"));
        }
    }

    [Fact]
    public async Task KnownOriginSkillProficiencyAndLifeFeatureReachOrdinaryProjection()
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(Guid.NewGuid(), 0,
            "class", "class.warlock", null, Now, Now, 1));
        var context = new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("humanoid", "medium", 30),
            CommittedRevision: 1, NumericCoverage: new(true, true, true, true, false, true),
            SkillProficiencies: [new("skill.arcana", "origin-arcana", "species.human", "/traits/0")]);
        var life = JsonSerializer.SerializeToNode(new
        {
            rulesetId = "first-party-001", fingerprint = Fingerprint,
            result = new { resolvedFeatureGrants = new[] { new {
                kind = "manual-feature", sourceId = "background.sage",
                occurrenceId = "sage", grantPath = "sage/researcher",
                authoredEffect = new { name = "Researcher", description = "Find a source of lore." }
            }}}
        })!.AsObject();
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None,
            hasCommittedOrigin: true, originProjection: context, committedOriginRevision: 1,
            savedLifeTraining: life);
        Assert.True(gateway.LastSkillProficient);
        Assert.Contains(result.Mechanics!.Competencies!.Entries.Single(x => x.Key == "skill.arcana")
            .SourceAttributions!, attribution => attribution.Detail!.Contains("Origin Skill proficiency"));
        Assert.Equal("Researcher", Assert.Single(result.Mechanics.Features!).Label);
    }

    [Fact]
    public async Task EstablishedClassFeaturesArePresentedFromNativeGrantDetailsOnly()
    {
        var gateway = new FixtureGateway { IncludeGrantedFeatures = true };
        var build = Build(new CharacterAdvancementEntryView(Guid.NewGuid(), 0,
            "class", "class.warlock", null, Now, Now, 1));
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None);
        var feature = Assert.Single(result.Mechanics!.Features!);
        Assert.Equal("class-feature.warlock.pact-magic", feature.Key);
        Assert.Equal("Pact Magic", feature.Label);
        Assert.Equal("established", feature.State);
        Assert.Equal("class.warlock", feature.SourceConceptKey);
        Assert.Equal(1, feature.AcquisitionLevel);
        Assert.Equal("Native descriptive rules.", Assert.Single(feature.Effects!).Value);
    }

    [Fact]
    public async Task NativeSkillsAndCompetenciesStaySeparateAndUnresolvedValuesStayExplicit()
    {
        var gateway = new FixtureGateway();
        var entry = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(entry);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, null, CancellationToken.None);
        var items = result.Mechanics!.Competencies!.Entries;
        var skill = Assert.Single(items, item => item.PresentationCategory == "skill");
        Assert.Equal("Arcana", skill.Label);
        Assert.Equal(3, skill.EffectiveValue);
        var competency = Assert.Single(items, item => item.PresentationCategory == "competency");
        Assert.Equal("Alchemy", competency.Label);
        Assert.Equal(0, competency.EffectiveValue);
        Assert.Equal("0", competency.FormattedValue);
        Assert.Null(competency.Training);
        Assert.False(skill.SupportsRanks);
        Assert.Null(skill.Ranks);
        Assert.Null(skill.RankInputKey);
        Assert.Null(skill.AllocatedRanks);
        Assert.Null(competency.ActivityCheckModifier);
        Assert.Equal("competency.alchemy", competency.RankInputKey);
    }

    [Fact]
    public async Task CatalogWithoutExactNativeIdentityDoesNotProject()
    {
        var gateway = new FixtureGateway { ReturnClass = false };
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway,
            Build(new CharacterAdvancementEntryView(
                Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1)),
            null, CancellationToken.None);

        Assert.Equal("unavailable", result.Status);
        Assert.Null(result.Mechanics);
        Assert.Equal(2, gateway.Calls);
    }

    private static CharacterBuildView Build(params CharacterAdvancementEntryView[] entries) =>
        new(Guid.NewGuid(), "in-progress", false, [], [], entries);

    [Fact]
    public async Task NativeProjectionPreservesFamiliesAndCompositeChildrenWithUnresolvedTotals()
    {
        var gateway = new FixtureGateway { IncludeHierarchy = true };
        var entry = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, Build(entry), null, CancellationToken.None);
        var collection = result.Mechanics!.Competencies!;
        var alchemy = Assert.Single(collection.Entries, item => item.Key == "competency.alchemy");
        Assert.Equal(new[] { "intelligence" }, alchemy.AssociatedAbilities);
        Assert.Equal(new[] { "Alchemist's Supplies" }, alchemy.AssociatedTools);
        Assert.Null(alchemy.GoverningAbility);
        Assert.Null(alchemy.ActivityCheckAbility);
        Assert.Null(alchemy.ActivityCheckModifier);
        var family = Assert.Single(collection.Entries, item => item.Key == "skill.perform");
        Assert.True(family.IsFamily);
        Assert.Equal("skill", family.PresentationCategory);
        Assert.Equal(new[] { "skill.perform-act" }, family.ChildCompetencyKeys);
        Assert.Null(family.RankInputKey);
        Assert.Null(family.Ranks);
        var member = Assert.Single(collection.Entries, item => item.Key == "skill.perform-act");
        Assert.Equal(family.Key, member.Family);
        Assert.False(member.SupportsRanks);
        Assert.Null(member.Ranks);
        Assert.Null(member.RankInputKey);
        Assert.Null(member.AllocatedRanks);
        Assert.Equal("Unresolved", member.FormattedValue);
        var relationship = Assert.Single(collection.Relationships!);
        Assert.Equal("skill.perception", relationship.ParentKey);
        Assert.Equal(new[] { "skill.listen", "skill.spot" }, relationship.ComponentKeys);
        Assert.Equal("arithmetic-mean", relationship.Composition);
        var composite = Assert.Single(collection.Entries, item => item.Key == "skill.perception");
        Assert.False(composite.SupportsRanks);
        Assert.Null(composite.RankInputKey);
        Assert.Null(composite.Ranks);
        Assert.Null(composite.AllocatedRanks);
        using var serialized = JsonDocument.Parse(JsonSerializer.Serialize(composite,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.False(serialized.RootElement.TryGetProperty("ranks", out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeWetRequiresPerValueSupportBeforePublishingNumbers(bool isolated)
    {
        var gateway = new FixtureGateway { IncludeConditionValueIsolation = isolated };
        var occurrence = new CharacterAdvancementEntryView(
            Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 2);
        var build = Build(occurrence) with { BaseAbilityScoreInputs = [
            new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)] };
        var state = new CharacterStateView(build.CharacterId, false, 15,
            new CharacterDeathSavesView(0, 0), [], [], [new CharacterConditionOccurrenceView(
                Guid.NewGuid(), "condition.wet", null, null, null, null, null, null, Now, Now)]);
        var result = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, build, state, CancellationToken.None);
        Assert.Equal(new[] { "condition.wet" }, gateway.LastConditionIds);
        if (isolated) Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        else Assert.Null(result.Mechanics!.AbilityValues);
        Assert.Equal(15, Assert.Single(result.Mechanics.HealthTracks!).Current);
        Assert.Equal("partial", result.Status);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    public async Task ManualOccurrencesPreserveIndependentNativeValues(bool equipped, bool attuned, bool condition)
    {
        var gateway = new FixtureGateway();
        var entry = new CharacterAdvancementEntryView(Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(entry) with { BaseAbilityScoreInputs = [
            new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)] };
        var state = new CharacterStateView(build.CharacterId, false, 5,
            new CharacterDeathSavesView(0, 0),
            [new CharacterInventoryItemOccurrenceView(Guid.NewGuid(), null, Now,
                IsEquipped: equipped, IsAttuned: attuned, CustomName: "Manual item")], [],
            condition ? [new CharacterConditionOccurrenceView(Guid.NewGuid(), null, "Reminder",
                null, null, null, null, null, Now, Now)] : [],
            HitPointGains: [new CharacterHitPointGainStateView(Guid.NewGuid(), entry.Id, 1, 8, Now, Now)]);
        var origin = new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("humanoid", "medium", 30), CommittedRevision: 1,
            NumericCoverage: new(true, true, true, true, true, true));
        var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, true, origin, 1);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(10, Assert.Single(result.Mechanics.HealthTracks!).Maximum);
        Assert.Equal(30, Assert.Single(result.Mechanics.Movement!).EffectiveValue);
        Assert.Empty(gateway.LastConditionIds);
        Assert.Contains(condition ? "manual-adjudication:conditions" : "manual-adjudication:equipment",
            result.Diagnostics!);
    }

    [Theory]
    [InlineData("class.warlock", 1, 8, true)]
    [InlineData("class.warlock", 5, 8, true)]
    [InlineData("class.rogue", 1, 9, false)]
    public async Task VerifiedOriginCoverageAndExactHitDieHistoryAreIndependent(
        string classId, int level, int die, bool valid)
    {
        var gateway = new FixtureGateway();
        var entry = new CharacterAdvancementEntryView(Guid.NewGuid(), 0, "class", classId, null, Now, Now, level);
        var build = Build(entry) with { BaseAbilityScoreInputs = [
            new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)] };
        var state = new CharacterStateView(build.CharacterId, false, 5,
            new CharacterDeathSavesView(0, 0), [], [], [],
            HitPointGains: Enumerable.Range(1, level).Select(n =>
                new CharacterHitPointGainStateView(Guid.NewGuid(), entry.Id, n, die, Now, Now)).ToArray());
        var origin = new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("humanoid", "medium", 30), CommittedRevision: 1,
            NumericCoverage: new(true, true, true, true, true, true));
        var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, true, origin, 1);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(valid, gateway.SentHitPointGains);
        Assert.Equal(5, Assert.Single(result.Mechanics.HealthTracks!).Current);
        if (valid) Assert.Equal(10, Assert.Single(result.Mechanics.HealthTracks!).Maximum);
        else Assert.Null(Assert.Single(result.Mechanics.HealthTracks!).Maximum);
        Assert.True(gateway.SentDefenses);
        Assert.All(result.Mechanics.Defenses!.Values, value => Assert.DoesNotContain(" (baseline)", value.Label));
        Assert.Equal("+3 (baseline)", result.Mechanics.Competencies!.Entries.First(e => e.Key == "skill.arcana").FormattedValue);
    }

    [Fact]
    public async Task LinkedEquipmentAndManualDefenseInputsDoNotWithholdPrimaryValues()
    {
        var gateway = new FixtureGateway();
        var entry = new CharacterAdvancementEntryView(Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(entry) with { BaseAbilityScoreInputs = [
            new BaseAbilityScoreInputView(Guid.NewGuid(), "strength", 14, Now, Now)] };
        var state = new CharacterStateView(build.CharacterId, false, 5,
            new CharacterDeathSavesView(0, 0),
            [new CharacterInventoryItemOccurrenceView(Guid.NewGuid(), "item.unpublished", Now,
                IsEquipped: true)], [], [],
            RulesInputs: [
                new CharacterRulesInputStateView(Guid.NewGuid(), "integerFact", "native-defense.armor", 4, null, null, Now, Now),
                new CharacterRulesInputStateView(Guid.NewGuid(), "booleanFact", "inspiration", null, true, null, Now, Now)]);
        var origin = new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("humanoid", "medium", 30), CommittedRevision: 1,
            NumericCoverage: new(true, true, true, true, true, true));
        var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, true, origin, 1);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(30, Assert.Single(result.Mechanics.Movement!).EffectiveValue);
        Assert.Equal(4, gateway.LastDefenseContributions!["armor"]);
        Assert.Equal(0, gateway.LastDefenseContributions["size"]);
        Assert.False(gateway.LastDefenseContributions.ContainsKey("dexterity"));
        Assert.Contains("manual-adjudication:equipment", result.Diagnostics!);
        Assert.DoesNotContain("baseline:defenses", result.Diagnostics!);
        Assert.All(result.Mechanics.Defenses!.Values, value => Assert.DoesNotContain(" (baseline)", value.Label));
    }

    [Fact]
    public async Task VerifiedTrainingAndDefensesAreBoundToExactSnapshots()
    {
        var gateway = new FixtureGateway();
        var build = Build(new CharacterAdvancementEntryView(Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1));
        var state = new CharacterStateView(build.CharacterId, false, null, new CharacterDeathSavesView(0, 0), [], [], []);
        var origin = new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("humanoid", "medium", 30), CommittedRevision: 1,
            NumericCoverage: new(true, true, true, true, true, true));
        var inputs = new VerifiedPrimaryProjectionInputs(build, state, "first-party-001", Fingerprint, 1,
            new Dictionary<string, VerifiedPrimaryTrainingInput> { ["skill.arcana"] = new(1, true) },
            new Dictionary<string, VerifiedPrimaryTrainingInput>(),
            new Dictionary<string, int> { ["dexterity"] = 2, ["size"] = 0 });
        var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, true, origin, 1, verifiedInputs: inputs);
        Assert.True(gateway.SentDefenses);
        Assert.Equal(4, result.Mechanics!.Defenses!.Values.Count);
        Assert.DoesNotContain(result.Mechanics.Defenses.Values, value => value.Key == "ac.base");
        gateway.ProjectedBaseAc = 11;
        var withBase = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, true, origin, 1, verifiedInputs: inputs);
        Assert.Equal(5, withBase.Mechanics!.Defenses!.Values.Count);
        Assert.Equal(11, Assert.Single(withBase.Mechanics.Defenses.Values, value => value.Key == "ac.base").EffectiveValue);
        Assert.Equal(3, result.Mechanics.Competencies!.Entries.First(e => e.Key == "skill.arcana").EffectiveValue);
        var stale = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, true, origin, 1, verifiedInputs: inputs with { Fingerprint = new string('b', 64) });
        // Stale verified map is discarded; the ordinary neutral-size calculation is independent.
        Assert.True(gateway.SentDefenses);
        Assert.Equal(0, gateway.LastDefenseContributions!["size"]);
        Assert.False(gateway.LastDefenseContributions.ContainsKey("dexterity"));
        Assert.All(stale.Mechanics!.Defenses!.Values, value => Assert.DoesNotContain(" (baseline)", value.Label));
        Assert.Equal("+3 (baseline)", stale.Mechanics.Competencies!.Entries.First(e => e.Key == "skill.arcana").FormattedValue);
    }

    [Fact]
    public async Task OrdinaryTrainingUsesIndependentSavedSourceWithoutWholeCharacterAuthority()
    {
        var gateway = new FixtureGateway { TrainingOutcome = "rejected" };
        var entry = new CharacterAdvancementEntryView(Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1);
        var build = Build(entry) with
        {
            BaseAbilityScoreInputs = [new(Guid.NewGuid(), "strength", 14, Now, Now)],
            UpbringingId = "upbringing.street-raised",
            FoundationalSelections = [new(Guid.NewGuid(), "background", "background.sage", Now, Now)],
            MutationRevision = 12
        };
        var state = new CharacterStateView(build.CharacterId, false, 5,
            new CharacterDeathSavesView(0, 0), [], [], [], MutationRevision: 12);
        var origin = new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("humanoid", "medium", 30), CommittedRevision: 1,
            NumericCoverage: new(true, true, true, true, true, true));
        var life = JsonNode.Parse("""
            {"rulesetId":"first-party-001","result":{"resolvedTrainingGrants":[
              {"kind":"skill-training","targetId":"skill.arcana","proficient":true,
               "sourceId":"background.sage","occurrenceId":"sage","grantPath":"sage/arcana"}],
              "unresolvedTrainingTargetIds":[]}}
            """)!.AsObject();
        life["fingerprint"] = Fingerprint;
        var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, true, origin, 1, savedLifeTraining: life);
        Assert.Equal(0, gateway.TrainingCalls);
        Assert.True(gateway.LastSkillProficient);
        Assert.Equal(14, Assert.Single(result.Mechanics!.AbilityValues!).EffectiveValue);
        Assert.Equal(5, Assert.Single(result.Mechanics.HealthTracks!).Current);
        var cooking = result.Mechanics.Competencies!.Entries.Single(x => x.Key == "competency.alchemy");
        Assert.Equal("0", cooking.FormattedValue);
        Assert.Null(cooking.TrainingDependency);
    }


    [Fact]
    public async Task OrdinaryCompetencyProjectionSendsRawGrantOccurrencesAndAllocatedRanksSeparately()
    {
        var gateway = new FixtureGateway { IncludeCompetencyComposition = true };
        var build = Build(new CharacterAdvancementEntryView(Guid.NewGuid(), 0, "class",
            "class.warlock", null, Now, Now, 1)) with
        {
            UpbringingId = "upbringing.street-raised",
            FoundationalSelections = [new(Guid.NewGuid(), "background", "background.sage", Now, Now)]
        };
        var state = new CharacterStateView(build.CharacterId, false, null,
            new CharacterDeathSavesView(0, 0), [], [], [],
            RulesInputs: [new(Guid.NewGuid(), "competencyRank", "competency.alchemy", 2, null, null, Now, Now)]);
        var life = JsonNode.Parse("""
            {"rulesetId":"first-party-001","result":{"resolvedTrainingGrants":[
              {"kind":"competency-training","targetId":"competency.alchemy","proficient":true,
               "ranks":1,"sourceId":"background.sage","occurrenceId":"sage","grantPath":"sage/alchemy"},
              {"kind":"competency-training","targetId":"competency.alchemy","proficient":true,
               "ranks":0,"sourceId":"upbringing.street-raised","occurrenceId":"street","grantPath":"street/alchemy"}],
              "resolvedCompetencyTraining":{"status":"resolved","training":{"competency.alchemy":{"ranks":2,"proficient":true}}},
              "unresolvedTrainingTargetIds":[]}}
            """)!.AsObject();
        life["fingerprint"] = Fingerprint;
        var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, savedLifeTraining: life);
        Assert.Equal(2, gateway.LastCompetencyAllocatedRanks);
        Assert.False(gateway.LastCompetencyAllocatedProficiency);
        var grants = gateway.LastCompetencyGrants.EnumerateArray().ToArray();
        Assert.Equal(2, grants.Length);
        Assert.Equal(2, grants.Select(grant => grant.GetProperty("occurrenceId").GetString()).Distinct().Count());
        Assert.Equal(1, grants.Sum(grant => grant.GetProperty("ranks").GetInt32()));
        Assert.All(grants, grant => Assert.True(grant.GetProperty("proficient").GetBoolean()));
        Assert.Equal(0, gateway.TrainingCalls);
    }

    [Fact]
    public async Task OrdinaryProjectionSendsDistinctNativeOriginModifiersWithoutChangingAllocatedRanks()
    {
        var gateway = new FixtureGateway { IncludeHierarchy = true, IncludeSkillModifierComposition = true };
        var build = Build(new CharacterAdvancementEntryView(Guid.NewGuid(), 0, "class", "class.warlock", null, Now, Now, 1));
        var state = new CharacterStateView(build.CharacterId, false, null, new CharacterDeathSavesView(0, 0), [], [], []);
        var origin = new VerifiedOriginProjectionContext("first-party-001", Fingerprint,
            new VerifiedOriginIntrinsics("fey", "medium", 30), CommittedRevision: 1,
            NumericCoverage: new(true, true, true, true, true, true),
            SkillModifiers: [new("skill.listen", 2, "grant:keen", "species.elf", "/traits/1"),
                new("skill.spot", 2, "grant:keen", "species.elf", "/traits/1")]);
        await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            CancellationToken.None, true, origin, 1);
        var grants = gateway.LastSkillModifiers.EnumerateArray().ToArray();
        Assert.Equal(2, grants.Length);
        Assert.Equal(2, grants.Select(grant => grant.GetProperty("occurrenceId").GetString()).Distinct().Count());
        Assert.All(grants, grant => Assert.Equal(2, grant.GetProperty("amount").GetInt32()));
        Assert.Equal(0, gateway.TrainingCalls);
    }

    private sealed class FixtureGateway : INativeRulesCoreGateway
    {
        public bool IncludeSkillModifierComposition { get; init; }
        public JsonElement LastSkillModifiers { get; private set; }
        public bool IncludeCompetencyComposition { get; init; }
        public bool IncludeCompetencyLevelMetadata { get; init; }
        public int LastCompetencyAllocatedRanks { get; private set; }
        public bool LastCompetencyAllocatedProficiency { get; private set; }
        public JsonElement LastCompetencyGrants { get; private set; }
        public bool IncludeGrantedFeatures { get; init; }
        public string? AbilityAllocationState { get; init; }
        public bool IncludeConditionValueIsolation { get; init; } = true;
        public int Calls { get; private set; }
        public bool ReturnClass { get; init; } = true;
        public bool IncludeResources { get; init; }
        public bool IncludeSpellPreview { get; init; }
        public bool FailSpellPreview { get; init; }
        public JsonElement LastSpellPreview { get; private set; }

        public Task<JsonNode> PreviewNativeSpellcastingAsync(JsonElement request, CancellationToken token)
        {
            LastSpellPreview = request;
            if (FailSpellPreview)
                return Task.FromException<JsonNode>(new RulesCoreGatewayException("Preview unavailable."));
            var occurrence = request.GetProperty("character").GetProperty("advancements")[0]
                .GetProperty("occurrenceId").GetString();
            // Synthetic combined resource response for testing presentation
            // only. It does not make Warlock an ordinary caster.
            return Task.FromResult<JsonNode>(JsonSerializer.SerializeToNode(new
            {
                contractVersion = 1, rulesetId = "first-party-001", fingerprint = Fingerprint,
                committed = false, effectiveMechanicsReady = false,
                result = new
                {
                    previewOnly = true,
                    ordinary = new
                    {
                        status = "unresolved", reason = "ordinary-resource-state-incomplete",
                        ordinary = new { resources = new[] {
                            new { id = "resource.spell-points", maximum = 27,
                                current = (int?)null, recovery = "long-rest" }
                        }}
                    },
                    access = new
                    {
                        classProfiles = new[] { new { classId = "class.warlock", occurrenceId = occurrence,
                            castingAbility = "charisma", maximumOrdinaryAccessLevel = 1,
                            ordinarySpellsKnown = 2, repertoireStatus = "host-repertoire-unresolved" }},
                        fixedClassSpells = new[] { new { occurrenceId = occurrence,
                            spellId = "spell.eldritch-blast", status = "eligible",
                            compatibleMethods = new[] { 0 }, facts = new { level = 0 } }},
                        classRepertoires = new[] { new { classId = "class.warlock", occurrenceId = occurrence,
                            status = "unresolved", knowledgePolicy = "known", maximumAccessLevel = 1,
                            cantripLimit = 2, leveledSpellLimit = 2,
                            eligibleCandidates = new[] { new { spellId = "spell.example" } },
                            grantedSpells = Array.Empty<object>(),
                            recordedSelections = new[] { new { spellId = "spell.example", status = "unresolved",
                                reason = "selection-unverified" } } } }
                    }
                }
            })!);
        }
        public string PactRecovery { get; init; } = "short-or-long-rest";
        public bool IncludeHierarchy { get; init; }
        public Dictionary<string, int> LastCurrentResources { get; private set; } = [];
        public string? LastAdvancementClassId { get; private set; }
        public int? LastAdvancementLevel { get; private set; }
        public string[] LastSelectedOptions { get; private set; } = [];
        public string[] LastConditionIds { get; private set; } = [];
        public int? LastBaseWalkSpeed { get; private set; }
        public bool ConditionMovementUnresolved { get; init; }
        public decimal? ConditionWalkingSpeed { get; init; }
        public bool SentHitPointGains { get; private set; }
        public bool SentDefenses { get; private set; }
        public int? ProjectedBaseAc { get; set; }
        public Dictionary<string, int>? LastDefenseContributions { get; private set; }
        public string? TrainingOutcome { get; init; }
        public Guid TrainingOccurrence { get; set; }
        public int TrainingCalls { get; private set; }
        public Dictionary<string, int> LastAbilityScores { get; private set; } = [];
        public int LastSkillRanks { get; private set; }
        public bool LastSkillProficient { get; private set; }

        public Task<JsonNode> GetNativeRulesetAsync(CancellationToken token)
        {
            Calls++;
            return Task.FromResult<JsonNode>(JsonNode.Parse(JsonSerializer.Serialize(new {
                contractVersion = 1, rulesetId = "first-party-001", fingerprint = Fingerprint,
                capabilities = new { characterProjection = true, conditionValueIsolation = IncludeConditionValueIsolation,
                    nativeCompetencySourceComposition = IncludeCompetencyComposition,
                    nativeSkillModifierComposition = IncludeSkillModifierComposition,
                    spellcastingPreview = IncludeSpellPreview ? "read-only-source-scoped-subset" : null }
            }))!);
        }

        public Task<JsonNode> SearchNativeOptionsAsync(string fingerprint, string category,
            string? query, int limit, int offset, CancellationToken token)
        {
            Calls++;
            Assert.Equal(Fingerprint, fingerprint);
            var options = category switch {
                "class" => ReturnClass
                    ? new[] { new { id = query, name = "Warlock", kind = "class", hitDieFaces = 8 } }
                    : [],
                "skill" => new[] { new { id = "skill.arcana", name = "Arcana", kind = "skill", hitDieFaces = 0 } },
                "competency" => new[] { new { id = "competency.alchemy", name = "Alchemy", kind = "competency", hitDieFaces = 0 } },
                _ => throw new InvalidOperationException("Unexpected native catalog category.")
            };
            var page = JsonNode.Parse(JsonSerializer.Serialize(new {
                rulesetId = "first-party-001", fingerprint = Fingerprint, options
            }))!;
            if (IncludeHierarchy && category == "skill")
                foreach (var (id, name) in new[] {
                    ("skill.perform-act", "Perform (Act)"), ("skill.perception", "Perception"),
                    ("skill.listen", "Listen"), ("skill.spot", "Spot") })
                    page["options"]!.AsArray().Add(new JsonObject {
                        ["id"] = id, ["name"] = name, ["kind"] = "skill" });
            return Task.FromResult(page);
        }

        public Task<JsonNode> ProjectNativeCharacterAsync(JsonElement request,
            CancellationToken token)
        {
            Calls++;
            LastAbilityScores = request.GetProperty("abilityScores").Deserialize<Dictionary<string, int>>()!;
            LastConditionIds = request.GetProperty("conditionIds").EnumerateArray()
                .Select(value => value.GetString()!).ToArray();
            LastBaseWalkSpeed = request.TryGetProperty("baseWalkSpeed", out var speed) &&
                speed.ValueKind == JsonValueKind.Number
                ? speed.GetInt32() : null;
            var entries = request.GetProperty("advancements").EnumerateArray().ToArray();
            Assert.True(entries.Length <= 1, "Fixture models one native class or none.");
            LastAdvancementClassId = entries.Length == 1
                ? entries[0].GetProperty("classId").GetString() : null;
            LastAdvancementLevel = entries.Length == 1
                ? entries[0].GetProperty("level").GetInt32() : null;
            LastSelectedOptions = request.GetProperty("selectedOptions")
                .EnumerateArray().Select(value => value.GetString()!).ToArray();
            LastCurrentResources = request.GetProperty("currentResources")
                .EnumerateObject().ToDictionary(
                    entry => entry.Name, entry => entry.Value.GetInt32());
            var projection = JsonNode.Parse(JsonSerializer.Serialize(new {
                contractVersion = 1, rulesetId = "first-party-001", fingerprint = Fingerprint,
                status = "partial",
                values = new Dictionary<string, object> {
                    ["ability.strength.score"] = new { status = "resolved", value = 14 },
                    ["ability.strength.modifier"] = new { status = "resolved", value = 2 },
                    ["proficiency.bonus"] = new { status = "resolved", value = 2 },
                    ["skill.arcana.total"] = new { status = "resolved", value = 3 },
                    ["competency.alchemy.total"] = new { status = "unsupported", value = (int?)null },
                    ["competency.alchemy.level"] = new { status = "resolved", value = request.GetProperty("competencies").GetProperty("competency.alchemy").GetProperty("ranks").GetInt32() },
                    ["competency.alchemy.proficient"] = new { status = "resolved", value = request.GetProperty("competencies").GetProperty("competency.alchemy").GetProperty("proficient").GetBoolean() ? 1 : 0 },
                    ["ac.normal"] = new { status = "unsupported", value = (int?)null }
                },
                issues = new[] { new { code = "defense-input-required" } },
                requiredChoices = Array.Empty<string>(),
                resources = IncludeResources
                    ? new[] {
                        new { id = "resource.pact-magic", maximum = 2,
                            current = (int?)1, recovery = PactRecovery,
                            spellLevel = (int?)1 },
                        new { id = "resource.spell-slot.1", maximum = 4,
                            current = (int?)null, recovery = "unsupported",
                            spellLevel = (int?)1 }
                    }
                    : []
            }))!;
            var alchemy = request.GetProperty("competencies").GetProperty("competency.alchemy");
            LastCompetencyAllocatedRanks = alchemy.GetProperty("ranks").GetInt32();
            LastCompetencyAllocatedProficiency = alchemy.GetProperty("proficient").GetBoolean();
            LastCompetencyGrants = request.GetProperty("earnedCompetencyTraining").Clone();
            if (IncludeCompetencyLevelMetadata)
            {
                projection["values"]!["competency.alchemy.level"]!["levelName"] = "Core-defined test name";
                projection["values"]!["competency.alchemy.level"]!["maximumLevel"] = 9;
                projection["values"]!["competency.alchemy.allocation-maximum"] = JsonNode.Parse("""{"status":"resolved","value":7}""");
                projection["values"]!["competency.alchemy.earned-ranks"] = JsonNode.Parse("""{"status":"resolved","value":2}""");
            }
            LastSkillModifiers = request.GetProperty("earnedSkillModifiers").Clone();
            var arcana = request.GetProperty("skills").GetProperty("skill.arcana");
            LastSkillRanks = arcana.GetProperty("ranks").GetInt32();
            LastSkillProficient = arcana.GetProperty("proficient").GetBoolean();
            SentHitPointGains = request.GetProperty("hitPointGains").ValueKind == JsonValueKind.Object;
            SentDefenses = request.GetProperty("defenseContributions").ValueKind == JsonValueKind.Object;
            LastDefenseContributions = SentDefenses
                ? request.GetProperty("defenseContributions").Deserialize<Dictionary<string, int>>()
                : null;
            if (SentHitPointGains)
                projection["values"]!["hit-points.maximum"] = JsonNode.Parse("{\"status\":\"resolved\",\"value\":10}");
            if (SentDefenses)
                foreach (var key in new[] { "normal", "touch", "flat-footed", "touch-flat-footed" })
                    projection["values"]!["ac." + key] = JsonNode.Parse("{\"status\":\"resolved\",\"value\":12}");
            if (SentDefenses && ProjectedBaseAc is int baseAc)
                projection["values"]!["ac.base"] = JsonSerializer.SerializeToNode(new { status = "resolved", value = baseAc });
            if (LastBaseWalkSpeed is int walk)
                projection["values"]!["movement.walk"] = JsonNode.Parse(
                    ConditionMovementUnresolved
                        ? JsonSerializer.Serialize(new {
                            status = "unsupported", value = (int?)null
                        })
                        : ConditionWalkingSpeed is decimal fractional
                            ? JsonSerializer.Serialize(new { status = "resolved", value = (int?)null, exactValue = fractional })
                            : JsonSerializer.Serialize(new {
                                status = "resolved", value = (int?)walk
                            }));
            if (AbilityAllocationState is string allocation)
            {
                // The identity is present for both allocated and unallocated
                // choices. The issue and value status, not its spelling, govern.
                projection["featureIds"] = JsonNode.Parse("""["class-feature.warlock.ability-score-improvement"]""");
                if (allocation != "resolved")
                {
                    projection["issues"]!.AsArray().Add(new JsonObject
                    {
                        ["code"] = "ability-improvement-allocation-unresolved"
                    });
                    foreach (var key in new[] { "ability.strength.score", "ability.strength.modifier", "skill.arcana.total" })
                    {
                        projection["values"]![key]!["status"] = allocation;
                        if (allocation == "unsupported")
                            projection["values"]![key]!["value"] = null;
                    }
                }
            }
            if (IncludeGrantedFeatures)
            {
                projection["featureIds"] = JsonNode.Parse("""["class-feature.warlock.pact-magic"]""");
                projection["grantedFeatures"] = JsonNode.Parse("""
                    [{"id":"class-feature.warlock.pact-magic","name":"Pact Magic","kind":"classFeature",
                      "sourceId":"class.warlock","acquisitionLevel":1,"description":"Native descriptive rules."},
                     {"id":"class-feature.warlock.unearned","name":"Unearned","kind":"classFeature"}]
                    """);
            }
            if (IncludeHierarchy)
                projection["training"] = JsonNode.Parse("""
                    [{"id":"skill.arcana","name":"Arcana","kind":"skill","governingAbility":"intelligence","supportsRanks":true},
                     {"id":"competency.alchemy","name":"Alchemy","kind":"competency","supportsRanks":true,"associatedAbilities":["intelligence"],"associatedTools":["Alchemist's Supplies"]},
                     {"id":"skill.perform","name":"Perform","kind":"skill-family","isFamily":true,"supportsRanks":false},
                     {"id":"skill.perform-act","name":"Perform (Act)","kind":"skill","familyId":"skill.perform","supportsRanks":true},
                     {"id":"skill.perception","name":"Perception","kind":"skill","componentIds":["skill.listen","skill.spot"],"composition":"arithmetic-mean","supportsRanks":false},
                     {"id":"skill.listen","name":"Listen","kind":"skill","supportsRanks":true},
                     {"id":"skill.spot","name":"Spot","kind":"skill","supportsRanks":true}]
                    """);
            return Task.FromResult(projection);
        }

        public Task<JsonNode> ResolveNativeCharacterTrainingAsync(JsonElement request, CancellationToken token)
        {
            TrainingCalls++;
            if (TrainingOutcome == "rejected")
                throw new RulesCoreGatewayException("No authority provider.", statusCode: 422);
            Assert.Equal(12, request.GetProperty("characterRevision").GetInt64());
            return Task.FromResult(JsonNode.Parse(JsonSerializer.Serialize(new
            {
                contractVersion = 1,
                rulesetId = "first-party-001",
                fingerprint = Fingerprint,
                characterId = request.GetProperty("characterId").GetGuid(),
                characterRevision = TrainingOutcome == "stale" ? 11L : 12L,
                originRevision = 1L,
                committed = false,
                effectiveMechanicsReady = false,
                supportedScope = "verified-primary-training",
                lifeExperiences = new { grants = Array.Empty<object>() },
                result = new
                {
                    status = "resolved",
                    projection = new { contractVersion = 1, rulesetId = "first-party-001",
                        fingerprint = Fingerprint, status = "partial" },
                    composedPrimary = new
                    {
                        rulesetId = "first-party-001", fingerprint = Fingerprint,
                        abilityScores = new { strength = TrainingOutcome == "mismatched-scores" ? 16 : 14 },
                        advancements = new[] { new { classId = "class.warlock", level = 1,
                            occurrenceId = TrainingOccurrence.ToString("D") } },
                        selectedOptions = Array.Empty<string>(),
                        skills = new Dictionary<string, object> { ["skill.arcana"] = new
                            { ranks = 1, proficient = false, miscModifier = 0 } },
                        competencies = new Dictionary<string, object>()
                    }
                }
            }))!);
        }

        public Task<JsonNode> EvaluateNativeAdvancementAsync(
            JsonElement request, CancellationToken token) =>
            Task.FromResult<JsonNode>(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001", fingerprint = Fingerprint,
                candidateId = request.GetProperty("candidateId").GetString(),
                status = "eligible", eligible = true, requirements = Array.Empty<object>()
            })!);
    }
}
