using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Hosting;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Infrastructure.Hosting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CharacterSheet.IntegrationTests;

public sealed class CharacterAdvancementWorkflowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DraftOptionsPersistOnlyOnApplyWithTheirReviewedLevel(bool configureCurrent)
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Draft Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);
        var request = new { classAdvancementEntryId = entry.Id,
            configureCurrentLevel = configureCurrent, expectedClassLevel = 1,
            hitDieValue = configureCurrent ? (int?)null : 5,
            selectedOptions = new Dictionary<string, string> {
                ["native-option.class.warlock.patron"] = "patron.warlock.fiend" } };
        using (var preview = await factory.SendHostedAsync(HttpMethod.Post,
                   $"/api/characters/{id:D}/advancement/preview", request))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
            Assert.True(plan!.CanApply);
            Assert.Equal(configureCurrent ? 1 : 2, plan.TargetClassLevel);
        }
        using (var read = await factory.SendHostedAsync(HttpMethod.Get,
                   $"/api/characters/{id:D}/state"))
        {
            var state = await read.Content.ReadFromJsonAsync<CharacterStateView>();
            Assert.Empty(state!.RulesInputs!);
        }
        using var apply = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/advancement/apply", request);
        Assert.Equal(HttpStatusCode.OK, apply.StatusCode);
        var result = await apply.Content.ReadFromJsonAsync<ApplyView>();
        Assert.Equal(configureCurrent ? 1 : 2, Assert.Single(result!.Build.ProgressionEntries).Level);
        using var savedRead = await factory.SendHostedAsync(HttpMethod.Get, $"/api/characters/{id:D}/state");
        var saved = await savedRead.Content.ReadFromJsonAsync<CharacterStateView>();
        Assert.Equal("patron.warlock.fiend", Assert.Single(saved!.RulesInputs!).TextValue);
        Assert.Equal(configureCurrent ? 0 : 1, saved.HitPointGains!.Count);
        using (var replace = await factory.SendHostedAsync(HttpMethod.Post,
                   $"/api/characters/{id:D}/advancement/apply", new {
                       classAdvancementEntryId = entry.Id, configureCurrentLevel = true,
                       expectedClassLevel = configureCurrent ? 1 : 2,
                       selectedOptions = request.selectedOptions }))
            Assert.Equal(HttpStatusCode.OK, replace.StatusCode);
        using (var replacedRead = await factory.SendHostedAsync(HttpMethod.Get,
                   $"/api/characters/{id:D}/state"))
        {
            var replaced = await replacedRead.Content.ReadFromJsonAsync<CharacterStateView>();
            Assert.Equal(Assert.Single(saved.RulesInputs!).Id, Assert.Single(replaced!.RulesInputs!).Id);
            Assert.Equal(configureCurrent ? 0 : 1, replaced.HitPointGains!.Count);
        }
        if (!configureCurrent)
        {
            using var repeated = await factory.SendHostedAsync(HttpMethod.Post,
                $"/api/characters/{id:D}/advancement/apply", request);
            Assert.Equal(HttpStatusCode.BadRequest, repeated.StatusCode);
        }
    }

    [Fact]
    public async Task StructuredClassGroupsUseCoreChoicesAndPreserveLegacySlotPersistence()
    {
        using var factory = new Factory { Native = new FakeNativeGateway { ProvideStructuredGroups = true } };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Structured Choice Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);
        var url = $"/api/characters/{id:D}/advancement/";
        using (var preview = await factory.SendHostedAsync(HttpMethod.Post, url + "preview",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 }))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
            Assert.False(plan!.CanApply);
            var choice = Assert.Single(plan.RequiredChoices);
            Assert.Equal("Patron from Core", choice.DisplayName);
            Assert.Equal("native-option.class.warlock.patron", choice.ChoiceKey);
            Assert.Equal("eligible", Assert.Single(choice.Options).EligibilityStatus);
            Assert.DoesNotContain("patron", factory.Native.OptionCatalogCalls);
        }
        using (var invalid = await factory.SendHostedAsync(HttpMethod.Post, url + "apply",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5,
                selectedOptions = new Dictionary<string, string> {
                    ["native-option.class.warlock.pact"] = "patron.warlock.fiend" } }))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using (var read = await factory.SendHostedAsync(HttpMethod.Get, $"/api/characters/{id:D}/state"))
            Assert.Empty((await read.Content.ReadFromJsonAsync<CharacterStateView>())!.RulesInputs!);

        var request = new { classAdvancementEntryId = entry.Id, hitDieValue = 5,
            selectedOptions = new Dictionary<string, string> {
                ["native-option.class.warlock.patron"] = "patron.warlock.fiend" } };
        using (var apply = await factory.SendHostedAsync(HttpMethod.Post, url + "apply", request))
            Assert.Equal(HttpStatusCode.OK, apply.StatusCode);
        using (var saved = await factory.SendHostedAsync(HttpMethod.Get, $"/api/characters/{id:D}/state"))
        {
            var input = Assert.Single((await saved.Content.ReadFromJsonAsync<CharacterStateView>())!.RulesInputs!);
            Assert.Equal("native-option.class.warlock.patron", input.Key);
            Assert.Equal("patron.warlock.fiend", input.TextValue);
        }
        Assert.DoesNotContain("patron", factory.Native.OptionCatalogCalls);
    }

    [Fact]
    public async Task CurrentLevelConfigurationDoesNotRequireNextLevelEligibility()
    {
        using var factory = new Factory { Native = new FakeNativeGateway { IsEligible = false } };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Configuration Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);
        using var preview = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/advancement/preview",
            new { classAdvancementEntryId = entry.Id, configureCurrentLevel = true, expectedClassLevel = 1 });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
        Assert.True(plan!.CanApply);
        Assert.Equal(1, plan.TargetClassLevel);
        Assert.False(plan.HitPointGainRequired);
        Assert.Equal(0, factory.Native.EligibilityCalls);
    }

    [Fact]
    public async Task NativeClassAdvancementRequiresHitPointGainAndPersistsApprovedLevel()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Advancing Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);

        using (var preview = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new { classAdvancementEntryId = entry.Id }))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
            Assert.NotNull(plan);
            Assert.Equal("class.warlock", plan.ClassConceptKey);
            Assert.Equal("Warlock", plan.ClassDisplayName);
            Assert.Equal(1, plan.CurrentClassLevel);
            Assert.Equal(2, plan.TargetClassLevel);
            Assert.False(plan.CanApply);
            Assert.Contains(plan.BlockingConflicts, conflict =>
                conflict.ConflictKey == "hit-point-gain");
        }

        using (var preview = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 }))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
            Assert.NotNull(plan);
            Assert.True(plan.CanApply);
            Assert.Equal("ready", plan.Status);
        }

        using var apply = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/apply",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 });
        Assert.Equal(HttpStatusCode.OK, apply.StatusCode);
        var applied = await apply.Content.ReadFromJsonAsync<ApplyView>();
        Assert.NotNull(applied);
        Assert.Equal("applied", applied.Plan.Status);
        var updated = Assert.Single(applied.Build.ProgressionEntries);
        Assert.Equal(entry.Id, updated.Id);
        Assert.Equal("class.warlock", updated.RuleConceptKey);
        Assert.Equal(2, updated.Level);
        Assert.True(factory.Native.EligibilityCalls >= 3);
        Assert.All(factory.Native.RequestedLevels, level => Assert.Equal(1, level));
    }

    [Fact]
    public async Task HitPointGainOutsideNativeHitDieCannotBeApplied()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);
        using var preview = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 9 });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
        Assert.NotNull(plan);
        Assert.False(plan.CanApply);
        Assert.Contains(plan.BlockingConflicts, conflict => conflict.ConflictKey == "hit-die");
        using var apply = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/apply",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 9 });
        Assert.Equal(HttpStatusCode.BadRequest, apply.StatusCode);
    }

    [Fact]
    public async Task RequiredNativePatronOrPactChoiceBlocksAdvancement()
    {
        using var factory = new Factory { Native = new FakeNativeGateway {
            RequiredChoices = ["advancement.class.warlock.patron",
                "advancement.class.warlock.pact"]
        } };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);
        using var preview = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
        Assert.NotNull(plan);
        Assert.False(plan.CanApply);
        Assert.Contains(plan.BlockingConflicts, c =>
            c.ConflictKey == "advancement.class.warlock.patron");
        Assert.Contains(plan.BlockingConflicts, c =>
            c.ConflictKey == "advancement.class.warlock.pact");
        Assert.Contains(plan.RequiredChoices, c =>
            c.Kind == "patron" && c.ChoiceKey == "native-option.class.warlock.patron"
            && c.Options.Any(o => o.Value == "patron.warlock.fiend"));
        Assert.Contains(plan.RequiredChoices, c =>
            c.Kind == "pact" && c.ChoiceKey == "native-option.class.warlock.pact"
            && c.Options.Any(o => o.Value == "pact.warlock.blade"));
    }

    [Fact]
    public async Task NativeEligibilityUnavailableDoesNotAdvanceOrPersistChanges()
    {
        using var factory = new Factory { Native = new FakeNativeGateway { IsEligible = false } };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);

        using (var preview = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 }))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
            Assert.NotNull(plan);
            Assert.False(plan.CanApply);
            Assert.Contains(plan.BlockingConflicts, conflict =>
                conflict.ConflictKey == "class-level");
        }
        using var rejected = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/apply",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 });
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        using var read = await factory.SendHostedAsync(
            HttpMethod.Get, $"/api/characters/{id:D}/build");
        var build = await read.Content.ReadFromJsonAsync<CharacterBuildView>();
        Assert.NotNull(build);
        Assert.Equal(1, Assert.Single(build.ProgressionEntries).Level);
    }

    [Fact]
    public async Task UnsupportedSubclassAndRetiredClassIdentityFailClosed()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);

        using var unsupported = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new {
                classAdvancementEntryId = entry.Id,
                subclassConceptKey = "subclass.warlock.demo"
            });
        Assert.Equal(HttpStatusCode.BadRequest, unsupported.StatusCode);

        using var legacy = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new { classConceptKey = "class:warlock" });
        Assert.Equal(HttpStatusCode.BadRequest, legacy.StatusCode);
    }

    [Fact]
    public async Task UnauthenticatedOrMissingCharacterCannotInvokeNativeEligibility()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        using var response = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new { classConceptKey = "class.warlock" });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, factory.Native.EligibilityCalls);
    }

    [Fact]
    public async Task NativeChoiceStateReachesBothProjectionAndEligibility()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Warlock Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);
        using (var saved = await factory.SendHostedAsync(
            HttpMethod.Put, $"/api/characters/{id:D}/state/rules-inputs",
            new { kind = "choice", key = "native-option.class.warlock.patron",
                textValue = "patron.warlock.fiend" }))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        using var preview = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/advancement/preview",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal(["patron.warlock.fiend"], factory.Native.LastProjectedOptions);
        Assert.Contains("patron.warlock.fiend", factory.Native.RequestedOptionCandidateIds);
    }

    [Fact]
    public async Task StartingEquipmentChoiceCoexistsWithWarlockAdvancementAndPactMagic()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(
            id, "Warlock Equipment Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);
        var choices = new (string Key, string Value)[] {
            ("native-option.class.warlock.patron", "patron.warlock.fiend"),
            ("native-option.class.warlock.pact", "pact.warlock.blade"),
            ("native-option.class.warlock.invocation.1", "invocation.eldritch-sight"),
            ("starting-equipment." + entry.Id.ToString("D"), "gold")
        };
        foreach (var (key, value) in choices)
        {
            using var save = await factory.SendHostedAsync(HttpMethod.Put,
                $"/api/characters/{id:D}/state/rules-inputs",
                new { kind = "choice", key, textValue = value });
            Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        }
        using (var ability = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/ability-scores/strength",
            new { score = 14 }))
            Assert.Equal(HttpStatusCode.OK, ability.StatusCode);
        using (var resource = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/state/rules-inputs",
            new { kind = "resource", key = "resource.pact-magic", integerValue = 2 }))
            Assert.Equal(HttpStatusCode.OK, resource.StatusCode);

        factory.Native.EquipmentStatus = "resolved";
        using (var award = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/inventory/starting-equipment"))
            Assert.Equal(HttpStatusCode.OK, award.StatusCode);

        using (var preview = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/advancement/preview",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 }))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            var plan = await preview.Content.ReadFromJsonAsync<CharacterAdvancementPlanView>();
            Assert.True(plan!.CanApply);
        }
        Assert.Equal(["invocation.eldritch-sight", "pact.warlock.blade",
            "patron.warlock.fiend"],
            factory.Native.LastProjectedOptions.OrderBy(id => id, StringComparer.Ordinal));
        Assert.DoesNotContain("gold", factory.Native.LastProjectedOptions);

        using (var spend = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/resources/resolve",
            new { resourceId = "resource.pact-magic", spend = 1 }))
            Assert.Equal(HttpStatusCode.OK, spend.StatusCode);
        using (var recover = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/resources/resolve",
            new { resourceId = "resource.pact-magic", rest = "short-rest" }))
            Assert.Equal(HttpStatusCode.OK, recover.StatusCode);
        using (var apply = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/advancement/apply",
            new { classAdvancementEntryId = entry.Id, hitDieValue = 5 }))
            Assert.Equal(HttpStatusCode.OK, apply.StatusCode);
        using (var replay = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/inventory/starting-equipment"))
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);

        using var read = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/state");
        var state = await read.Content.ReadFromJsonAsync<CharacterStateView>();
        Assert.NotNull(state);
        Assert.Single(state.InventoryItemOccurrences);
        Assert.All(choices, choice => Assert.Contains(state.RulesInputs!, input =>
            input.Kind == CharacterRulesInputKinds.Choice && input.Key == choice.Key &&
            input.TextValue == choice.Value));
        Assert.Equal(2, Assert.Single(state.RulesInputs!, input =>
            input.Key == "resource.pact-magic").IntegerValue);
        using var readBuild = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/build");
        var build = await readBuild.Content.ReadFromJsonAsync<CharacterBuildView>();
        Assert.Equal(2, Assert.Single(build!.ProgressionEntries).Level);
    }

    [Fact]
    public async Task NativeResourceSpendAndRestUsePersistedCharacterState()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Resource Tester", "Active", null, []));
        await InitializeClassAsync(factory, id);

        using (var input = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/state/rules-inputs",
            new { kind = "resource", key = "resource.pact-magic", integerValue = 2 }))
            Assert.Equal(HttpStatusCode.OK, input.StatusCode);

        using (var spend = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/resources/resolve",
            new { resourceId = "resource.pact-magic", spend = 1 }))
        {
            Assert.Equal(HttpStatusCode.OK, spend.StatusCode);
            using var parsed = JsonDocument.Parse(await spend.Content.ReadAsStringAsync());
            Assert.Equal(1, parsed.RootElement.GetProperty("resolution")
                .GetProperty("current").GetInt32());
        }
        using (var restore = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/resources/resolve",
            new { resourceId = "resource.pact-magic", rest = "short-rest" }))
        {
            Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
            using var parsed = JsonDocument.Parse(await restore.Content.ReadAsStringAsync());
            Assert.Equal(2, parsed.RootElement.GetProperty("resolution")
                .GetProperty("current").GetInt32());
        }
        using (var invalid = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/resources/resolve",
            new { resourceId = "resource.pact-magic", spend = 1, rest = "long-rest" }))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var read = await factory.SendHostedAsync(
            HttpMethod.Get, $"/api/characters/{id:D}/state");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        var state = await read.Content.ReadFromJsonAsync<CharacterStateView>();
        Assert.NotNull(state);
        Assert.Equal(2, Assert.Single(state.RulesInputs!,
            value => value.Key == "resource.pact-magic").IntegerValue);
        Assert.Equal(2, factory.Native.ResourceActionCalls);
    }

    [Fact]
    public async Task NativeResourceActionsRejectInvalidSelectedOptionProjection()
    {
        using var factory = new Factory {
            Native = new FakeNativeGateway { ProjectedOptionIssue = "option-not-native" }
        };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Invalid Pact Tester", "Active", null, []));
        await InitializeClassAsync(factory, id);
        using (var saved = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/state/rules-inputs",
            new { kind = "choice", key = "native-option.class.warlock.pact",
                textValue = "pact.warlock.invalid" }))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using (var resource = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/state/rules-inputs",
            new { kind = "resource", key = "resource.pact-magic", integerValue = 2 }))
            Assert.Equal(HttpStatusCode.OK, resource.StatusCode);

        using var spend = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/resources/resolve",
            new { resourceId = "resource.pact-magic", spend = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, spend.StatusCode);
        Assert.Equal(0, factory.Native.ResourceActionCalls);
        using var read = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/state");
        var state = await read.Content.ReadFromJsonAsync<CharacterStateView>();
        Assert.Equal(2, Assert.Single(state!.RulesInputs!,
            input => input.Key == "resource.pact-magic").IntegerValue);
    }

    [Fact]
    public async Task NativeResourceActionsRejectMissingCurrentOrUnsupportedRest()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Resource Tester", "Active", null, []));
        await InitializeClassAsync(factory, id);

        using (var unconfigured = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/resources/resolve",
            new { resourceId = "resource.pact-magic", spend = 1 }))
            Assert.Equal(HttpStatusCode.UnprocessableEntity, unconfigured.StatusCode);
        Assert.Equal(0, factory.Native.ResourceActionCalls);
    }

    [Fact]
    public async Task NativeStartingEquipmentPersistsValidatedGrantsAndDoesNotDuplicateOnReplay()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Equipment Tester", "Active", null, []));
        var entry = await InitializeClassAsync(factory, id);

        // An unresolved Core response is never mistaken for zero starting items.
        factory.Native.EquipmentStatus = "needs-choices";
        using (var preview = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/state/inventory/starting-equipment/preview"))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            using var payload = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
            Assert.Equal("needs-choices",
                payload.RootElement.GetProperty("status").GetString());
            Assert.Empty(payload.RootElement.GetProperty("grants").EnumerateArray());
            Assert.Single(payload.RootElement.GetProperty("choices").EnumerateArray());
        }
        using (var incomplete = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/inventory/starting-equipment"))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, incomplete.StatusCode);
        Assert.Equal(2, factory.Native.EquipmentCalls);

        var choiceKey = "starting-equipment." + entry.Id.ToString("D");
        using (var choice = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/state/rules-inputs",
            new { kind = "choice", key = choiceKey, textValue = "gold" }))
            Assert.Equal(HttpStatusCode.OK, choice.StatusCode);
        factory.Native.EquipmentStatus = "resolved";
        // A replaced or removed earlier class can leave an old saved package.
        // It must not make a valid current starting class fail to resolve.
        using (var staleChoice = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/state/rules-inputs",
            new { kind = "choice",
                key = "starting-equipment.00000000-0000-0000-0000-000000000099",
                textValue = "obsolete-kit" }))
            Assert.Equal(HttpStatusCode.OK, staleChoice.StatusCode);
        using (var selectedPreview = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/state/inventory/starting-equipment/preview"))
        {
            Assert.Equal(HttpStatusCode.OK, selectedPreview.StatusCode);
            using var payload = JsonDocument.Parse(await selectedPreview.Content.ReadAsStringAsync());
            Assert.Equal("resolved", payload.RootElement.GetProperty("status").GetString());
            Assert.Equal(2, payload.RootElement.GetProperty("grants")[0]
                .GetProperty("quantity").GetInt32());
        }
        var selectedPackages = factory.Native.LastEquipmentRequest
            .GetProperty("selectedPackages");
        Assert.Equal("gold", selectedPackages.GetProperty(choiceKey).GetString());
        Assert.Single(selectedPackages.EnumerateObject());
        using (var materialize = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/inventory/starting-equipment"))
            Assert.Equal(HttpStatusCode.OK, materialize.StatusCode);
        // Core can remove or rewrite its experimental grants after playtesting.
        // An already-awarded character retains its possessions and does not
        // require successful Core resolution for subsequent requests.
        factory.Native.EquipmentStatus = "unavailable";
        using (var repeat = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/inventory/starting-equipment"))
            Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        using (var tamper = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/state/rules-inputs",
            new { kind = "booleanFact", key = CharacterStartingEquipmentReceipt.Key,
                booleanValue = false }))
            Assert.Equal(HttpStatusCode.BadRequest, tamper.StatusCode);
        using (var clear = await factory.SendHostedAsync(HttpMethod.Delete,
            $"/api/characters/{id:D}/state/rules-inputs/booleanFact?key={CharacterStartingEquipmentReceipt.Key}"))
            Assert.Equal(HttpStatusCode.BadRequest, clear.StatusCode);

        using var read = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/state");
        var state = await read.Content.ReadFromJsonAsync<CharacterStateView>();
        Assert.NotNull(state);
        var item = Assert.Single(state.InventoryItemOccurrences);
        Assert.Equal("item.demo.knife", item.RuleConceptKey);
        Assert.Equal(2, item.Quantity);
        Assert.Contains(factory.Native.LastEquipmentRequest.GetProperty("advancements")
            .EnumerateArray().ToArray(), row =>
                row.GetProperty("occurrenceId").GetString() == entry.Id.ToString("D"));
        Assert.Equal(4, factory.Native.EquipmentCalls);
    }

    [Fact]
    public async Task NativeEquipmentIgnoresNonClassAdvancementEntries()
    {
        using var factory = new Factory();
        var characterId = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(
            characterId, "Multiclass Test", "Active", null, []));
        var startingClass = await InitializeClassAsync(factory, characterId);
        using (var feat = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{characterId:D}/build/feats",
            new { conceptKey = "feat.demo.alert" }))
            Assert.Equal(HttpStatusCode.OK, feat.StatusCode);

        factory.Native.EquipmentStatus = "needs-choices";
        using (var preview = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{characterId:D}/state/inventory/starting-equipment/preview"))
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);

        var history = factory.Native.LastEquipmentRequest.GetProperty("advancements")
            .EnumerateArray().ToArray();
        var selected = Assert.Single(history);
        Assert.Equal("class.warlock", selected.GetProperty("classId").GetString());
        Assert.Equal(startingClass.Id.ToString("D"),
            selected.GetProperty("occurrenceId").GetString());
    }

    [Fact]
    public async Task NativeStartingEquipmentRejectsInvalidGrantBatchWithoutPersistence()
    {
        using var factory = new Factory { Native = new FakeNativeGateway {
            EquipmentStatus = "resolved", InjectInvalidEquipmentGrant = true
        } };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Equipment Tester", "Active", null, []));
        await InitializeClassAsync(factory, id);
        using var response = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/state/inventory/starting-equipment");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var read = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/state");
        var state = await read.Content.ReadFromJsonAsync<CharacterStateView>();
        Assert.Empty(state!.InventoryItemOccurrences);
    }

    [Fact]
    public async Task NativeHarvestingGatewayProxiesCurrentCatalogTablesAndOutcomes()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Harvester", "Active", null, []));
        const string root = "/api/native-rules/harvesting";
        using (var catalog = await factory.SendHostedAsync(HttpMethod.Get,
            root + "?fingerprint=" + new string('a', 64)))
        {
            Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
            using var payload = JsonDocument.Parse(await catalog.Content.ReadAsStringAsync());
            Assert.Equal("Loot Tavern", payload.RootElement
                .GetProperty("source").GetProperty("provider").GetString());
        }

        var typeRequest = new {
            rulesetId = "first-party-001", fingerprint = new string('a', 64),
            creatureType = "dragon", manualEdits = new {
                upsertComponents = new[] {
                    new { key = "eye", displayName = "Eye", componentDc = 7, quantity = 2 }
                }
            }
        };
        using (var table = await factory.SendHostedAsync(HttpMethod.Post,
            root + "/resolve", typeRequest))
            Assert.Equal(HttpStatusCode.OK, table.StatusCode);
        using (var outcome = await factory.SendHostedAsync(HttpMethod.Post,
            root + "/outcome", new {
                table = typeRequest, assessmentResult = 10, carvingResult = 10,
                sameActor = false, harvestOrderComponentKeys = new[] { "eye" },
                creatureSize = "Medium"
            }))
            Assert.Equal(HttpStatusCode.OK, outcome.StatusCode);
        Assert.Equal(1, factory.Native.HarvestingCatalogCalls);
        Assert.Equal(1, factory.Native.HarvestingTableCalls);
        Assert.Equal(1, factory.Native.HarvestingOutcomeCalls);
        Assert.Equal("dragon", factory.Native.LastHarvestingTableRequest
            .GetProperty("creatureType").GetString());
        Assert.Equal(2, factory.Native.LastHarvestingOutcomeRequest
            .GetProperty("table").GetProperty("manualEdits")
            .GetProperty("upsertComponents")[0].GetProperty("quantity").GetInt32());

        using var client = factory.CreateClient();
        using var anonymous = await client.GetAsync(root + "?fingerprint=" + new string('a', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task NativeManualManufacturingUsesExistingAuthorizedCharacterEndpoint()
    {
        using var factory = new Factory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Maker", "Active", null, []));
        await InitializeClassAsync(factory, id);
        using (var result = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/crafting/manufacturing/resolve", new {
                competency = new { manual = new { displayName = "Smithing",
                    contribution = 3, isQualified = true } },
                manualAbilityModifier = 2, d20Roll = 15, otherModifier = 0, targetDc = 20
            }))
        {
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            using var payload = JsonDocument.Parse(await result.Content.ReadAsStringAsync());
            Assert.Equal("completed", payload.RootElement.GetProperty("outcome").GetString());
            Assert.Equal(20, payload.RootElement.GetProperty("total").GetInt32());
        }
        Assert.Equal(1, factory.Native.ManufacturingCalls);
        Assert.Equal(2, factory.Native.LastManufacturingRequest
            .GetProperty("manualAbilityModifier").GetInt32());
        Assert.Equal("first-party-001", factory.Native.LastManufacturingRequest
            .GetProperty("rulesetId").GetString());

        using (var unsupported = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/crafting/manufacturing/resolve", new {
                competency = new { competencyKey = "competency.smithing" },
                abilityKey = "strength", d20Roll = 15, targetDc = 20
            }))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unsupported.StatusCode);
        Assert.Equal(1, factory.Native.ManufacturingCalls);

        using (var unsupportedCampaign = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/crafting/manufacturing/resolve", new {
                campaignId = Guid.NewGuid(),
                competency = new { manual = new { displayName = "Smithing",
                    contribution = 3, isQualified = true } },
                manualAbilityModifier = 2
            }))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unsupportedCampaign.StatusCode);
        Assert.Equal(1, factory.Native.ManufacturingCalls);
    }

    private static async Task<CharacterAdvancementEntryView> InitializeClassAsync(
        Factory factory, Guid id)
    {
        using (var start = await factory.SendHostedAsync(
            HttpMethod.Post, $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, start.StatusCode);

        using var save = await factory.SendHostedAsync(
            HttpMethod.Put, $"/api/characters/{id:D}/build/starting-class",
            new { conceptKey = "class.warlock" });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var build = await save.Content.ReadFromJsonAsync<CharacterBuildView>();
        return Assert.Single(build!.ProgressionEntries);
    }

    private static ToolHostAuthenticationContext Context(params ToolHostCharacterContext[] characters) =>
        new(1, "character-sheet", "dorks-and-dice",
            new ToolHostUserContext(Guid.NewGuid().ToString("D"), "Owner"), [], [], characters);

    private sealed record ApplyView(CharacterAdvancementPlanView Plan, CharacterBuildView Build);

    private sealed class Factory : WebApplicationFactory<Program>
    {
        private readonly PostgresTestDatabase _database = PostgresTestDatabase.Create();
        public ToolHostAuthenticationContext Context { get; set; } = Context();
        public FakeNativeGateway Native { get; init; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:CharacterSheet", _database.ConnectionString);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IToolHostAuthenticationClient>();
                services.AddSingleton<IToolHostAuthenticationClient>(new AuthenticationClient(this));
                services.RemoveAll<INativeRulesCoreGateway>();
                services.AddSingleton<INativeRulesCoreGateway>(Native);
            });
        }

        public async Task<HttpResponseMessage> SendHostedAsync(
            HttpMethod method, string path, object? body = null)
        {
            using var client = CreateClient();
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Add(ToolHostAuthenticationHeaders.Ticket, "test-ticket");
            request.Headers.Add(ToolHostAuthenticationHeaders.IntrospectionPath,
                DorksAndDiceToolHostAuthenticationClient.ExpectedIntrospectionPath);
            if (body is not null) request.Content = JsonContent.Create(body);
            return await client.SendAsync(request);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) _database.Dispose();
        }

        private sealed class AuthenticationClient(Factory factory) : IToolHostAuthenticationClient
        {
            public Task<ToolHostAuthenticationContext?> RedeemAsync(
                string ticket, string path, CancellationToken cancellationToken = default) =>
                Task.FromResult<ToolHostAuthenticationContext?>(factory.Context);
        }
    }

    private sealed class FakeNativeGateway : INativeRulesCoreGateway
    {
        private static readonly string Fingerprint = new('a', 64);
        public bool IsEligible { get; init; } = true;
        public bool ProvideStructuredGroups { get; init; }
        public List<string> OptionCatalogCalls { get; } = [];
        public IReadOnlyList<string> RequiredChoices { get; init; } = [];
        public int EligibilityCalls { get; private set; }
        public int ResourceActionCalls { get; private set; }
        public string? ProjectedOptionIssue { get; init; }
        public int EquipmentCalls { get; private set; }
        public int ManufacturingCalls { get; private set; }
        public int HarvestingCatalogCalls { get; private set; }
        public int HarvestingTableCalls { get; private set; }
        public int HarvestingOutcomeCalls { get; private set; }
        public JsonElement LastHarvestingTableRequest { get; private set; }
        public JsonElement LastHarvestingOutcomeRequest { get; private set; }
        public JsonElement LastManufacturingRequest { get; private set; }
        public string EquipmentStatus { get; set; } = "unavailable";
        public bool InjectInvalidEquipmentGrant { get; init; }
        public JsonElement LastEquipmentRequest { get; private set; }
        public List<int> RequestedLevels { get; } = [];
        public List<string> RequestedOptionCandidateIds { get; } = [];
        public string[] LastProjectedOptions { get; private set; } = [];

        public Task<JsonNode> GetNativeRulesetAsync(CancellationToken token) =>
            Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001",
                fingerprint = Fingerprint,
                capabilities = new { advancementEligibility = "supported-subset",
                    resourceResolution = true, startingEquipmentResolution = "authored-grants-only",
                    manufacturingResolution = "manual-competency-subset",
                    harvestingResolution = "type-monster-manual-edits" }
            })!);

        public Task<JsonNode> SearchNativeOptionsAsync(
            string fingerprint, string category, string? query, int limit, int offset,
            CancellationToken token)
        {
            OptionCatalogCalls.Add(category);
            var options = category switch {
                "class" => new[] { new { id = "class.warlock", kind = "class", name = "Warlock" } },
                "patron" => new[] { new { id = "patron.warlock.fiend", kind = "patron", name = "The Fiend" } },
                "pact" => new[] { new { id = "pact.warlock.blade", kind = "pact", name = "Pact of the Blade" } },
                "invocation" => new[] { new { id = "invocation.eldritch-sight", kind = "invocation", name = "Eldritch Sight" } },
                _ => throw new InvalidOperationException("Unsupported test option category.")
            };
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                rulesetId = "first-party-001", fingerprint = Fingerprint, options
            })!);
        }

        public Task<JsonNode> EvaluateNativeAdvancementAsync(
            JsonElement request, CancellationToken token)
        {
            EligibilityCalls++;
            var current = request.GetProperty("character")
                .GetProperty("advancements").EnumerateArray().Single();
            Assert.Equal("class.warlock", current.GetProperty("classId").GetString());
            RequestedLevels.Add(current.GetProperty("level").GetInt32());
            var candidate = request.GetProperty("candidateId").GetString()!;
            if (candidate != "class.warlock") RequestedOptionCandidateIds.Add(candidate);
            var die = request.TryGetProperty("hitDieValue", out var gain)
                && gain.ValueKind == JsonValueKind.Number ? gain.GetInt32() : (int?)null;
            var withinDie = die is null or >= 1 and <= 8;
            var accepted = IsEligible && withinDie;
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001",
                fingerprint = Fingerprint,
                candidateId = candidate,
                candidateKind = candidate == "class.warlock" ? "class"
                    : candidate.StartsWith("patron.", StringComparison.Ordinal) ? "patron"
                    : candidate.StartsWith("pact.", StringComparison.Ordinal) ? "pact" : "invocation",
                status = accepted ? "eligible" : "ineligible",
                eligible = accepted,
                requirements = new[] {
                    new {
                        key = "class-level",
                        status = IsEligible ? "satisfied" : "failed",
                        detail = "Native class progression prerequisite"
                    },
                    new {
                        key = "hit-die",
                        status = withinDie ? "satisfied" : "failed",
                        detail = "Hit point gain must fit a d8."
                    }
                }
            })!);
        }

        public Task<JsonNode> ProjectNativeCharacterAsync(
            JsonElement request, CancellationToken token)
        {
            Assert.Equal("first-party-001", request.GetProperty("rulesetId").GetString());
            LastProjectedOptions = request.GetProperty("selectedOptions")
                .EnumerateArray().Select(value => value.GetString()!).ToArray();
            var resources = request.TryGetProperty("currentResources", out var currents)
                && currents.TryGetProperty("resource.pact-magic", out var value)
                ? new[] { new { id = "resource.pact-magic", maximum = 2,
                    current = value.GetInt32(), recovery = "short-or-long-rest" } }
                : [];
            object? classOptionGroups = null;
            if (ProvideStructuredGroups)
            {
                var track = request.GetProperty("advancements").EnumerateArray().Single();
                var selected = LastProjectedOptions.Where(id => id == "patron.warlock.fiend").ToArray();
                classOptionGroups = new[] { new {
                    classId = track.GetProperty("classId").GetString(),
                    occurrenceId = track.GetProperty("occurrenceId").GetString(),
                    classLevel = track.GetProperty("level").GetInt32(),
                    groupKey = "patron", displayName = "Patron from Core",
                    optionKind = "patron", slotMode = "single",
                    openSlots = selected.Length == 0 ? 1 : 0, selectedValues = selected,
                    options = new[] { new { value = "patron.warlock.fiend", displayName = "The Fiend" } }
                } };
            }
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001",
                fingerprint = Fingerprint, status = "partial",
                classOptionGroups,
                values = new Dictionary<string, object>(),
                featureIds = Array.Empty<string>(),
                resources,
                requiredChoices = RequiredChoices,
                issues = new[] { new { code = ProjectedOptionIssue ?? "defense-input-required" } }
            })!);
        }
        public Task<JsonNode> ResolveNativeStartingEquipmentAsync(
            JsonElement request, CancellationToken token)
        {
            EquipmentCalls++;
            LastEquipmentRequest = request.Clone();
            var grants = EquipmentStatus == "resolved" ? new[] {
                new { grantKey = "native.grant.test-item",
                    kind = InjectInvalidEquipmentGrant ? "unsupported" : "item",
                    targetKey = "item.demo.knife", displayName = "Demo Knife", quantity = 2 }
            } : [];
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001",
                fingerprint = Fingerprint, status = EquipmentStatus,
                grants,
                choices = new[] { new {
                    choiceKey = "starting-equipment." +
                        request.GetProperty("advancements")[0]
                            .GetProperty("occurrenceId").GetString(),
                    options = new[] { new { id = "gold", name = "Starting Gold" },
                        new { id = "kit", name = "Adventurer Kit" } }
                } },
                issues = Array.Empty<object>()
            })!);
        }

        public Task<JsonNode> GetNativeHarvestingCatalogAsync(
            string fingerprint, CancellationToken token)
        {
            HarvestingCatalogCalls++;
            Assert.Equal(Fingerprint, fingerprint);
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001", fingerprint = Fingerprint,
                source = new { provider = "Loot Tavern" },
                creatureTypes = new[] { new { key = "dragon" } },
                procedure = new { }
            })!);
        }

        public Task<JsonNode> ResolveNativeHarvestingTableAsync(
            JsonElement request, CancellationToken token)
        {
            HarvestingTableCalls++;
            LastHarvestingTableRequest = request.Clone();
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                creatureType = "dragon",
                components = new[] {
                    new { key = "eye", displayName = "Eye", componentDc = 7,
                        quantity = 2, origin = "manual" }
                }
            })!);
        }

        public Task<JsonNode> EvaluateNativeHarvestingOutcomeAsync(
            JsonElement request, CancellationToken token)
        {
            HarvestingOutcomeCalls++;
            LastHarvestingOutcomeRequest = request.Clone();
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                harvestingResult = 20,
                components = new[] {
                    new { key = "eye", displayName = "Eye", componentDc = 7,
                        harvestDc = 7, quantity = 2, origin = "manual", awarded = true }
                }
            })!);
        }

        public Task<JsonNode> ResolveNativeManufacturingAsync(
            JsonElement request, CancellationToken token)
        {
            ManufacturingCalls++;
            LastManufacturingRequest = request.Clone();
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001", fingerprint = Fingerprint,
                status = "resolved", procedureKey = "manufacturing",
                displayName = "Manufacturing Check", competencyKey = "manual",
                competencyDisplayName = "Smithing", manualCompetency = true,
                isQualified = true, rollMode = "normal",
                competencyContribution = 3, abilityContribution = 2,
                otherModifier = 0, d20Roll = 15, total = 20, targetDc = 20,
                meetsTarget = true, outcome = "completed", margin = 0,
                flawCount = (int?)null, inputsConsumed = true,
                producesFunctionalOutput = true
            })!);
        }

        public Task<JsonNode> ResolveNativeResourceAsync(
            JsonElement request, CancellationToken cancellationToken)
        {
            ResourceActionCalls++;
            Assert.Equal("resource.pact-magic", request.GetProperty("resourceId").GetString());
            var current = request.GetProperty("current").GetInt32();
            var spend = request.GetProperty("spend");
            var rest = request.GetProperty("rest");
            var next = spend.ValueKind == JsonValueKind.Number
                ? current - spend.GetInt32()
                : rest.GetInt32() == 0 || rest.GetInt32() == 1
                    ? 2 : current;
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                status = "resolved", resourceId = "resource.pact-magic",
                current = next, maximum = 2
            })!);
        }
    }
}
