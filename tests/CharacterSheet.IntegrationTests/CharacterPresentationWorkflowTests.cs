using System.Net;
using System.Security.Cryptography;
using CharacterSheet.Web;
using Microsoft.AspNetCore.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Hosting;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Infrastructure.Hosting;
using CharacterSheet.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.IntegrationTests;

/// <summary>
/// Native-only hosted presentation acceptance. Character Sheet has no released
/// legacy character population and must not call retired Rules Core APIs.
/// </summary>
public sealed class CharacterPresentationWorkflowTests
{
    // Deliberately minimal, but structurally valid first-party direct Orc
    // record. Tests verify that server-owned committed grant occurrences,
    // not browser Species IDs, are the only intrinsic input.
    private const string OrcOriginProfile = """
        {
          "id":"origin:direct-orc","proposalId":"direct-orc",
          "underlying":{
            "speciesId":"species.orc","ancestryId":null,
            "profileId":"origin:direct-orc",
            "inherentGrants":[
              {"id":"grant:type","effectiveValue":"humanoid","identity":{
                "kind":0,"intrinsicSlotId":"creatureType",
                "occurrence":{"source":{"kind":0,"id":"species.orc"},
                "occurrencePath":"/creatureType"}}},
              {"id":"grant:size","effectiveValue":"medium","identity":{
                "kind":0,"intrinsicSlotId":"size",
                "occurrence":{"source":{"kind":0,"id":"species.orc"},
                "occurrencePath":"/size"}}},
              {"id":"grant:walk","effectiveValue":30,"identity":{
                "kind":0,"intrinsicSlotId":"walkingSpeedFeet",
                "occurrence":{"source":{"kind":0,"id":"species.orc"},
                "occurrencePath":"/walkingSpeedFeet"}}},
              {"id":"grant:vision","effectiveValue":{
                "id":"low-light-vision","rule":"rule.low-light-vision"},
                "identity":{"kind":1,
                "mechanicalDefinitionId":"species.orc#trait:low-light-vision",
                "occurrence":{"source":{"kind":0,"id":"species.orc"},
                "occurrencePath":"/traits/0"}}}
            ]
          },
          "current":{
            "speciesId":"species.orc","ancestryId":null,
            "profileId":"origin:direct-orc",
            "inherentGrants":[
              {"id":"grant:type","effectiveValue":"humanoid","identity":{
                "kind":0,"intrinsicSlotId":"creatureType",
                "occurrence":{"source":{"kind":0,"id":"species.orc"},
                "occurrencePath":"/creatureType"}}},
              {"id":"grant:size","effectiveValue":"medium","identity":{
                "kind":0,"intrinsicSlotId":"size",
                "occurrence":{"source":{"kind":0,"id":"species.orc"},
                "occurrencePath":"/size"}}},
              {"id":"grant:walk","effectiveValue":30,"identity":{
                "kind":0,"intrinsicSlotId":"walkingSpeedFeet",
                "occurrence":{"source":{"kind":0,"id":"species.orc"},
                "occurrencePath":"/walkingSpeedFeet"}}},
              {"id":"grant:vision","effectiveValue":{
                "id":"low-light-vision","rule":"rule.low-light-vision"},
                "identity":{"kind":1,
                "mechanicalDefinitionId":"species.orc#trait:low-light-vision",
                "occurrence":{"source":{"kind":0,"id":"species.orc"},
                "occurrencePath":"/traits/0"}}}
            ]
          },
          "independentGrants":[],
          "history":[{
            "id":"construction:direct-orc",
            "method":{"ruleId":"rule.creature-origination","methodId":"biological"},
            "stage":2,"contributorIds":[],"replacesConfiguration":false,
            "resultingProfileId":"origin:direct-orc"
          }],
          "adjudication":{"adjudication":0,
            "nativeRuleReference":"rule.creature-origination"}
        }
        """;

    [Fact]
    public async Task EmptyCharacterIsUnconfiguredWithoutCallingRulesCore()
    {
        using var factory = new PresentationFactory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using var initialize = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet");
        Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);

        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("unconfigured", json.GetProperty("mechanicsStatus").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("mechanics").ValueKind);
        Assert.Equal(0, factory.Native.Calls);
    }

    [Fact]
    public async Task CommittedOriginKeepsNativeCalculationsPartialUntilItsEffectsAreIntegrated()
    {
        using var factory = new PresentationFactory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialized = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        using (var ability = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/ability-scores/strength", new { score = 15 }))
            Assert.Equal(HttpStatusCode.OK, ability.StatusCode);
        using (var startingClass = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/starting-class",
            new { conceptKey = "class.warlock" }))
            Assert.Equal(HttpStatusCode.OK, startingClass.StatusCode);

        await factory.CommitOriginForPresentationTestAsync(id);
        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("partial", document.GetProperty("mechanicsStatus").GetString());
        Assert.Contains("Species/Ancestry",
            document.GetProperty("mechanicsMessage").GetString()!, StringComparison.Ordinal);
        var mechanics = document.GetProperty("mechanics");
        // Null-valued optional mechanics fields are omitted by the public
        // presentation serializer rather than emitted as JSON null.
        Assert.False(mechanics.TryGetProperty("abilityValues", out _));
        Assert.False(mechanics.TryGetProperty("savingThrows", out _));
        var walk = Assert.Single(mechanics.GetProperty("movement").EnumerateArray());
        Assert.Equal("movement.walk", walk.GetProperty("key").GetString());
        Assert.Equal(30, walk.GetProperty("effectiveValue").GetInt32());
        var metadata = mechanics.GetProperty("characterMetadata").EnumerateArray().ToArray();
        var size = Assert.Single(metadata, item =>
            item.GetProperty("key").GetString() == "origin.base-size" &&
            item.GetProperty("effectiveValue").GetString() == "medium");
        var source = Assert.Single(
            size.GetProperty("sourceAttributions").EnumerateArray());
        Assert.Equal("origin-grant:grant:size", source.GetProperty("key").GetString());
        Assert.Equal("species.orc/size", source.GetProperty("detail").GetString());
        Assert.True(source.GetProperty("presentationRequired").GetBoolean());
        Assert.All(metadata, item =>
            Assert.Single(item.GetProperty("sourceAttributions").EnumerateArray()));
        Assert.Contains(metadata, item => item.GetProperty("key").GetString() ==
            "origin.base-creature-type" &&
            item.GetProperty("effectiveValue").GetString() == "humanoid");
        var sense = Assert.Single(mechanics.GetProperty("senses").EnumerateArray());
        Assert.Equal("sense.low-light-vision", sense.GetProperty("key").GetString());
        Assert.Contains("Dim Light", sense.GetProperty("effectiveValue").GetString());
        Assert.Contains("Darkness unchanged", sense.GetProperty("effectiveValue").GetString());
        var senseSource = Assert.Single(sense.GetProperty("sourceAttributions").EnumerateArray());
        Assert.Equal("origin-grant:grant:vision", senseSource.GetProperty("key").GetString());
        Assert.Equal("species.orc/traits/0", senseSource.GetProperty("detail").GetString());
        Assert.True(senseSource.GetProperty("presentationRequired").GetBoolean());
        Assert.Equal(30, factory.Native.LastBaseWalkSpeed);
        Assert.Equal(1, factory.Native.OriginPreviewCalls);
        Assert.Equal(15, factory.Native.LastAbilityScore);
        Assert.Equal("class.warlock", factory.Native.LastClassId);
    }

    [Fact]
    public async Task CommittedOrcWithoutClassUsesNativeKernelForWalkingSpeed()
    {
        using var factory = new PresentationFactory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialized = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);

        await factory.CommitOriginForPresentationTestAsync(id);
        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("partial", document.GetProperty("mechanicsStatus").GetString());
        var mechanics = document.GetProperty("mechanics");
        var walk = Assert.Single(mechanics.GetProperty("movement").EnumerateArray());
        Assert.Equal("movement.walk", walk.GetProperty("key").GetString());
        Assert.Equal(30, walk.GetProperty("effectiveValue").GetInt32());
        var metadata = mechanics.GetProperty("characterMetadata").EnumerateArray().ToArray();
        Assert.Contains(metadata, value =>
            value.GetProperty("key").GetString() == "origin.base-walk-speed" &&
            value.GetProperty("effectiveValue").GetInt32() == 30);
        Assert.Equal("sense.low-light-vision",
            Assert.Single(mechanics.GetProperty("senses").EnumerateArray())
                .GetProperty("key").GetString());
        Assert.Equal(30, factory.Native.LastBaseWalkSpeed);
        Assert.Null(factory.Native.LastClassId);
        Assert.Equal(1, factory.Native.OriginPreviewCalls);
    }

    [Fact]
    public async Task CommittedMixedOriginUsesOnlyPinnedNativeScalarAndVisionProjection()
    {
        using var factory = new PresentationFactory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialized = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        await factory.CommitMixedOriginForPresentationTestAsync(id);

        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("partial", result.GetProperty("mechanicsStatus").GetString());
        var mechanics = result.GetProperty("mechanics");
        Assert.Equal(30, Assert.Single(mechanics.GetProperty("movement").EnumerateArray())
            .GetProperty("effectiveValue").GetInt32());
        Assert.Contains(mechanics.GetProperty("characterMetadata").EnumerateArray(),
            entry => entry.GetProperty("key").GetString() == "origin.base-size" &&
                entry.GetProperty("effectiveValue").GetString() == "medium");
        var sense = Assert.Single(mechanics.GetProperty("senses").EnumerateArray());
        Assert.Equal("sense.low-light-vision", sense.GetProperty("key").GetString());
        Assert.Equal("species.elf/traits/0", Assert.Single(
            sense.GetProperty("sourceAttributions").EnumerateArray())
            .GetProperty("detail").GetString());
        Assert.Equal(30, factory.Native.LastBaseWalkSpeed);
        // The mixed projection is not incorrectly passed through the
        // direct-only first-party reconstruction reviewer.
        Assert.Equal(0, factory.Native.OriginPreviewCalls);
    }

    [Fact]
    public async Task ChangedRulesetWithholdsMixedOriginMovementAndVision()
    {
        using var factory = new PresentationFactory {
            Native = new NativeGateway { ReportedFingerprint = new string('b', 64) }
        };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialized = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        using (var ability = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/ability-scores/strength",
            new { score = 12 }))
            Assert.Equal(HttpStatusCode.OK, ability.StatusCode);
        await factory.CommitMixedOriginForPresentationTestAsync(id);

        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("partial", result.GetProperty("mechanicsStatus").GetString());
        var mechanics = result.GetProperty("mechanics");
        Assert.False(mechanics.TryGetProperty("movement", out _));
        Assert.False(mechanics.TryGetProperty("senses", out _));
        Assert.False(mechanics.TryGetProperty("characterMetadata", out _));
        Assert.Null(factory.Native.LastBaseWalkSpeed);
        Assert.Equal(0, factory.Native.OriginPreviewCalls);
    }

    [Fact]
    public async Task SavedAbilityIsReadThroughNativeProjectorWithoutLegacyMechanicsCalls()
    {
        using var factory = new PresentationFactory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialize = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
        using (var setAbility = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/ability-scores/strength", new { score = 15 }))
            Assert.Equal(HttpStatusCode.OK, setAbility.StatusCode);

        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("partial", json.GetProperty("mechanicsStatus").GetString());
        var strength = Assert.Single(json.GetProperty("mechanics")
            .GetProperty("abilityValues").EnumerateArray());
        Assert.Equal("strength", strength.GetProperty("key").GetString());
        Assert.Equal(15, strength.GetProperty("effectiveValue").GetInt32());
        Assert.Equal(4, factory.Native.Calls); // Ruleset, Skill, Competency, projection.
        Assert.Equal(15, factory.Native.LastAbilityScore);
        Assert.Null(factory.Native.LastClassId);
    }

    [Fact]
    public async Task NativeClassSelectionKeepsNativeIdAndRendersVerifiedLabel()
    {
        using var factory = new PresentationFactory();
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialize = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
        using (var setClass = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/starting-class", new { conceptKey = "class.warlock" }))
            Assert.Equal(HttpStatusCode.OK, setClass.StatusCode);

        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var occurrence = Assert.Single(json.GetProperty("advancement")
            .GetProperty("occurrences").EnumerateArray());
        Assert.Equal("class.warlock", occurrence.GetProperty("conceptKey").GetString());
        Assert.Equal("Warlock", occurrence.GetProperty("displayName").GetString());
        Assert.Equal("class.warlock", factory.Native.LastClassId);
    }

    [Fact]
    public async Task UnknownNativeClassDoesNotGenerateClassBenefitsOrRewriteSelection()
    {
        using var factory = new PresentationFactory { Native = new NativeGateway { HasWarlock = false } };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialize = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
        using (var setClass = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/starting-class", new { conceptKey = "class.warlock" }))
            Assert.Equal(HttpStatusCode.OK, setClass.StatusCode);

        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("unavailable", json.GetProperty("mechanicsStatus").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("mechanics").ValueKind);
        Assert.Equal("class.warlock", json.GetProperty("advancement")
            .GetProperty("occurrences")[0].GetProperty("conceptKey").GetString());
        Assert.Null(factory.Native.LastClassId);
    }

    [Fact]
    public async Task RulesCoreOutageProducesVisibleUnavailableState()
    {
        using var factory = new PresentationFactory { Native = new NativeGateway { Throw = true } };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialize = await factory.SendHostedAsync(HttpMethod.Post,
            $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
        using (var setAbility = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/ability-scores/strength", new { score = 15 }))
            Assert.Equal(HttpStatusCode.OK, setAbility.StatusCode);

        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("unavailable", json.GetProperty("mechanicsStatus").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("mechanics").ValueKind);
    }

    [Fact]
    public async Task UnauthorizedCharactersAreNotExposedThroughNativeProjection()
    {
        using var factory = new PresentationFactory();
        var id = Guid.NewGuid();
        using var response = await factory.SendHostedAsync(HttpMethod.Get,
            $"/api/characters/{id:D}/presentation");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, factory.Native.Calls);
    }

    [Fact]
    public async Task OrdinaryArmorSignerUsesPersistedFoundationalSelectionsAndRejectsChangedChoices()
    {
        var key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        using var factory = new PresentationFactory
        {
            ArmorSigningKey = Convert.ToBase64String(key),
            Native = new NativeGateway { EnableArmorSigning = true }
        };
        var id = Guid.NewGuid();
        factory.Context = Context(new ToolHostCharacterContext(id, "Tester", "Active", null, []));
        using (var initialized = await factory.SendHostedAsync(HttpMethod.Post, $"/api/characters/{id:D}/sheet"))
            Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        using (var startingClass = await factory.SendHostedAsync(HttpMethod.Put,
            $"/api/characters/{id:D}/build/starting-class", new { conceptKey = "class.warlock" }))
            Assert.Equal(HttpStatusCode.OK, startingClass.StatusCode);
        await factory.CommitOriginForPresentationTestAsync(id);

        const string ruleset = "first-party-001";
        var fingerprint = new string('a', 64);
        var wire = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var choices = new Dictionary<string, string[]>
        {
            ["upbringing.street-raised/street-raised-community-competency"] = ["cooking"],
            ["background.explorer/explorer-field-competency"] = ["inscription"]
        };
        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var store = setup.ServiceProvider.GetRequiredService<ICharacterLifeExperienceDraftStore>();
            var prior = await store.GetAsync(id, default);
            Assert.NotNull(prior);
            Assert.NotNull(await store.SaveAsync(id, prior.MutationRevision,
                "upbringing.street-raised", "background.explorer",
                JsonSerializer.Serialize(new LifeExperienceChoiceEvidence(ruleset, fingerprint, choices), wire),
                DateTimeOffset.UtcNow, default));
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var builds = services.GetRequiredService<ICharacterBuildStore>();
        var root = await builds.GetAsync(id, default);
        Assert.NotNull(root);
        var life = CharacterLifeExperienceDraftService.View(root, false);
        var track = Assert.Single(root.AdvancementEntries);
        var origin = await services.GetRequiredService<ICharacterAuthorizedOriginStore>().GetAsync(id, default);
        Assert.NotNull(origin);
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        var http = new DefaultHttpContext { RequestServices = services };
        // Exactly the same Site authentication context key used by the
        // hosted middleware; the owner access gateway is not substituted.
        http.Items["CharacterSheet.ToolHostAuthenticationContext"] = factory.Context;
        accessor.HttpContext = http;
        try
        {
            var authority = services.GetRequiredService<INativeOrdinaryArmorAuthority>();
            NativeClassDecisionPrimarySnapshot Input(IReadOnlyDictionary<string, string[]> selections) =>
                new(id, root.MutationRevision, origin.Revision, ruleset, fingerprint,
                    JsonSerializer.SerializeToElement(new
                    {
                        rulesetId = ruleset, fingerprint,
                        advancements = new[] { new { classId = track.RuleConceptKey,
                            occurrenceId = track.Id.ToString("D"), level = track.Level } },
                        savedLifeExperiences = new
                        {
                            life.UpbringingSelectionId, life.BackgroundSelectionId,
                            proposal = life.Proposal with { Selections = selections }
                        }
                    }, wire), false);
            var accepted = await authority.ResolveAsync(Input(choices), default);
            Assert.NotNull(accepted);
            var signed = Assert.IsType<JsonObject>(factory.Native.ArmorRequest?["ordinaryArmorEvidence"]);
            var bytes = Convert.FromBase64String(signed["payload"]!.GetValue<string>());
            Assert.Equal(Convert.ToHexStringLower(HMACSHA256.HashData(key, bytes)), signed["signature"]!.GetValue<string>());
            using var payload = JsonDocument.Parse(bytes);
            Assert.Equal(factory.Context.User.Id, payload.RootElement.GetProperty("actorId").GetString());
            Assert.Equal(root.MutationRevision, payload.RootElement.GetProperty("characterRevision").GetInt64());
            Assert.Equal("dorks-and-dice:ordinary-armor-training:v1", payload.RootElement.GetProperty("purpose").GetString());
            var altered = new Dictionary<string, string[]>(choices)
            {
                ["upbringing.street-raised/street-raised-community-competency"] = ["disguise"]
            };
            Assert.Null(await authority.ResolveAsync(Input(altered), default));
            Assert.Null(await authority.ResolveAsync(Input(choices) with { CharacterRevision = root.MutationRevision - 1 }, default));
            http.Items["CharacterSheet.ToolHostAuthenticationContext"] = Context();
            Assert.Null(await authority.ResolveAsync(Input(choices), default));
            Assert.Equal(1, factory.Native.ArmorCalls);
        }
        finally { accessor.HttpContext = null; }
    }

    private static ToolHostAuthenticationContext Context(params ToolHostCharacterContext[] characters) =>
        new(1, "character-sheet", "dorks-and-dice",
            new ToolHostUserContext(Guid.NewGuid().ToString("D"), "Owner"), [], [], characters);

    private sealed class PresentationFactory : WebApplicationFactory<Program>
    {
        private readonly PostgresTestDatabase _database = PostgresTestDatabase.Create();
        public ToolHostAuthenticationContext Context { get; set; } = Context();
        public NativeGateway Native { get; init; } = new();
        public string? ArmorSigningKey { get; init; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:CharacterSheet", _database.ConnectionString);
            if (ArmorSigningKey is not null)
                builder.UseSetting("CharacterAuthority:MagicSigningKey", ArmorSigningKey);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IToolHostAuthenticationClient>();
                services.AddSingleton<IToolHostAuthenticationClient>(new AuthenticationClient(this));
                services.RemoveAll<INativeRulesCoreGateway>();
                services.AddSingleton<INativeRulesCoreGateway>(Native);
            });
        }

        public async Task CommitOriginForPresentationTestAsync(Guid characterId)
        {
            await using var db = new CharacterSheetDbContext(_database.CreateOptions());
            await db.Database.MigrateAsync();
            var draft = await new PostgresCharacterOriginDraftStore(db)
                .SaveAsync(characterId, "first-party-001", "native-fixture",
                    """
                    {"id":"direct-orc","intent":0,
                     "method":{"ruleId":"rule.creature-origination","methodId":"biological"},
                     "contributors":[],"candidates":[],"manifestations":[],
                     "selectedSpeciesId":"species.orc"}
                    """, 0, DateTimeOffset.UtcNow);
            Assert.Equal(1, draft!.Revision);
            // A controlled internal test command bypasses live native
            // adjudication. This tests presentation behavior, not entitlement.
            var committed = await new PostgresCharacterAuthorizedOriginStore(db)
                .CommitVerifiedAsync(new VerifiedOriginPersistenceCommand(
                    characterId, "first-party-001", "native-fixture",
                    OrcOriginProfile,
                    0, 1, "construction:direct-orc",
                    "rule.creature-origination", "biological",
                    "first-party", "native-catalog:native-fixture",
                    DateTimeOffset.UtcNow));
            Assert.Equal(AuthorizedOriginStoreStatus.Applied, committed.Status);
        }

        /// <summary>
        /// Controlled stored state for presentation only. The real Core HTTP
        /// authorization and PostgreSQL audit are tested separately by the
        /// Phase 5 cross-repository acceptance workflow.
        /// </summary>
        public async Task CommitMixedOriginForPresentationTestAsync(Guid characterId)
        {
            await using var db = new CharacterSheetDbContext(_database.CreateOptions());
            await db.Database.MigrateAsync();
            const string fingerprint = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            var draft = await new PostgresCharacterOriginDraftStore(db).SaveAsync(
                characterId, "first-party-001", fingerprint,
                """
                {"id":"mixed-test","intent":1,
                 "method":{"ruleId":"rule.creature-origination","methodId":"biological"},
                 "contributors":[
                   {"id":"parent-one","role":{"kind":0},
                    "source":{"kind":0,"id":"species.human"}},
                   {"id":"parent-two","role":{"kind":0},
                    "source":{"kind":0,"id":"species.elf"}}],
                 "candidates":[],"manifestations":[]}
                """, 0, DateTimeOffset.UtcNow);
            Assert.Equal(1, draft!.Revision);

            var profile = JsonNode.Parse(OrcOriginProfile)!;
            profile["id"] = "origin:mixed-test";
            profile["proposalId"] = "mixed-test";
            profile["adjudication"]!["adjudication"] = 3;
            profile["history"]![0]!["id"] = "construction:mixed-test";
            foreach (var configuration in new[] { "underlying", "current" })
            {
                var state = profile[configuration]!;
                state["speciesId"] = "custom.human-elf";
                state["profileId"] = "origin:mixed-test";
                var grants = state["inherentGrants"]!.AsArray();
                for (var i = 0; i < grants.Count; i++)
                {
                    grants[i]!["identity"]!["occurrence"]!["source"]!["id"] =
                        i is 0 or 2 ? "species.human" : "species.elf";
                    // Mirror the exact selected native-offer IDs required
                    // by the approved mixed-Origin persistence contract.
                    grants[i]!["sourceCandidateIds"] = JsonSerializer.SerializeToNode(
                        new[] { "native-candidate-" + i });
                    grants[i]!["authorization"] = new JsonObject {
                        ["adjudication"] = 3, ["tableDecisionId"] = "candidate-" + i
                    };
                }
                grants[3]!["identity"]!["mechanicalDefinitionId"] =
                    "species.elf#trait:low-light-vision";
            }

            var projection = JsonNode.Parse("""
                {
                  "rulesetId":"first-party-001",
                  "fingerprint":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                  "intrinsics":{
                    "status":"resolved","previewOnly":true,"unresolvedSlots":[],
                    "creatureType":{"value":"humanoid","grantId":"grant:type",
                      "sourceId":"species.human","occurrencePath":"/creatureType"},
                    "size":{"value":"medium","grantId":"grant:size",
                      "sourceId":"species.elf","occurrencePath":"/size"},
                    "walkingSpeedFeet":{"value":30,"grantId":"grant:walk",
                      "sourceId":"species.human","occurrencePath":"/walkingSpeedFeet"}
                  },
                  "vision":{
                    "status":"resolved","previewOnly":true,"unresolvedReasons":[],
                    "lowLightVision":{"grantId":"grant:vision","sourceId":"species.elf",
                      "occurrencePath":"/traits/0","ruleId":"rule.low-light-vision",
                      "actualLightLevel":"dim","perceivedLightLevel":"bright"}
                  }
                }
                """)!;
            var dm = Guid.NewGuid();
            var campaign = Guid.NewGuid();
            const string evidence = "origin-dm:presentation-test";
            // Every committed grant must be justified by a matching
            // candidate decision; the custom Species identity requires its
            // own configuration decision. This is a local presentation fixture,
            // not an invented rule for universal inheritance.
            var decisions = new JsonArray();
            for (var i = 0; i < 4; i++)
            {
                decisions.Add(JsonSerializer.SerializeToNode(new
                {
                    id = "candidate-" + i,
                    authority = new {
                        actorId = dm.ToString("D"), authorizationEvidenceId = evidence
                    },
                    scope = new { kind = "campaign", id = campaign.ToString("D") },
                    target = new { kind = "candidate", id = "native-candidate-" + i },
                    effectiveOutcome = new { eligibility = "eligible" }
                }));
            }
            decisions.Add(JsonSerializer.SerializeToNode(new
            {
                id = "identity",
                authority = new {
                    actorId = dm.ToString("D"), authorizationEvidenceId = evidence
                },
                scope = new { kind = "campaign", id = campaign.ToString("D") },
                target = new { kind = "configuration", id = "mixed-test" },
                effectiveOutcome = new { speciesId = "custom.human-elf" }
            }));
            var saved = await new PostgresCharacterAuthorizedOriginStore(db)
                .CommitVerifiedAsync(new VerifiedOriginPersistenceCommand(
                    characterId, "first-party-001", fingerprint,
                    profile.ToJsonString(), 0, 1, "construction:mixed-test",
                    "rule.creature-origination", "biological", "campaign-dm",
                    evidence, DateTimeOffset.UtcNow,
                    dm, campaign, decisions.ToJsonString(),
                    projection.ToJsonString()));
            Assert.Equal(AuthorizedOriginStoreStatus.Applied, saved.Status);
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

        private sealed class AuthenticationClient(PresentationFactory factory)
            : IToolHostAuthenticationClient
        {
            public Task<ToolHostAuthenticationContext?> RedeemAsync(
                string ticket, string path, CancellationToken cancellationToken = default) =>
                Task.FromResult<ToolHostAuthenticationContext?>(factory.Context);
        }
    }

    private sealed class NativeGateway : INativeRulesCoreGateway
    {
        private static readonly string Fingerprint = new('a', 64);
        public bool HasWarlock { get; init; } = true;
        public string? ReportedFingerprint { get; init; }
        public bool Throw { get; init; }
        public int Calls { get; private set; }
        public int? LastAbilityScore { get; private set; }
        public string? LastClassId { get; private set; }
        public int? LastBaseWalkSpeed { get; private set; }
        public int OriginPreviewCalls { get; private set; }
        public bool EnableArmorSigning { get; init; }
        public int ArmorCalls { get; private set; }
        public JsonNode? ArmorRequest { get; private set; }

        public Task<JsonNode> ResolveNativeCharacterTrainingAsync(JsonElement request, CancellationToken token)
        {
            ArmorCalls++;
            ArmorRequest = JsonNode.Parse(request.GetRawText());
            return Task.FromResult<JsonNode>(new JsonObject { ["fixture"] = true });
        }

        public Task<JsonNode> GetNativeRulesetAsync(CancellationToken cancellationToken)
        {
            Calls++;
            if (Throw) throw new RulesCoreGatewayException("Fixture ruleset unavailable.");
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001",
                fingerprint = ReportedFingerprint ?? Fingerprint, capabilities = new {
                    characterProjection = true,
                    verifiedMagicPlanning = EnableArmorSigning ? "signed-owner-evidence-v1" : "unavailable"
                }
            })!);
        }

        public Task<JsonNode> SearchNativeOptionsAsync(
            string fingerprint, string category, string? query, int limit, int offset,
            CancellationToken cancellationToken)
        {
            Calls++;
            var options = category switch
            {
                "class" => HasWarlock ? new[] { new {
                    id = "class.warlock", name = "Warlock", kind = "class" } } : [],
                "skill" or "competency" => [],
                _ => throw new InvalidOperationException("Unexpected native catalog category.")
            };
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                rulesetId = "first-party-001", fingerprint = ReportedFingerprint ?? Fingerprint, options
            })!);
        }

        public Task<JsonNode> PreviewNativeOriginAsync(
            JsonElement request, CancellationToken cancellationToken)
        {
            OriginPreviewCalls++;
            if (Throw) throw new RulesCoreGatewayException("Fixture native Origin unavailable.");
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1,
                rulesetId = "first-party-001",
                fingerprint = ReportedFingerprint ?? Fingerprint,
                previewOnly = true,
                result = new {
                    status = 4,
                    issues = Array.Empty<object>(),
                    profile = JsonNode.Parse(OrcOriginProfile)
                },
                vision = new {
                    status = "resolved", previewOnly = true,
                    unresolvedReasons = Array.Empty<string>(),
                    lowLightVision = new {
                        grantId = "grant:vision",
                        sourceId = "species.orc",
                        occurrencePath = "/traits/0",
                        ruleId = "rule.low-light-vision",
                        actualLightLevel = "dim",
                        perceivedLightLevel = "bright"
                    }
                },
                intrinsics = new {
                    status = "resolved", previewOnly = true,
                    unresolvedSlots = Array.Empty<string>(),
                    creatureType = new {
                        value = "humanoid", grantId = "grant:type",
                        sourceId = "species.orc", occurrencePath = "/creatureType"
                    },
                    size = new {
                        value = "medium", grantId = "grant:size",
                        sourceId = "species.orc", occurrencePath = "/size"
                    },
                    walkingSpeedFeet = new {
                        value = 30, grantId = "grant:walk",
                        sourceId = "species.orc", occurrencePath = "/walkingSpeedFeet"
                    }
                }
            })!);
        }

        public Task<JsonNode> ProjectNativeCharacterAsync(
            JsonElement request, CancellationToken cancellationToken)
        {
            Calls++;
            var scores = request.GetProperty("abilityScores");
            LastAbilityScore = scores.TryGetProperty("strength", out var strength)
                ? strength.GetInt32() : null;
            var advancements = request.GetProperty("advancements").EnumerateArray().ToArray();
            LastClassId = advancements.Length == 0
                ? null : advancements[0].GetProperty("classId").GetString();
            LastBaseWalkSpeed = request.TryGetProperty("baseWalkSpeed", out var walk) &&
                walk.ValueKind == JsonValueKind.Number ? walk.GetInt32() : null;
            var values = new Dictionary<string, object>();
            if (LastBaseWalkSpeed is int baseWalk)
                values["movement.walk"] = new { status = "resolved", value = baseWalk };
            if (LastAbilityScore is int score)
            {
                values["ability.strength.score"] = new { status = "resolved", value = score };
                values["ability.strength.modifier"] = new {
                    status = "resolved", value = (score - 10) / 2 };
            }
            return Task.FromResult(JsonSerializer.SerializeToNode(new {
                contractVersion = 1, rulesetId = "first-party-001",
                fingerprint = ReportedFingerprint ?? Fingerprint, status = "partial", values,
                issues = new[] { new { code = "unresolved-input" } },
                requiredChoices = Array.Empty<string>()
            })!);
        }

        public Task<JsonNode> EvaluateNativeAdvancementAsync(
            JsonElement request, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Not used by native presentation.");
    }
}
