#if PILLAR2_PHASE5_ORIGIN
extern alias CoreHost;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;
using CharacterSheet.Infrastructure.Persistence;
using CharacterSheet.Web;
using Npgsql;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RulesCore.Content;
using RulesCore.Mechanics;
using CoreApplication = CoreHost::RulesCore.Host.RulesCoreApplication;
using CoreTicketValidator = CoreHost::RulesCore.Host.CharacterSheetMechanicsTicketValidator;

namespace CharacterSheet.IntegrationTests;

/// <summary>
/// Real cross-repository Rules Core Host HTTP evaluation plus actual PostgreSQL
/// Character Sheet transactions. Site actor/DM scope is supplied by a test
/// identity provider; Site's real ticket projection is verified separately in
/// its own integration tests. No mocked Authorized mechanics result is used.
/// </summary>
public sealed class MixedOriginCrossRepositoryPersistenceTests
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static readonly Guid Actor = Guid.Parse("b989ec77-e740-4412-87ab-fcd5c1049bcb");
    private static readonly Guid Campaign = Guid.Parse("55c09072-f61d-4c90-9d62-69e24398a881");
    private const string HumanElf = """
        {
          "id":"human-elf","intent":1,
          "method":{"ruleId":"rule.creature-origination","methodId":"biological"},
          "contributors":[
            {"id":"parent-one","role":{"kind":0},
             "source":{"kind":0,"id":"species.human"}},
            {"id":"parent-two","role":{"kind":0},
             "source":{"kind":0,"id":"species.elf"}}
          ],
          "candidates":[],"manifestations":[],
          "selectedSpeciesId":null,"selectedAncestryId":null
        }
        """;

#if FUNCTIONAL_B_ESTABLISHMENT
    [Fact]
    public async Task FunctionalB_CommittedBiologicalPresentationReplaysExactNativeTremorsense()
    {
        await using var core = await RealCore.StartAsync();
        var native = new HttpNativeGateway(core.Client);
        var characterId = Guid.NewGuid();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var draft = new NativeOriginProposal("sheet-native-tremorsense", NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [new("dwarf", new(NativeOriginInputKind.BiologicalParent),
                new(NativeOriginSourceKind.Native, "species.dwarf")),
             new("human", new(NativeOriginInputKind.BiologicalParent),
                new(NativeOriginSourceKind.Native, "species.human"))], [], []);
        Task<JsonNode> Evaluate(NativeOriginProposal proposal) =>
            native.PreviewVerifiedBiologicalOriginAsync(JsonSerializer.SerializeToElement(new
            {
                characterId, rulesetId = catalog.RulesetId, fingerprint = catalog.Fingerprint, proposal
            }, Wire), CancellationToken.None);
        var discovery = await Evaluate(draft);
        var candidates = discovery["result"]!["evaluatedProposal"]!["candidates"]!
            .Deserialize<NativeOriginCandidate[]>(Wire)!;
        var foundation = candidates.Where(x => x.ContributorId == "dwarf" &&
            x.Identity.IntrinsicSlotId is "creatureType" or "size" or "walkingSpeedFeet").ToArray();
        Assert.Equal(3, foundation.Length);
        var tremor = Assert.Single(candidates, x => x.ContributorId == "dwarf" &&
            x.Identity.MechanicalDefinitionId == "trait.stonebound-tremorsense");
        var selected = draft with
        {
            Manifestations = [..foundation.Select((x, i) =>
                new NativeOriginManifestation("foundation-" + i, x.Id, SelectedValue: x.OfferedValue)),
                new("stonebound-sense", tremor.Id)],
            BiologicalTransmission = new(foundation.Append(tremor).Select(x => x.Id).ToArray())
        };
        var verified = await Evaluate(selected);
        Assert.Equal((int)NativeOriginConstructionStatus.Authorized, verified["result"]!["status"]!.GetValue<int>());
        var stored = verified["result"]!["profile"]!.ToJsonString();
        var proposal = JsonSerializer.SerializeToElement(selected, Wire);

        var replay = await CharacterPresentationService.ReevaluateCommittedBiologicalAsync(native,
            characterId, catalog.RulesetId, 1, stored, proposal, CancellationToken.None);
        var sense = Assert.Single(replay!.Tremorsense!);
        Assert.Equal(60, sense.RangeFeet);
        Assert.Equal("stone", Assert.Single(sense.ContactMaterials));
        Assert.Equal("bonus-action", sense.Activation);

        var altered = JsonNode.Parse(stored)!;
        altered["current"]!["inherentGrants"] = new JsonArray();
        Assert.Null(await CharacterPresentationService.ReevaluateCommittedBiologicalAsync(native,
            characterId, catalog.RulesetId, 1, altered.ToJsonString(), proposal, CancellationToken.None));
    }

#endif

    [Theory]
    [InlineData("species.orc", null, null)]
    [InlineData("species.dwarf", null, "stone")]
    [InlineData("species.gnome", "ancestry.gnome.rock", "earth,stone")]
    [InlineData("species.elf", "ancestry.elf.drow", null)]
    [InlineData("species.goliath", "ancestry.goliath.stone", null)]
    public async Task DirectOriginReviewReplaysRealNativeProfileAndSensesWithoutGrantingInheritance(
        string speciesId, string? ancestryId, string? expectedContact)
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var native = new HttpNativeGateway(core.Client);
        var childId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var fingerprint = core.App.Services.GetRequiredService<NativeCatalogStore>()
            .Snapshot!.Fingerprint;
        const string proposalId = "real-direct-parent";
        var proposal = new NativeOriginProposal(proposalId, NativeOriginIntent.Direct,
            new("rule.creature-origination", "biological"), [], [], [],
            SelectedSpeciesId: speciesId, SelectedAncestryId: ancestryId);
        Task<JsonNode> Evaluate(NativeOriginProposal draft) => native.PreviewNativeOriginAsync(
            JsonSerializer.SerializeToElement(new
            {
                rulesetId = "first-party-001", fingerprint, proposal = draft
            }, Wire), CancellationToken.None);
        var preview = await Evaluate(proposal);
        if (ancestryId is not null)
        {
            var candidates = preview["result"]!["evaluatedProposal"]!["candidates"]!
                .Deserialize<NativeOriginCandidate[]>(Wire)!;
            var choices = new List<NativeOriginManifestation>();
            foreach (var candidate in candidates.Where(c =>
                c.Identity.IntrinsicSlotId == "spellcastingAbility" ||
                c.Identity.MechanicalDefinitionId is "trait.natural-trickster" or "trait.ancestral-aptitude"))
            {
                var choice = Assert.Single(candidate.RequiredChoices!);
                var option = candidate.Identity.MechanicalDefinitionId switch
                {
                    "trait.ancestral-aptitude" => "strength",
                    "trait.natural-trickster" => "silent-image",
                    _ => ancestryId == "ancestry.elf.drow" ? "charisma" : "intelligence"
                };
                choices.Add(new("selection:" + candidate.Id, candidate.Id,
                    Choices: [new(choice.Id, [option])]));
            }
            proposal = proposal with { Manifestations = choices };
            preview = await Evaluate(proposal);
        }

        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        var roots = new PostgresCharacterSheetStore(db);
        await roots.GetOrCreateAsync(childId);
        await roots.GetOrCreateAsync(parentId);
        var savedDraft = await new PostgresCharacterOriginDraftStore(db).SaveAsync(
            parentId, "first-party-001", fingerprint, JsonSerializer.Serialize(proposal, Wire), 0,
            DateTimeOffset.UtcNow);
        Assert.NotNull(savedDraft);
        Assert.True(preview["result"]?["status"]?.GetValue<int>() == 4,
            preview["result"]?["issues"]?.ToJsonString());
        Assert.Empty(preview["result"]?["issues"]?.AsArray() ??
            throw new InvalidOperationException("No real Core issues array."));
        var profileJson = preview["result"]?["profile"]?.ToJsonString() ??
            throw new InvalidOperationException("Real Core omitted the profile.");
        var origins = new PostgresCharacterAuthorizedOriginStore(db);
        var stored = await origins.CommitVerifiedAsync(new(
            parentId, "first-party-001", fingerprint, profileJson,
            0, savedDraft.Revision, "construction:" + proposalId,
            "rule.creature-origination", "biological",
            "first-party", "native-catalog:" + fingerprint,
            DateTimeOffset.UtcNow));
        Assert.Equal(AuthorizedOriginStoreStatus.Applied, stored.Status);

        CharacterOriginParentNativeReviewService MakeParentReader(bool allowParent)
        {
            var site = new OwnerScopedParentAccess(childId, parentId, allowParent);
            var snapshot = new CharacterOriginParentSnapshotService(site,
                new PostgresCharacterBuildStore(db), origins);
            return new(snapshot, origins,
                new PostgresCharacterOriginDraftStore(db), native);
        }

        // Even a real individual Origin cannot be inspected without an
        // independent Site owner check for both the child and parent IDs.
        var forbidden = await MakeParentReader(false).ReviewAsync(childId, parentId);
        Assert.Equal(CharacterOriginParentNativeReviewStatus.NotFoundOrNotOwned,
            forbidden.Status);
        Assert.Null(forbidden.VerifiedInitialProfile);

        var verified = await MakeParentReader(true).ReviewAsync(childId, parentId);
        Assert.Equal(CharacterOriginParentNativeReviewStatus.Ready, verified.Status);
        Assert.Equal(fingerprint, verified.Review?.LatestNativeFingerprint);
        Assert.NotNull(verified.VerifiedInitialProfile);
        using var original = JsonDocument.Parse(profileJson);
        Assert.True(JsonElement.DeepEquals(original.RootElement,
            verified.VerifiedInitialProfile!.Value));
        var underlying = verified.VerifiedInitialProfile.Value
            .GetProperty("underlying");
        Assert.Equal(speciesId, underlying.GetProperty("speciesId").GetString());
        Assert.True(underlying.GetProperty("inherentGrants").GetArrayLength() > 0);
        Assert.True(JsonElement.DeepEquals(underlying,
            verified.VerifiedInitialProfile.Value.GetProperty("current")));

        var tremorsense = VerifiedOriginTremorsenseReader.Read(
            verified.EvaluatedTremorsense, profileJson);
        if (expectedContact is null)
            Assert.Null(tremorsense);
        else
        {
            var sense = Assert.Single(tremorsense!);
            Assert.Equal(60, sense.RangeFeet);
            Assert.Equal(10, sense.DurationMinutes);
            Assert.Equal("bonus-action", sense.Activation);
            Assert.Equal(expectedContact.Split(','), sense.ContactMaterials);
            Assert.Equal(ancestryId ?? speciesId, sense.SourceId);
        }

        var ownSite = new OwnerScopedParentAccess(childId, parentId, allowParent: true);
        var buildStore = new PostgresCharacterBuildStore(db);
        var sheet = new CharacterPresentationService(
            new CharacterBuildService(ownSite, buildStore, TimeProvider.System),
            new CharacterStateService(ownSite, new PostgresCharacterStateStore(db), TimeProvider.System),
            new CharacterOriginStateService(ownSite, buildStore, origins),
            MakeParentReader(true), native);
        var presentation = await sheet.GetAsync(parentId);
        Assert.Equal(CharacterPresentationAccessStatus.Ready, presentation.Status);
        var darkvisionCard = presentation.View?.Mechanics?.Senses?
            .SingleOrDefault(x => x.Key == "sense.darkvision");
        if (speciesId == "species.dwarf")
        {
            Assert.Equal("60 ft", Assert.IsType<string>(darkvisionCard!.EffectiveValue));
            Assert.Contains("species.dwarf", Assert.Single(darkvisionCard.SourceAttributions!).Detail);
        }
        else if (ancestryId == "ancestry.elf.drow")
        {
            Assert.Equal("120 ft; Sunlight Sensitivity in direct, unprotected sunlight",
                Assert.IsType<string>(darkvisionCard!.EffectiveValue));
            Assert.Contains("ancestry.elf.drow", Assert.Single(darkvisionCard.SourceAttributions!).Detail);
        }
        else Assert.Null(darkvisionCard);

        if (ancestryId == "ancestry.goliath.stone")
        {
            var build = Assert.IsType<CharacterSheetRoot>(await buildStore.SetStartingClassAsync(
                parentId, "class.warlock", DateTimeOffset.UtcNow));
            var classId = Assert.Single(build.AdvancementEntries, a => a.Kind == CharacterAdvancementKind.Class).Id;
            async Task<CalculatedMechanicalValuePresentationView?> SenseAt(int level)
            {
                Assert.NotNull(await buildStore.SetAdvancementLevelAsync(
                    parentId, classId, level, DateTimeOffset.UtcNow));
                // Read the persisted build and Origin through the actual
                // presentation service, which obtains verified level from Core.
                var next = await sheet.GetAsync(parentId);
                Assert.Equal(CharacterPresentationAccessStatus.Ready, next.Status);
                Assert.NotNull(next.View?.Mechanics);
                return next.View!.Mechanics!.Senses?.SingleOrDefault(s => s.Key == "sense.darkvision");
            }

            Assert.Null(await SenseAt(3));
            var unlocked = Assert.IsType<CalculatedMechanicalValuePresentationView>(await SenseAt(4));
            Assert.Equal("60 ft", unlocked.EffectiveValue);
            Assert.Contains("ancestry.goliath.stone", Assert.Single(unlocked.SourceAttributions!).Detail);
            Assert.Null(await SenseAt(3));
        }
        var card = presentation.View?.Mechanics?.Senses?
            .Where(x => x.Key.StartsWith("sense.tremorsense:", StringComparison.Ordinal)).ToArray() ?? [];
        if (expectedContact is null)
            Assert.Empty(card);
        else
        {
            var senseItem = Assert.Single(card);
            Assert.Contains("60 ft for 10 min", Assert.IsType<string>(senseItem.EffectiveValue));
            Assert.Contains(expectedContact.Replace(",", " or ", StringComparison.Ordinal),
                Assert.IsType<string>(senseItem.EffectiveValue));
        }

        // This verified request-local material is never a public parent
        // profile download, mixed contributor, or inheritance ruling.
        var serialized = JsonSerializer.Serialize(verified);
        Assert.DoesNotContain("VerifiedInitialProfile", serialized);
        Assert.DoesNotContain("underlying", serialized);
        Assert.DoesNotContain("inherentGrants", serialized);
        Assert.DoesNotContain(speciesId, serialized);
        Assert.DoesNotContain("EvaluatedTremorsense", serialized);
    }

    [Fact]
    public async Task ThreeDistinctOwnerVisibleParentsAlignWithRealNativeSourceWithoutInheritance()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var native = new HttpNativeGateway(core.Client);
        var fingerprint = core.App.Services.GetRequiredService<NativeCatalogStore>()
            .Snapshot!.Fingerprint;
        var childId = Guid.NewGuid();
        // Three inputs intentionally demonstrate that source inspection does
        // not impose the two-parent limit of the DM Human–Elf example.
        var parents = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();

        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        var roots = new PostgresCharacterSheetStore(db);
        await roots.GetOrCreateAsync(childId);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        var origins = new PostgresCharacterAuthorizedOriginStore(db);

        for (var i = 0; i < parents.Length; i++)
        {
            var parentId = parents[i];
            await roots.GetOrCreateAsync(parentId);
            var proposalId = "verified-orc-parent-" + i;
            var directProposal = JsonSerializer.Serialize(new
            {
                id = proposalId,
                intent = 0,
                method = new { ruleId = "rule.creature-origination", methodId = "biological" },
                contributors = Array.Empty<object>(),
                candidates = Array.Empty<object>(),
                manifestations = Array.Empty<object>(),
                selectedSpeciesId = "species.orc",
                selectedAncestryId = (string?)null
            }, Wire);
            var parentDraft = await drafts.SaveAsync(parentId,
                "first-party-001", fingerprint, directProposal, 0, DateTimeOffset.UtcNow);
            Assert.NotNull(parentDraft);
            using var parsed = JsonDocument.Parse(directProposal);
            var actual = await native.PreviewNativeOriginAsync(
                JsonSerializer.SerializeToElement(new
                {
                    rulesetId = "first-party-001", fingerprint,
                    proposal = parsed.RootElement
                }, Wire), CancellationToken.None);
            Assert.Equal(4, actual["result"]?["status"]?.GetValue<int>());
            var profileJson = actual["result"]?["profile"]?.ToJsonString() ??
                throw new InvalidOperationException("Native Core returned no parent profile.");
            var committed = await origins.CommitVerifiedAsync(new(
                parentId, "first-party-001", fingerprint, profileJson,
                0, parentDraft.Revision, "construction:" + proposalId,
                "rule.creature-origination", "biological",
                "first-party", "native-catalog:" + fingerprint,
                DateTimeOffset.UtcNow));
            Assert.Equal(AuthorizedOriginStoreStatus.Applied, committed.Status);
        }

        string MixedDraft(string thirdSource) => JsonSerializer.Serialize(new
        {
            id = "three-parent-source-inspection",
            intent = 1,
            method = new { ruleId = "rule.creature-origination", methodId = "biological" },
            contributors = parents.Select((_, index) => new
            {
                id = "parent-" + index,
                role = new { kind = 0 },
                source = new
                {
                    kind = 0,
                    id = index == 2 ? thirdSource : "species.orc"
                }
            }).ToArray(),
            candidates = Array.Empty<object>(),
            manifestations = Array.Empty<object>(),
            selectedSpeciesId = (string?)null,
            selectedAncestryId = (string?)null
        }, Wire);

        var saved = await drafts.SaveAsync(childId, "first-party-001",
            fingerprint, MixedDraft("species.orc"), 0, DateTimeOffset.UtcNow);
        Assert.NotNull(saved);
        var bindings = parents.Select((id, index) =>
            new CharacterOriginParentSourceBinding("parent-" + index, id)).ToArray();

        CharacterOriginParentSourceAlignmentService Reader(params Guid[] allowedParents) =>
            ReaderWith(new MultipleOwnerParentAccess(childId, allowedParents), native);

        CharacterOriginParentSourceAlignmentService ReaderWith(
            ISiteCharacterAccessGateway access, INativeRulesCoreGateway nativeGateway)
        {
            var builds = new PostgresCharacterBuildStore(db);
            var nativeReader = new CharacterOriginParentNativeReviewService(
                new CharacterOriginParentSnapshotService(access, builds, origins),
                origins, drafts, nativeGateway);
            return new(access, builds, drafts, origins, nativeReader);
        }

        // Parent 2 is unowned in this Site context. It must not be read simply
        // because its ID appears in an otherwise owner-visible child draft.
        var denied = await Reader(parents[0], parents[1]).ReviewAsync(
            childId, 1, bindings);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.NotFoundOrNotOwned,
            denied.Status);
        Assert.Null(denied.VerifiedSources);

        var reader = Reader(parents);
        var stale = await reader.ReviewAsync(childId, 2, bindings);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.DraftRevisionConflict,
            stale.Status);
        var duplicate = await reader.ReviewAsync(childId, 1,
            [bindings[0], bindings[0], bindings[2]]);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.InvalidBindings,
            duplicate.Status);
        var invented = await reader.ReviewAsync(childId, 1,
            [bindings[0], bindings[1], new("not-a-contributor", parents[2])]);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.InvalidBindings,
            invented.Status);

        var verified = await reader.ReviewAsync(childId, 1, bindings);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.Ready,
            verified.Status);
        Assert.Equal(1, verified.DraftRevision);
        Assert.Equal(3, verified.Matches?.Count);
        Assert.Equal(3, verified.VerifiedSources?.Count);
        Assert.All(verified.Matches!, match =>
        {
            Assert.Equal("species.orc", match.NativeSourceId);
            Assert.Equal(1, match.ParentOriginRevision);
        });
        Assert.All(verified.VerifiedSources!, source =>
        {
            var underlying = source.VerifiedInitialProfile.GetProperty("underlying");
            Assert.Equal("species.orc", underlying.GetProperty("speciesId").GetString());
            Assert.NotEmpty(underlying.GetProperty("inherentGrants").EnumerateArray());
        });
        var publicJson = JsonSerializer.Serialize(verified, Wire);
        Assert.DoesNotContain("verifiedSources", publicJson);
        Assert.DoesNotContain("verifiedInitialProfile", publicJson);
        Assert.DoesNotContain("underlying", publicJson);
        Assert.DoesNotContain("inherentGrants", publicJson);

        // A Site ownership decision can be withdrawn between separate native
        // parent evaluations; previous snapshots must not confer lasting access.
        // Initial child check + 2 per parent = 7 checks before final recheck.
        var revoked = await ReaderWith(
            new OwnerRevokedBeforeFinalSourceReturn(childId, parents, parents[0], 7),
            native).ReviewAsync(childId, 1, bindings);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.NotFoundOrNotOwned,
            revoked.Status);
        Assert.Null(revoked.VerifiedSources);

        // Parent 0 may have changed during the native HTTP evaluation of
        // parent 1, even while its own revision/profile bytes stayed constant.
        // Mutating a historical receipt in-place is database tampering, not an
        // allowed edit path; the inspection must nevertheless refuse it.
        var receiptTamper = new HttpNativeGateway(core.Client,
            afterPreview: async count =>
            {
                if (count != 2) return;
                await using var other = new CharacterSheetDbContext(
                    database.CreateOptions());
                var affected = await other.Database.ExecuteSqlRawAsync(
                    "UPDATE character_origin_event_receipts SET \"AuthorizationEvidenceId\" = {0} WHERE \"CharacterId\" = {1}",
                    "native-catalog:tampered", parents[0]);
                Assert.Equal(1, affected);
            });
        var changedReceipt = await ReaderWith(
            new MultipleOwnerParentAccess(childId, parents), receiptTamper)
            .ReviewAsync(childId, 1, bindings);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.ConcurrentSourceChange,
            changedReceipt.Status);
        Assert.Null(changedReceipt.VerifiedSources);

        // Restore only the fixture, then mutate the source draft JSON without
        // incrementing its revision or UpdatedAt. A different source proposal
        // can not be accepted merely because the profile is unchanged.
        var repaired = await db.Database.ExecuteSqlRawAsync(
            "UPDATE character_origin_event_receipts SET \"AuthorizationEvidenceId\" = {0} WHERE \"CharacterId\" = {1}",
            "native-catalog:" + fingerprint, parents[0]);
        Assert.Equal(1, repaired);

        var draftTamper = new HttpNativeGateway(core.Client,
            afterPreview: async count =>
            {
                if (count != 2) return;
                await using var other = new CharacterSheetDbContext(
                    database.CreateOptions());
                var affected = await other.Database.ExecuteSqlRawAsync(
                    "UPDATE character_origin_drafts SET \"ProposalJson\" = jsonb_set(\"ProposalJson\", '{{id}}', to_jsonb({0}::text), true) WHERE \"CharacterId\" = {1}",
                    "tampered-parent-proposal-id", parents[0]);
                Assert.Equal(1, affected);
            });
        var changedSourceDraft = await ReaderWith(
            new MultipleOwnerParentAccess(childId, parents), draftTamper)
            .ReviewAsync(childId, 1, bindings);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.ConcurrentSourceChange,
            changedSourceDraft.Status);
        Assert.Null(changedSourceDraft.VerifiedSources);

        // Reset the in-place corruption before independently exercising a
        // legitimate parent-vs-child native source ID mismatch.
        var repairedDraft = await db.Database.ExecuteSqlRawAsync(
            "UPDATE character_origin_drafts SET \"ProposalJson\" = jsonb_set(\"ProposalJson\", '{{id}}', to_jsonb({0}::text), true) WHERE \"CharacterId\" = {1}",
            "verified-orc-parent-0", parents[0]);
        Assert.Equal(1, repairedDraft);

        var changed = await drafts.SaveAsync(childId, "first-party-001",
            fingerprint, MixedDraft("species.elf"), 1, DateTimeOffset.UtcNow);
        Assert.Equal(2, changed?.Revision);
        var mismatch = await reader.ReviewAsync(childId, 2, bindings);
        Assert.Equal(CharacterOriginParentSourceAlignmentStatus.ParentSourceMismatch,
            mismatch.Status);
        Assert.Null(mismatch.VerifiedSources);
        Assert.Null(await origins.GetAsync(childId));
        Assert.Empty(await origins.GetEventsAsync(childId));
    }

    [Fact]
    public async Task SiteScopedHumanElfApprovalEvaluatesPersistsAndReloadsRealNativeGrants()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var characterId = Guid.NewGuid();
        var native = new HttpNativeGateway(core.Client);
        var fingerprint = core.App.Services.GetRequiredService<NativeCatalogStore>()
            .Snapshot!.Fingerprint;

        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            await db.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
            var draft = await new PostgresCharacterOriginDraftStore(db).SaveAsync(
                characterId, "first-party-001", fingerprint,
                HumanElf, 0, DateTimeOffset.UtcNow);
            Assert.NotNull(draft);
            Assert.Equal(1, draft.Revision);

            var selected = await FiveNativeHumanElfOffers(native, fingerprint);
            var service = Service(db, native, allow: true);
            var denied = await Service(db, native, allow: false).ApplyAsync(
                characterId, Campaign, 1, selected);
            Assert.Equal(CharacterOriginMixedActivationStatus.DmScopeDenied,
                denied.Status);
            Assert.Null(await new PostgresCharacterAuthorizedOriginStore(db)
                .GetAsync(characterId));

            var stale = await service.ApplyAsync(
                characterId, Campaign, 0, selected);
            Assert.Equal(CharacterOriginMixedActivationStatus.InvalidSelection,
                stale.Status);

            var forged = await service.ApplyAsync(
                characterId, Campaign, 1, ["made-up-candidate"]);
            Assert.Equal(CharacterOriginMixedActivationStatus.InvalidSelection,
                forged.Status);
            Assert.Null(await new PostgresCharacterAuthorizedOriginStore(db)
                .GetAsync(characterId));

            var applied = await service.ApplyAsync(
                characterId, Campaign, 1, selected);
            Assert.Equal(CharacterOriginMixedActivationStatus.Applied, applied.Status);
            Assert.Equal(1, applied.Revision);

            var duplicate = await service.ApplyAsync(
                characterId, Campaign, 1, selected);
            Assert.Equal(CharacterOriginMixedActivationStatus.OriginAlreadyCommitted,
                duplicate.Status);
        }

        // A fresh DB context must recover all five actual native grants, the
        // construction event, actor, campaign and exact DM ruling outcomes.
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            var origins = new PostgresCharacterAuthorizedOriginStore(db);
            var saved = await origins.GetAsync(characterId);
            Assert.NotNull(saved);
            Assert.Equal(1, saved.Revision);
            Assert.Equal(fingerprint, saved.Fingerprint);
            Assert.NotNull(saved.EvaluatedProjectionJson);
            using var projection = JsonDocument.Parse(saved.EvaluatedProjectionJson);
            Assert.Equal(fingerprint, projection.RootElement.GetProperty("fingerprint")
                .GetString());
            var supportedScalars = VerifiedOriginIntrinsicReader.Read(
                projection.RootElement.GetProperty("intrinsics"), saved.ProfileJson);
            Assert.NotNull(supportedScalars);
            Assert.Equal("humanoid", supportedScalars.CreatureType);
            Assert.Equal("medium", supportedScalars.Size);
            Assert.Equal(30, supportedScalars.BaseWalkingSpeedFeet);
            Assert.NotNull(supportedScalars.SizeGrant);
            var supportedVision = VerifiedOriginVisionReader.Read(
                projection.RootElement.GetProperty("vision"), saved.ProfileJson);
            Assert.NotNull(supportedVision);
            Assert.Equal("species.elf", supportedVision.SourceId);
            Assert.Equal("/traits/0", supportedVision.OccurrencePath);
            Assert.Equal("dim", supportedVision.ActualLightLevel);
            Assert.Equal("bright", supportedVision.PerceivedLightLevel);
            using var profile = JsonDocument.Parse(saved.ProfileJson);
            // Actual approved Core evaluation must preserve its descriptive sidecar
            // separately from the persisted mechanical profile.
            var traitPresentation = projection.RootElement.GetProperty("traitPresentation");
            var currentDescriptions = traitPresentation.GetProperty("manifested").GetProperty("current");
            Assert.Contains(currentDescriptions.EnumerateArray(), entry =>
                entry.GetProperty("traitId").GetString() == "trait.low-light-vision" &&
                entry.GetProperty("descriptionPresentation").GetProperty("isResolved").GetBoolean());
            var features = EstablishedOriginFeatureReader.Read(profile.RootElement, traitPresentation);
            Assert.Contains(features, feature => feature.SourceConceptKey == "trait.low-light-vision" &&
                feature.Effects!.Any(effect => effect.Key == "description" && effect.Value.Contains("Dim Light")));
            Assert.Equal("custom.human-elf",
                profile.RootElement.GetProperty("underlying")
                    .GetProperty("speciesId").GetString());
            var grants = profile.RootElement.GetProperty("underlying")
                .GetProperty("inherentGrants").EnumerateArray().ToArray();
            Assert.Equal(5, grants.Length);
            Assert.Contains(grants, grant =>
                grant.GetProperty("identity").GetProperty("intrinsicSlotId")
                    .GetString() == "creatureType");
            Assert.Contains(grants, grant =>
                grant.GetProperty("identity").GetProperty("intrinsicSlotId")
                    .GetString() == "walkingSpeedFeet");
            var receipts = await origins.GetEventsAsync(characterId);
            var receipt = Assert.Single(receipts);
            Assert.Equal("construction:human-elf", receipt.EventId);
            Assert.Equal("campaign-dm", receipt.AuthorizationKind);
            Assert.Equal(Actor, receipt.ApprovalActorUserId);
            Assert.Equal(Campaign, receipt.ApprovalCampaignId);
            Assert.StartsWith("origin-dm:", receipt.AuthorizationEvidenceId);
            using var approved = JsonDocument.Parse(receipt.ApprovedDecisionsJson!);
            var decisions = approved.RootElement.EnumerateArray().ToArray();
            Assert.Equal(6, decisions.Length);
            // The stored profile and cached native projections are consumable
            // only with the current catalog and this exact immutable DM audit.
            var activeRuleset = JsonSerializer.SerializeToNode(new
            {
                rulesetId = saved.RulesetId,
                fingerprint = core.App.Services
                    .GetRequiredService<NativeCatalogStore>().Snapshot!.Fingerprint
            }, Wire)!;
            var verified = VerifiedCommittedMixedOriginReader.Read(
                saved, receipts, activeRuleset);
            Assert.NotNull(verified);
            Assert.Equal("humanoid", verified.Intrinsics.CreatureType);
            Assert.Equal("medium", verified.Intrinsics.Size);
            Assert.Equal(30, verified.Intrinsics.BaseWalkingSpeedFeet);
            Assert.Equal(saved.Revision, verified.CommittedRevision);
            Assert.NotNull(verified.Intrinsics.WalkingSpeedGrant);
            Assert.Equal("species.elf", verified.LowLightVision?.SourceId);
            Assert.Null(VerifiedCommittedMixedOriginReader.Read(
                saved, [], activeRuleset));

            // Audit metadata can match actor, campaign and event while the
            // recorded candidate targets or configuration ruling disagree
            // with the source grants in the committed profile. Reject both.
            CharacterOriginEventReceipt ReceiptWithAudit(string rulingJson) =>
                new(receipt.CharacterId, receipt.EventId, receipt.CommittedRevision,
                    receipt.MethodRuleId, receipt.MethodId, receipt.AuthorizationKind,
                    receipt.AuthorizationEvidenceId, receipt.CreatedAt,
                    receipt.ApprovalActorUserId, receipt.ApprovalCampaignId, rulingJson);
            var wrongCandidate = JsonNode.Parse(receipt.ApprovedDecisionsJson!)!.AsArray();
            wrongCandidate[0]!["target"]!["id"] = "unrelated-native-offer";
            Assert.Null(VerifiedCommittedMixedOriginReader.Read(
                saved, [ReceiptWithAudit(wrongCandidate.ToJsonString())], activeRuleset));
            var wrongConfiguration = JsonNode.Parse(receipt.ApprovedDecisionsJson!)!.AsArray();
            wrongConfiguration[wrongConfiguration.Count - 1]!["effectiveOutcome"]!["speciesId"] =
                "unapproved-hybrid";
            Assert.Null(VerifiedCommittedMixedOriginReader.Read(
                saved, [ReceiptWithAudit(wrongConfiguration.ToJsonString())], activeRuleset));
            var missingApproval = JsonNode.Parse(receipt.ApprovedDecisionsJson!)!.AsArray();
            missingApproval.RemoveAt(0);
            Assert.Null(VerifiedCommittedMixedOriginReader.Read(
                saved, [ReceiptWithAudit(missingApproval.ToJsonString())], activeRuleset));
            var changedDecisionId = JsonNode.Parse(receipt.ApprovedDecisionsJson!)!.AsArray();
            changedDecisionId[0]!["id"] = "unrelated-approval";
            Assert.Null(VerifiedCommittedMixedOriginReader.Read(
                saved, [ReceiptWithAudit(changedDecisionId.ToJsonString())], activeRuleset));

            activeRuleset["fingerprint"] = "rules-have-changed";
            Assert.Null(VerifiedCommittedMixedOriginReader.Read(
                saved, receipts, activeRuleset));
            Assert.All(decisions, decision =>
            {
                Assert.Equal(Actor.ToString("D"), decision.GetProperty("authority")
                    .GetProperty("actorId").GetString());
                Assert.Equal(Campaign.ToString("D"), decision.GetProperty("scope")
                    .GetProperty("id").GetString());
                Assert.Equal(receipt.AuthorizationEvidenceId,
                    decision.GetProperty("authority")
                        .GetProperty("authorizationEvidenceId").GetString());
            });
        }
    }

    [Fact]
    public async Task MixedOriginHttpReportsPersistenceFailureWithoutPartialAuthority()
    {
        // Exercise the real HTTP mapping, the real native Core evaluator and
        // PostgreSQL transaction behavior. Only Site's DM projection is a
        // scoped fixture; the separate Site tests cover actual delegation.
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var native = new HttpNativeGateway(core.Client);
        var fingerprint = core.App.Services.GetRequiredService<NativeCatalogStore>()
            .Snapshot!.Fingerprint;
        var existingId = Guid.NewGuid();
        var failingId = Guid.NewGuid();
        var selected = await FiveNativeHumanElfOffers(native, fingerprint);
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            await db.Database.MigrateAsync();
            foreach (var characterId in new[] { existingId, failingId })
            {
                await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
                Assert.NotNull(await new PostgresCharacterOriginDraftStore(db).SaveAsync(
                    characterId, "first-party-001", fingerprint, HumanElf,
                    0, DateTimeOffset.UtcNow));
            }
        }

        await using var host = await MixedOriginEndpointHost.StartAsync(
            database.ConnectionString, native);
        async Task<(HttpStatusCode Status, JsonElement Body)> Activate(
            HttpClient client, Guid characterId, long revision = 1)
        {
            using var response = await client.PostAsJsonAsync(
                $"/api/characters/{characterId:D}/origin/activate-mixed-approved",
                new { campaignId = Campaign, expectedDraftRevision = revision,
                    candidateIds = selected });
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(!string.IsNullOrWhiteSpace(body),
                $"Origin endpoint returned HTTP {(int)response.StatusCode} without JSON.");
            return (response.StatusCode, JsonDocument.Parse(body).RootElement.Clone());
        }

        var applied = await Activate(host.Client, existingId);
        Assert.Equal(HttpStatusCode.OK, applied.Status);
        Assert.Equal("applied", applied.Body.GetProperty("status").GetString());
        var duplicate = await Activate(host.Client, existingId);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.Status);
        Assert.Equal("origin_already_committed",
            duplicate.Body.GetProperty("error").GetString());
        var stale = await Activate(host.Client, failingId, 2);
        Assert.Equal(HttpStatusCode.Conflict, stale.Status);
        Assert.Equal("origin_draft_revision_conflict",
            stale.Body.GetProperty("error").GetString());

        // A backend exception after profile insertion begins must roll back
        // both rows. This nontransient database defect remains an opaque 500.
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION phase5_receipt_failure() RETURNS trigger
                    LANGUAGE plpgsql AS
                    'BEGIN
                        RAISE EXCEPTION ''fixture receipt failure''
                            USING ERRCODE = ''P0001'';
                    END;';
                CREATE TRIGGER phase5_receipt_failure BEFORE INSERT
                ON character_origin_event_receipts FOR EACH ROW
                EXECUTE FUNCTION phase5_receipt_failure();
                """);
        var unexpected = await Activate(host.Client, failingId);
        Assert.Equal(HttpStatusCode.InternalServerError, unexpected.Status);
        Assert.Equal("origin_activation_failed",
            unexpected.Body.GetProperty("error").GetString());
        Assert.DoesNotContain("fixture receipt failure",
            unexpected.Body.GetRawText(), StringComparison.Ordinal);

        // Change only the injected SQLSTATE to a provider-recognized transient
        // database failure, without disabling the transactional store.
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
            await db.Database.ExecuteSqlRawAsync("""
                CREATE OR REPLACE FUNCTION phase5_receipt_failure()
                RETURNS trigger LANGUAGE plpgsql AS
                    'BEGIN
                        RAISE EXCEPTION ''fixture transient receipt failure''
                            USING ERRCODE = ''57P01'';
                    END;';
                """);
        var transient = await Activate(host.Client, failingId);
        // Diagnostic assertions report only exception types and SQLSTATE,
        // never SQL text or server connection details.
        Assert.True(transient.Status == HttpStatusCode.ServiceUnavailable,
            "Expected structured HTTP 503; got " + (int)transient.Status +
            ". Server exception chain: " +
            string.Join(" | ", host.Logger.Exceptions.Select(Shape)));

        Assert.Equal("origin_persistence_unavailable",
            transient.Body.GetProperty("error").GetString());

        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            var origins = new PostgresCharacterAuthorizedOriginStore(db);
            Assert.Null(await origins.GetAsync(failingId));
            Assert.Empty(await origins.GetEventsAsync(failingId));
            Assert.Equal(1, (await origins.GetAsync(existingId))?.Revision);
            Assert.Single(await origins.GetEventsAsync(existingId));
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER phase5_receipt_failure ON character_origin_event_receipts;
                DROP FUNCTION phase5_receipt_failure();
                """);
        }

        // The same draft can be committed after the injected failure is
        // removed; the earlier original character remains untouched.
        var recovered = await Activate(host.Client, failingId);
        Assert.Equal(HttpStatusCode.OK, recovered.Status);
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            var origins = new PostgresCharacterAuthorizedOriginStore(db);
            Assert.Equal(1, (await origins.GetAsync(failingId))?.Revision);
            Assert.Single(await origins.GetEventsAsync(failingId));
            Assert.Equal(1, (await origins.GetAsync(existingId))?.Revision);
            Assert.Single(await origins.GetEventsAsync(existingId));
        }

        // A genuinely refused TCP connection before activation also maps to
        // 503, not an empty 500 or a misleading authorization denial.
        var refused = new NpgsqlConnectionStringBuilder(database.ConnectionString)
        {
            Host = "127.0.0.1", Port = 1, Timeout = 1, CommandTimeout = 1
        };
        await using var unavailableHost = await MixedOriginEndpointHost.StartAsync(
            refused.ConnectionString, native);
        var unavailable = await Activate(unavailableHost.Client, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.Status);
        Assert.Equal("origin_persistence_unavailable",
            unavailable.Body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task CurrentDmScopeIsCheckedAgainAfterReviewAndPastApprovalRemainsAudited()
    {
        // This exercises the service boundary with a revocable Site identity
        // projection. Site ticket issuance and membership storage have their
        // own integration tests; this is not a deployed two-account test.
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var characterId = Guid.NewGuid();
        var otherCharacterId = Guid.NewGuid();
        var native = new HttpNativeGateway(core.Client);
        var fingerprint = core.App.Services.GetRequiredService<NativeCatalogStore>()
            .Snapshot!.Fingerprint;

        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var draft = await new PostgresCharacterOriginDraftStore(db).SaveAsync(
            characterId, "first-party-001", fingerprint,
            HumanElf, 0, DateTimeOffset.UtcNow);
        Assert.Equal(1, draft?.Revision);

        var scope = new RevocableDmScope(characterId);
        var builds = new PostgresCharacterBuildStore(db);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        var origins = new PostgresCharacterAuthorizedOriginStore(db);
        var review = new CharacterOriginMixedReviewService(
            scope, builds, drafts, origins, native);
        var activation = new CharacterOriginMixedActivationService(
            scope, builds, drafts, origins, native, TimeProvider.System);

        // An authorized campaign role does not authorize a different target.
        Assert.Equal(CharacterOriginMixedReviewStatus.NotAuthorized,
            (await review.ReviewAsync(otherCharacterId, Campaign)).Status);
        Assert.Equal(CharacterOriginMixedActivationStatus.DmScopeDenied,
            (await activation.ApplyAsync(otherCharacterId, Campaign, 1, ["any"])).Status);

        var offered = await review.ReviewAsync(characterId, Campaign);
        Assert.Equal(CharacterOriginMixedReviewStatus.Ready, offered.Status);
        Assert.Equal(1, offered.DraftRevision);
        var selected = await FiveNativeHumanElfOffers(native, fingerprint);

        // Authorization at review does not become a reusable approval token.
        scope.Allow = false;
        Assert.Equal(CharacterOriginMixedReviewStatus.NotAuthorized,
            (await review.ReviewAsync(characterId, Campaign)).Status);
        Assert.Equal(CharacterOriginMixedActivationStatus.DmScopeDenied,
            (await activation.ApplyAsync(characterId, Campaign, 1, selected)).Status);
        Assert.Null(await origins.GetAsync(characterId));
        Assert.Empty(await origins.GetEventsAsync(characterId));

        // A fresh eligible DM scope can make the separate approval decision.
        scope.Allow = true;
        Assert.Equal(CharacterOriginMixedActivationStatus.Applied,
            (await activation.ApplyAsync(characterId, Campaign, 1, selected)).Status);
        var saved = await origins.GetAsync(characterId);
        Assert.NotNull(saved);
        Assert.Equal(1, saved.Revision);
        var receipt = Assert.Single(await origins.GetEventsAsync(characterId));
        Assert.Equal(Actor, receipt.ApprovalActorUserId);
        Assert.Equal(Campaign, receipt.ApprovalCampaignId);

        // Revocation blocks later requests without erasing valid history.
        scope.Allow = false;
        Assert.Equal(CharacterOriginMixedActivationStatus.DmScopeDenied,
            (await activation.ApplyAsync(characterId, Campaign, 1, selected)).Status);
        Assert.Equal(1, (await origins.GetAsync(characterId))?.Revision);
        Assert.Single(await origins.GetEventsAsync(characterId));
    }

    [Fact(Skip = "Historical S04 characterization. Mixed approval is deferred.")]
    [Trait("OpenSecurityAcceptanceGap", "S04")]
    public async Task S04CurrentBehaviorCharacterization_RevocationAfterCoreApprovalStillCommits()
    {
        // This is a *characterization of the existing security gap*, not an
        // acceptance test asserting desired behavior. Source review identified
        // that the request-scoped Site projection is read only once. A role
        // removed after the actual Rules Core evaluation can therefore be
        // absent from current Site state when Sheet commits its Origin event.
        //
        // An approved future policy must replace this assertion with the
        // explicit authorized-at-issuance or serialized-revocation contract.
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var characterId = Guid.NewGuid();
        var fingerprint = core.App.Services.GetRequiredService<NativeCatalogStore>()
            .Snapshot!.Fingerprint;
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        Assert.Equal(1, (await drafts.SaveAsync(characterId,
            "first-party-001", fingerprint, HumanElf, 0,
            DateTimeOffset.UtcNow))?.Revision);

        var scoped = new RevocableDmScope(characterId);
        var native = new HttpNativeGateway(core.Client,
            afterEvaluation: () =>
            {
                // This barrier fires only after a successful real native
                // HTTP evaluation and before activation continues to DB.
                scoped.Allow = false;
                return Task.CompletedTask;
            });
        var offers = await FiveNativeHumanElfOffers(
            new HttpNativeGateway(core.Client), fingerprint);
        var builds = new PostgresCharacterBuildStore(db);
        var origins = new PostgresCharacterAuthorizedOriginStore(db);
        var service = new CharacterOriginMixedActivationService(
            scoped, builds, drafts, origins, native, TimeProvider.System);

        var result = await service.ApplyAsync(characterId, Campaign, 1, offers);
        Assert.False(scoped.Allow);
        // The current code does commit despite mid-request revocation. Keep
        // S04 BLOCKED even though this diagnostic reproducer passes.
        Assert.Equal(CharacterOriginMixedActivationStatus.Applied, result.Status);
        Assert.Equal(1, (await origins.GetAsync(characterId))?.Revision);
        var receipt = Assert.Single(await origins.GetEventsAsync(characterId));
        Assert.Equal(Actor, receipt.ApprovalActorUserId);
        Assert.Equal(Campaign, receipt.ApprovalCampaignId);
    }

    [Fact]
    public async Task ChangedNativeCatalogOrMissingSelectionDoesNotCommitAProfile()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var native = new HttpNativeGateway(core.Client);
        var characterId = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        await new PostgresCharacterOriginDraftStore(db).SaveAsync(
            characterId, "first-party-001", "previous-native-fingerprint",
            HumanElf, 0, DateTimeOffset.UtcNow);
        var selected = await FiveNativeHumanElfOffers(native,
            core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!.Fingerprint);
        var service = Service(db, native, allow: true);
        Assert.Equal(CharacterOriginMixedActivationStatus.NativeContentChanged,
            (await service.ApplyAsync(characterId, Campaign, 1, selected)).Status);
        Assert.Equal(CharacterOriginMixedActivationStatus.InvalidSelection,
            (await service.ApplyAsync(characterId, Campaign, 1, [])).Status);
        Assert.Null(await new PostgresCharacterAuthorizedOriginStore(db)
            .GetAsync(characterId));
        Assert.Empty(await new PostgresCharacterAuthorizedOriginStore(db)
            .GetEventsAsync(characterId));
    }

    [Theory]
    [InlineData("preview-fingerprint")]
    [InlineData("evaluation-fingerprint")]
    [InlineData("preview-missing-freshness")]
    [InlineData("evaluation-missing-freshness")]
    [InlineData("evaluation-grant-wrong-decision")]
    [InlineData("preview-duplicate-offer")]
    public async Task UntrustedNativeResponseMetadataCannotCommitDmOrigin(string fault)
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var characterId = Guid.NewGuid();
        var native = new HttpNativeGateway(core.Client);
        var fingerprint = core.App.Services.GetRequiredService<NativeCatalogStore>()
            .Snapshot!.Fingerprint;
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        await new PostgresCharacterOriginDraftStore(db).SaveAsync(
            characterId, "first-party-001", fingerprint, HumanElf, 0,
            DateTimeOffset.UtcNow);
        var selected = await FiveNativeHumanElfOffers(native, fingerprint);

        var result = await Service(db, new HttpNativeGateway(core.Client, fault),
            allow: true).ApplyAsync(characterId, Campaign, 1, selected);
        Assert.Equal(fault switch
            {
                "preview-duplicate-offer" =>
                    CharacterOriginMixedActivationStatus.RulesCoreUnavailable,
                "evaluation-grant-wrong-decision" =>
                    CharacterOriginMixedActivationStatus.NotAuthorizedByNativeRules,
                _ => CharacterOriginMixedActivationStatus.NativeContentChanged
            },
            result.Status);
        Assert.Null(await new PostgresCharacterAuthorizedOriginStore(db)
            .GetAsync(characterId));
        Assert.Empty(await new PostgresCharacterAuthorizedOriginStore(db)
            .GetEventsAsync(characterId));
    }

    [Fact]
    public async Task UnpinnedDraftCannotReceiveACompletedDmApproval()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var characterId = Guid.NewGuid();
        var native = new HttpNativeGateway(core.Client);
        var fingerprint = core.App.Services.GetRequiredService<NativeCatalogStore>()
            .Snapshot!.Fingerprint;
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        await new PostgresCharacterOriginDraftStore(db).SaveAsync(
            characterId, "first-party-001", null, HumanElf, 0, DateTimeOffset.UtcNow);
        var selected = await FiveNativeHumanElfOffers(native, fingerprint);

        Assert.Equal(CharacterOriginMixedActivationStatus.NativeSnapshotUnpinned,
            (await Service(db, native, allow: true).ApplyAsync(
                characterId, Campaign, 1, selected)).Status);
        Assert.Null(await new PostgresCharacterAuthorizedOriginStore(db)
            .GetAsync(characterId));
        Assert.Empty(await new PostgresCharacterAuthorizedOriginStore(db)
            .GetEventsAsync(characterId));
    }

#if PILLAR2_CURRENT_ORIGIN
    // Exercise the production draft service with real native HTTP and PostgreSQL,
    // not only the adapter's JSON fixtures. None of these proposals are committed.
    [Fact]
    public async Task RealBiologicalDraftSavesExactTransmissionAndUnaffectedContributor()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var native = new HttpNativeGateway(core.Client);
        var id = Guid.NewGuid();
        var proposal = JsonNode.Parse("""
            {"id":"real-biological-draft","intent":1,
             "method":{"ruleId":"rule.creature-origination","methodId":"biological"},
             "contributors":[{"id":"red","role":{"kind":0},"source":{"kind":0,"id":"ancestry.dragonborn.red"}},
                             {"id":"bronze","role":{"kind":0},"source":{"kind":0,"id":"ancestry.dragonborn.bronze"}}],
             "candidates":[],"manifestations":[],
             "biologicalTransmission":{"candidateIds":[],"latentConfigurations":[],"combinations":[]}}
            """)!.AsObject();
        async Task<CharacterOriginDraftResult> Save(CharacterSheetDbContext db, long revision)
        {
            var service = new CharacterOriginDraftService(new OwnerScopedParentAccess(id, id, true),
                new PostgresCharacterBuildStore(db), new PostgresCharacterOriginDraftStore(db),
                new PostgresCharacterAuthorizedOriginStore(db), native, TimeProvider.System);
            var saved = await service.SaveAsync(id, catalog.RulesetId, catalog.Fingerprint,
                JsonSerializer.SerializeToElement(proposal, Wire), revision);
            Assert.Equal(CharacterOriginDraftStatus.Ready, saved.Status);
            Assert.False(saved.Draft!.Active);
            Assert.Equal(revision + 1, saved.Draft.Revision);
            Assert.True(saved.Preview!["previewOnly"]!.GetValue<bool>());
            Assert.Null(await new PostgresCharacterAuthorizedOriginStore(db).GetAsync(id));
            return saved;
        }

        string bronze;
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            await db.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
            var initial = await Save(db, 0);
            var groups = initial.Preview!["result"]!["biologicalCombination"]!["characteristics"]!.AsArray();
            var matching = groups.Select(group => group!["offers"]!.AsArray())
                .First(offers => offers.Any(offer => offer!["candidate"]!["contributorId"]!.GetValue<string>() == "red") &&
                    offers.Any(offer => offer!["candidate"]!["contributorId"]!.GetValue<string>() == "bronze"));
            string Candidate(string contributor) => matching.First(offer =>
                offer!["candidate"]!["contributorId"]!.GetValue<string>() == contributor)!
                ["candidate"]!["id"]!.GetValue<string>();
            var red = Candidate("red");
            bronze = Candidate("bronze");
            Assert.NotEqual(red, bronze);
            proposal["biologicalTransmission"]!["candidateIds"] = new JsonArray(red, bronze);
            var latent = await Save(db, 1);
            Assert.NotNull(latent.Preview!["allocation"]);
            Assert.Empty(latent.Draft!.Proposal.GetProperty("manifestations").EnumerateArray());
            // Preserve the exact Bronze candidate while replacing the other donor.
            proposal["contributors"]![0] = JsonNode.Parse("""
                {"id":"blue","role":{"kind":0},"source":{"kind":0,"id":"ancestry.dragonborn.blue"}}
                """);
            proposal["biologicalTransmission"]!["candidateIds"] = new JsonArray(bronze);
            await Save(db, 2);
        }
        await using var reopened = new CharacterSheetDbContext(database.CreateOptions());
        var stored = await new PostgresCharacterOriginDraftStore(reopened).GetAsync(id);
        Assert.Equal(3, stored!.Revision);
        using var json = JsonDocument.Parse(stored.ProposalJson);
        Assert.Equal(bronze, Assert.Single(json.RootElement.GetProperty("biologicalTransmission")
            .GetProperty("candidateIds").EnumerateArray()).GetString());
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(proposal, Wire), json.RootElement));
        Assert.Null(await new PostgresCharacterAuthorizedOriginStore(reopened).GetAsync(id));
    }

    [Theory]
    [InlineData("construct-basic-starting-build-20261120.json", 163, "medium")]
    [InlineData("construct-small-starting-build-20261121.json", 147, "small")]
    [InlineData("construct-lightweight-starting-build-20261121.json", 187, "medium")]
    [InlineData("construct-armored-starting-build-20261121.json", 187, "medium")]
    public async Task RealReferenceAssemblyIsQuotedAndPersistedWithoutGameplayGrant(
        string fixture, int expectedCost, string expectedSize)
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var native = new HttpNativeGateway(core.Client);
        var id = Guid.NewGuid();
        // Reference data is a test input only, not a published starting preset.
        var root = Environment.GetEnvironmentVariable("RULES_CORE_CONTENT_ROOT")!;
        var reference = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(root, "..", "reference", fixture)))!;
        var assembly = reference["assembly"]!.DeepClone();
        var methods = await native.DiscoverNativeOriginMethodsAsync(catalog.Fingerprint, null, default);
        var method = Assert.Single(methods["methods"]!.AsArray(), x =>
            x!["reference"]!["methodId"]!.GetValue<string>() == "construct-assembly");
        assembly["initialAllowance"] = method!["initialConstructionAllowance"]?.DeepClone();
        assembly["initialConstruction"] = true;
        var proposal = JsonNode.Parse("""
            {"id":"real-construct-draft","intent":"Custom",
             "method":{"ruleId":"rule.creature-origination","methodId":"construct-assembly"},
             "contributors":[],"candidates":[],"manifestations":[]}
            """)!.AsObject();
        proposal["constructAssembly"] = assembly;
        var input = JsonSerializer.SerializeToElement(proposal, Wire);
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            await db.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
            var service = new CharacterOriginDraftService(new OwnerScopedParentAccess(id, id, true),
                new PostgresCharacterBuildStore(db), new PostgresCharacterOriginDraftStore(db),
                new PostgresCharacterAuthorizedOriginStore(db), native, TimeProvider.System);
            var saved = await service.SaveAsync(id, catalog.RulesetId, catalog.Fingerprint, input, 0);
            Assert.Equal(CharacterOriginDraftStatus.Ready, saved.Status);
            Assert.False(saved.Draft!.Active);
            Assert.Null(saved.Preview);
            var evaluation = saved.ConstructPreview!;
            Assert.True(evaluation["previewOnly"]!.GetValue<bool>());
            var assessed = evaluation["result"]!["assembly"]!;
            Assert.Equal(expectedCost, assessed["knownConstructionCost"]!.GetValue<int>());
            Assert.Equal(expectedSize, assessed["derivedCreatureSize"]!.GetValue<string>());
            Assert.Equal("resolved", assessed["manufacturingQuote"]!["status"]!.GetValue<string>());
        }
        await using var reopened = new CharacterSheetDbContext(database.CreateOptions());
        var stored = await new PostgresCharacterOriginDraftStore(reopened).GetAsync(id);
        Assert.Equal(1, stored!.Revision);
        Assert.True(JsonElement.DeepEquals(input, JsonSerializer.Deserialize<JsonElement>(stored.ProposalJson)));
        Assert.Null(await new PostgresCharacterAuthorizedOriginStore(reopened).GetAsync(id));
    }

    [Fact]
    public async Task RealDrowCourseInitializesNonemptyNativeLedgerAndReloadsFromPostgres()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var native = new HttpNativeGateway(core.Client);
        var characterId = Guid.NewGuid();
        var proposal = new NativeOriginProposal("real-drow-ledger",
            NativeOriginIntent.Direct,
            new("rule.creature-origination", "biological"),
            [], [], [], SelectedSpeciesId: "species.elf",
            SelectedAncestryId: "ancestry.elf.drow");

        var engine = new NativeOriginConstructionEngine(catalog);
        var offers = engine.Evaluate(new(proposal,
            AutoManifestDirectDefaults: true)).EvaluatedProposal.Candidates;
        var ability = Assert.Single(offers, x =>
            x.Identity.IntrinsicSlotId == "spellcastingAbility");
        var requirement = Assert.Single(ability.RequiredChoices!);
        Assert.Contains("wisdom", requirement.FiniteOptions!);
        var selected = proposal with
        {
            Manifestations = [
                new("drow-ability", ability.Id,
                    Choices: [new(requirement.Id, ["wisdom"])])
            ]
        };
        var completed = engine.Evaluate(new(selected,
            AutoManifestDirectDefaults: true));
        Assert.Equal(NativeOriginConstructionStatus.Authorized, completed.Status);
        // Only the submitted *manifestations* are copied. Source candidates
        // and eligibility proof are always rediscovered by actual Core HTTP.
        var source = selected with
        {
            Manifestations = completed.EvaluatedProposal.Manifestations
        };

        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            await db.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
            var drafts = new PostgresCharacterOriginDraftStore(db);
            var savedDraft = await drafts.SaveAsync(characterId, catalog.RulesetId,
                catalog.Fingerprint, JsonSerializer.Serialize(source, Wire),
                0, DateTimeOffset.UtcNow);
            Assert.NotNull(savedDraft);
            Assert.Equal(1, savedDraft.Revision);

            var site = new OwnerScopedParentAccess(characterId, characterId, true);
            var builds = new PostgresCharacterBuildStore(db);
            var origins = new PostgresCharacterAuthorizedOriginStore(db);
            var activation = new CharacterOriginInitialActivationService(
                site, builds, drafts, origins, native, TimeProvider.System);
            var activated = await activation.ApplyAsync(characterId, 1);
            Assert.Equal(CharacterOriginActivationStatus.Applied, activated.Status);
            Assert.Equal(1, activated.Revision);

            foreach (var abilityKey in new[]
                { "strength", "dexterity", "constitution",
                  "intelligence", "wisdom", "charisma" })
                Assert.NotNull(await builds.SetBaseAbilityScoreInputAsync(
                    characterId, abilityKey, 12, DateTimeOffset.UtcNow));
            // ApplyClassAdvancementAsync's fourth argument is a Hit Die
            // gain, not the requested Class level. Advance the actual native
            // Class occurrence through every reviewed level.
            var firstLevel = await builds.ApplyClassAdvancementAsync(
                characterId, null, "class.warlock", null, null,
                DateTimeOffset.UtcNow);
            Assert.NotNull(firstLevel);
            var occurrence = Assert.Single(firstLevel.AdvancementEntries,
                entry => entry.RuleConceptKey == "class.warlock");
            for (var level = 2; level <= 5; level++)
            {
                var advanced = await builds.ApplyClassAdvancementAsync(
                    characterId, occurrence.Id, "class.warlock",
                    null, null, DateTimeOffset.UtcNow);
                Assert.NotNull(advanced);
            }
            var verifiedBuild = await builds.GetAsync(characterId);
            Assert.NotNull(verifiedBuild);
            Assert.Equal(5, Assert.Single(verifiedBuild.AdvancementEntries,
                entry => entry.RuleConceptKey == "class.warlock").Level);

            var ledgers = new PostgresCharacterInnateSpellLedgerStore(db);
            var evaluator = new NativeDirectInnateSpellLedgerEvaluator(
                drafts,
                new CharacterBuildService(site, builds, TimeProvider.System),
                new CharacterStateService(site,
                    new PostgresCharacterStateStore(db), TimeProvider.System),
                native, new PostgresCharacterMutationRevisionReader(db));
            var service = new CharacterInnateSpellLedgerService(
                site, new InnateActor(), origins, ledgers,
                evaluator, TimeProvider.System);
            var initialized = await service.ApplyAsync(characterId,
                CharacterInnateSpellLedgerAction.Initialize, null, null);
            Assert.Equal(CharacterInnateSpellLedgerStatus.Applied,
                initialized.Status);

            var committed = await origins.GetAsync(characterId);
            Assert.NotNull(committed);
            Assert.Equal(catalog.Fingerprint, committed.Fingerprint);
            var stored = await ledgers.GetAsync(characterId);
            Assert.NotNull(stored);
            Assert.Equal(0, stored.LedgerRevision);
            using var profile = JsonDocument.Parse(committed.ProfileJson);
            var grants = profile.RootElement.GetProperty("underlying")
                .GetProperty("inherentGrants").EnumerateArray().ToArray();
            string GrantId(string trait) => Assert.Single(grants,
                grant => grant.GetProperty("identity")
                    .GetProperty("mechanicalDefinitionId").GetString() == trait)
                    .GetProperty("id").GetString()!;
            var faerie = GrantId("trait.faerie-fire");
            var darkness = GrantId("trait.darkness");
            using var persisted = JsonDocument.Parse(stored.LedgerJson);
            var remaining = persisted.RootElement.GetProperty("remainingFreeCasts");
            Assert.Equal(2, remaining.EnumerateObject().Count());
            Assert.Equal(1, remaining.GetProperty(faerie).GetInt32());
            Assert.Equal(1, remaining.GetProperty(darkness).GetInt32());
            Assert.Equal(catalog.Fingerprint,
                persisted.RootElement.GetProperty("catalogFingerprint").GetString());
            Assert.Single(await ledgers.GetEventsAsync(characterId));

            // The native action executor is not wired for casting or rests.
            // Initializing a verified balance never exposes those mutations.
            var refused = await service.ApplyAsync(characterId,
                CharacterInnateSpellLedgerAction.SpendFreeCast, faerie, 0);
            Assert.Equal(CharacterInnateSpellLedgerStatus.NativeUnresolved,
                refused.Status);
        }

        // A second database context must recover the exact nonempty balance,
        // source-derived Origin identity and one initialization receipt.
        await using (var reopened = new CharacterSheetDbContext(
            database.CreateOptions()))
        {
            var site = new OwnerScopedParentAccess(characterId, characterId, true);
            var origins = new PostgresCharacterAuthorizedOriginStore(reopened);
            var ledgers = new PostgresCharacterInnateSpellLedgerStore(reopened);
            var stored = await ledgers.GetAsync(characterId);
            Assert.NotNull(stored);
            Assert.Equal(catalog.Fingerprint, stored.Fingerprint);
            Assert.Equal("origin:real-drow-ledger", stored.OriginProfileId);
            Assert.Equal(0, stored.LedgerRevision);
            Assert.Equal(2, JsonDocument.Parse(stored.LedgerJson).RootElement
                .GetProperty("remainingFreeCasts").EnumerateObject().Count());
            Assert.Single(await ledgers.GetEventsAsync(characterId));
            var service = new CharacterInnateSpellLedgerService(
                site, new InnateActor(), origins, ledgers,
                new NativeDirectInnateSpellLedgerEvaluator(
                    new PostgresCharacterOriginDraftStore(reopened),
                    new CharacterBuildService(site,
                        new PostgresCharacterBuildStore(reopened), TimeProvider.System),
                    new CharacterStateService(site,
                        new PostgresCharacterStateStore(reopened), TimeProvider.System),
                    native, new PostgresCharacterMutationRevisionReader(reopened)),
                TimeProvider.System);
            Assert.Equal(CharacterInnateSpellLedgerStatus.Ready,
                (await service.GetAsync(characterId)).Status);
        }
    }

#if FUNCTIONAL_B_ESTABLISHMENT
    [Fact]
    public async Task FunctionalB_RealInfernalLedgerPreservesLimitedUseThroughAdvancementAndRecovery()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var native = new HttpNativeGateway(core.Client, allowLedgerTransitions: true);
        var id = Guid.NewGuid();
        var proposal = new NativeOriginProposal("real-infernal-ledger", NativeOriginIntent.Direct,
            new("rule.creature-origination", "biological"), [], [], [],
            SelectedSpeciesId: "species.tiefling", SelectedAncestryId: "ancestry.tiefling.infernal");
        var engine = new NativeOriginConstructionEngine(catalog);
        var offers = engine.Evaluate(new(proposal, AutoManifestDirectDefaults: true)).EvaluatedProposal.Candidates;
        var size = Assert.Single(offers, x => x.Identity.IntrinsicSlotId == "size" && x.RequiredChoices is { Count: > 0 });
        var casting = Assert.Single(offers, x => x.Identity.IntrinsicSlotId == "spellcastingAbility");
        var selected = proposal with { Manifestations = [
            new("size", size.Id, Choices: [new(size.RequiredChoices!.Single().Id, ["medium"])]),
            new("casting", casting.Id, Choices: [new(casting.RequiredChoices!.Single().Id, ["charisma"])])
        ] };
        var completed = engine.Evaluate(new(selected, AutoManifestDirectDefaults: true));
        Assert.Equal(NativeOriginConstructionStatus.Authorized, completed.Status);
        var source = selected with { Manifestations = completed.EvaluatedProposal.Manifestations };

        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        var builds = new PostgresCharacterBuildStore(db);
        var origins = new PostgresCharacterAuthorizedOriginStore(db);
        var site = new OwnerScopedParentAccess(id, id, true);
        Assert.NotNull(await drafts.SaveAsync(id, catalog.RulesetId, catalog.Fingerprint,
            JsonSerializer.Serialize(source, Wire), 0, DateTimeOffset.UtcNow));
        var activation = new CharacterOriginInitialActivationService(site, builds, drafts, origins, native, TimeProvider.System);
        Assert.Equal(CharacterOriginActivationStatus.Applied, (await activation.ApplyAsync(id, 1)).Status);
        foreach (var ability in new[] { "strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma" })
            Assert.NotNull(await builds.SetBaseAbilityScoreInputAsync(id, ability, 14, DateTimeOffset.UtcNow));
        // Persisted class history is a fixture for the ledger test; the
        // existing separate advancement acceptance exercises class choices.
        var first = await builds.ApplyClassAdvancementAsync(id, null, "class.warlock", null, null, DateTimeOffset.UtcNow);
        var occurrence = Assert.Single(first!.AdvancementEntries, entry => entry.RuleConceptKey == "class.warlock");
        var routine = new PostgresCharacterStateStore(db);
        Assert.NotNull(await routine.SetRulesInputAsync(id, CharacterRulesInputKind.Resource,
            "resource.pact-magic", 1, null, null, DateTimeOffset.UtcNow));
        var ledgers = new PostgresCharacterInnateSpellLedgerStore(db);
        var service = new CharacterInnateSpellLedgerService(site, new InnateActor(), origins, ledgers,
            new NativeDirectInnateSpellLedgerEvaluator(drafts,
                new CharacterBuildService(site, builds, TimeProvider.System),
                new CharacterStateService(site, routine, TimeProvider.System), native,
                new PostgresCharacterMutationRevisionReader(db)), TimeProvider.System);
        var committed = (await origins.GetAsync(id))!;
        using var profile = JsonDocument.Parse(committed.ProfileJson);
        var grants = profile.RootElement.GetProperty("underlying").GetProperty("inherentGrants").EnumerateArray();
        string Grant(string trait) => Assert.Single(grants,
            g => g.GetProperty("identity").GetProperty("mechanicalDefinitionId").GetString() == trait)
            .GetProperty("id").GetString()!;
        var hellish = Grant("trait.hellish-rebuke");
        var darkness = Grant("trait.darkness");

        async Task<NativeOriginInnateSpellLedgerState> Read()
        {
            var result = await service.GetAsync(id);
            Assert.Equal(CharacterInnateSpellLedgerStatus.Ready, result.Status);
            return JsonSerializer.Deserialize<NativeOriginInnateSpellLedgerState>(result.Ledger!.LedgerJson, Wire)!;
        }
        async Task<NativeOriginInnateSpellLedgerState> Apply(CharacterInnateSpellLedgerAction action, string? grant = null)
        {
            long? revision = action == CharacterInnateSpellLedgerAction.Initialize ? null : (await Read()).Revision;
            var result = await service.ApplyAsync(id, action, grant, revision);
            Assert.True(result.Status == CharacterInnateSpellLedgerStatus.Applied, result.Status + ": " + result.Reason);
            return await Read();
        }
        var initial = await Apply(CharacterInnateSpellLedgerAction.Initialize);
        Assert.Equal(1, initial.CharacterLevel);
        Assert.Empty(initial.RemainingFreeCasts);
        Assert.Equal(catalog.Fingerprint, initial.CatalogFingerprint);
        Assert.Equal(catalog.Fingerprint, (await origins.GetAsync(id))!.Fingerprint);
        Assert.NotNull(await builds.ApplyClassAdvancementAsync(id, occurrence.Id, "class.warlock", 4, null, DateTimeOffset.UtcNow));
        var levelTwo = await Apply(CharacterInnateSpellLedgerAction.Advance);
        Assert.Equal(2, levelTwo.CharacterLevel);
        Assert.Empty(levelTwo.RemainingFreeCasts);
        Assert.NotNull(await builds.ApplyClassAdvancementAsync(id, occurrence.Id, "class.warlock", 4, null, DateTimeOffset.UtcNow));
        var levelThree = await Apply(CharacterInnateSpellLedgerAction.Advance);
        Assert.Equal(3, levelThree.CharacterLevel);
        Assert.Equal(1, Assert.Single(levelThree.RemainingFreeCasts).Value);
        Assert.Equal(1, levelThree.RemainingFreeCasts[hellish]);
        var used = await Apply(CharacterInnateSpellLedgerAction.SpendFreeCast, hellish);
        Assert.Equal(0, used.RemainingFreeCasts[hellish]);
        var rejected = await service.ApplyAsync(id, CharacterInnateSpellLedgerAction.SpendFreeCast, hellish, used.Revision);
        Assert.Equal(CharacterInnateSpellLedgerStatus.NativeUnresolved, rejected.Status);
        Assert.Equal("insufficient-free-casts", rejected.Reason);
        Assert.Equal(used.Revision, (await Read()).Revision);
        Assert.Equal(0, (await Apply(CharacterInnateSpellLedgerAction.ShortRest)).RemainingFreeCasts[hellish]);
        for (var level = 4; level <= 5; level++)
        {
            Assert.NotNull(await builds.ApplyClassAdvancementAsync(id, occurrence.Id, "class.warlock", 4, null, DateTimeOffset.UtcNow));
            Assert.Equal(level, (await Apply(CharacterInnateSpellLedgerAction.Advance)).CharacterLevel);
        }
        var levelFive = await Read();
        Assert.Equal(0, levelFive.RemainingFreeCasts[hellish]);
        Assert.Equal(1, levelFive.RemainingFreeCasts[darkness]);
        var depleted = await Apply(CharacterInnateSpellLedgerAction.SpendFreeCast, darkness);
        Assert.All(depleted.RemainingFreeCasts.Values, x => Assert.Equal(0, x));
        var restored = await Apply(CharacterInnateSpellLedgerAction.LongRest);
        Assert.All(restored.RemainingFreeCasts.Values, x => Assert.Equal(1, x));
        Assert.Equal(2, restored.RemainingFreeCasts.Count);
        Assert.Equal(restored.Revision + 1, (await ledgers.GetEventsAsync(id)).Count);
        await using var reload = new CharacterSheetDbContext(database.CreateOptions());
        var saved = (await new PostgresCharacterInnateSpellLedgerStore(reload).GetAsync(id))!;
        Assert.Equal(restored.Revision, saved.LedgerRevision);
        var reloaded = JsonSerializer.Deserialize<NativeOriginInnateSpellLedgerState>(saved.LedgerJson, Wire)!;
        Assert.Equal(restored.RemainingFreeCasts.OrderBy(x => x.Key), reloaded.RemainingFreeCasts.OrderBy(x => x.Key));
        var finalState = await new CharacterStateService(site, new PostgresCharacterStateStore(reload), TimeProvider.System).GetAsync(id);
        Assert.Equal(1, Assert.Single(finalState.View!.RulesInputs!, input => input.Key == "resource.pact-magic").IntegerValue);
        Assert.Equal(committed.ProfileJson, (await new PostgresCharacterAuthorizedOriginStore(reload).GetAsync(id))!.ProfileJson);
    }


    [Fact]
    public async Task FunctionalB_SavedGuildTradeProjectsNativeRankAfterReload()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var id = Guid.NewGuid();
        var gateway = new HttpNativeGateway(core.Client);
        var access = new OwnerScopedParentAccess(id, id, true);
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            await db.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
            var store = new PostgresCharacterLifeExperienceDraftStore(db);
            var root = (await store.GetAsync(id, default))!;
            var proposal = new LifeExperienceDraftProposal(null, "background.guild-artisan",
                new Dictionary<string, string[]> {
                    ["background.guild-artisan/guild-artisan-trade"] = ["competency.smithing"]
                }, new Dictionary<string, string>());
            var service = new CharacterLifeExperienceDraftService(access, store, gateway, TimeProvider.System);
            var saved = await service.SaveAsync(id, root.MutationRevision,
                catalog.RulesetId, catalog.Fingerprint, proposal, default);
            Assert.Equal(LifeExperienceDraftStatus.Ready, saved.Status);
            Assert.NotNull(await new PostgresCharacterStateStore(db).SetRulesInputAsync(id,
                CharacterRulesInputKind.CompetencyRank, "competency.smithing", 2, null, null, DateTimeOffset.UtcNow));
        }
        await using var reload = new CharacterSheetDbContext(database.CreateOptions());
        var drafts = new PostgresCharacterLifeExperienceDraftStore(reload);
        var life = new CharacterLifeExperienceDraftService(access, drafts, gateway, TimeProvider.System);
        var before = (await drafts.GetAsync(id, default))!;
        var revision = before.MutationRevision;
        var source = await life.ReadSavedTrainingAsync(id, revision, 0, default);
        Assert.NotNull(source);
        var grants = source["result"]!["resolvedTrainingGrants"]!.AsArray();
        var craft = Assert.Single(grants, grant => grant?["targetId"]?.GetValue<string>() == "competency.smithing");
        Assert.Equal(1, craft!["ranks"]!.GetValue<int>());
        Assert.False(craft["proficient"]!.GetValue<bool>());
        var build = (await new CharacterBuildService(access,
            new PostgresCharacterBuildStore(reload), TimeProvider.System).GetAsync(id)).View!;
        var state = (await new CharacterStateService(access,
            new PostgresCharacterStateStore(reload), TimeProvider.System).GetAsync(id)).View!;
        var projected = await NativeCharacterPresentationBridge.ProjectAsync(gateway, build, state,
            default, savedLifeTraining: source);
        var row = Assert.Single(projected.Mechanics!.Competencies!.Entries, entry => entry.Key == "competency.smithing");
        Assert.Equal("3", row.FormattedValue);
        Assert.Null(row.Training);
        Assert.Equal(2, row.AllocatedRanks);
        Assert.Null(row.TrainingDependency);
        Assert.Empty(state.InventoryItemOccurrences);
        Assert.Equal(revision, (await drafts.GetAsync(id, default))!.MutationRevision);
    }

    [Fact]
    public async Task FunctionalB_RealOrcActivationPreservesConventionalPath()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        var native = new HttpNativeGateway(core.Client);
        var proposal = new NativeOriginProposal("functional-orc", NativeOriginIntent.Direct,
            new("rule.creature-origination", "biological"), [], [], [], SelectedSpeciesId: "species.orc");
        await drafts.SaveAsync(id, catalog.RulesetId, catalog.Fingerprint,
            JsonSerializer.Serialize(proposal, Wire), 0, DateTimeOffset.UtcNow);
        var origins = new PostgresCharacterAuthorizedOriginStore(db);
        var activation = new CharacterOriginInitialActivationService(new OwnerScopedParentAccess(id, id, true),
            new PostgresCharacterBuildStore(db), drafts, origins, native, TimeProvider.System);
        Assert.Equal(CharacterOriginActivationStatus.Applied, (await activation.ApplyAsync(id, 1)).Status);
        Assert.Equal(CharacterOriginActivationStatus.OriginAlreadyCommitted, (await activation.ApplyAsync(id, 1)).Status);
        Assert.Single(await origins.GetEventsAsync(id));
        using var profile = JsonDocument.Parse((await origins.GetAsync(id))!.ProfileJson);
        Assert.Equal("species.orc", profile.RootElement.GetProperty("underlying").GetProperty("speciesId").GetString());
    }

    [Fact]
    public async Task SameOwnerSavedParentOffersCommitAndReplayWithoutLiveParent()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var native = new HttpNativeGateway(core.Client);
        var childId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        var roots = new PostgresCharacterSheetStore(db);
        await roots.GetOrCreateAsync(childId);
        await roots.GetOrCreateAsync(parentId);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        var builds = new PostgresCharacterBuildStore(db);
        var origins = new PostgresCharacterAuthorizedOriginStore(db);
        var now = DateTimeOffset.UtcNow;
        var parent = new NativeOriginProposal("same-owner-dwarf", NativeOriginIntent.Direct,
            new("rule.creature-origination", "biological"), [], [], [],
            SelectedSpeciesId: "species.dwarf", SelectedAncestryId: "ancestry.dwarf.hill");
        var recipe = JsonSerializer.SerializeToElement(parent, Wire);
        await drafts.SaveAsync(parentId, catalog.RulesetId, catalog.Fingerprint, recipe.GetRawText(), 0, now);
        var evaluated = await native.PreviewNativeOriginAsync(JsonSerializer.SerializeToElement(new
        {
            rulesetId = catalog.RulesetId, fingerprint = catalog.Fingerprint, proposal = recipe
        }, Wire), default);
        var parentProfile = evaluated["result"]!["profile"]!.ToJsonString();
        Assert.Equal(AuthorizedOriginStoreStatus.Applied, (await origins.CommitVerifiedAsync(new(
            parentId, catalog.RulesetId, catalog.Fingerprint, parentProfile, 0, 1,
            "construction:same-owner-dwarf", "rule.creature-origination", "biological",
            "first-party", "native-catalog:" + catalog.Fingerprint, now))).Status);

        SameOwnerBiologicalDonorService Donors(ISiteCharacterAccessGateway access) =>
            new(new CharacterOriginParentNativeReviewService(
                new CharacterOriginParentSnapshotService(access, builds, origins), origins, drafts, native), access);
        CharacterOriginDraftService DraftService(ISiteCharacterAccessGateway access) =>
            new(access, builds, drafts, origins, native, TimeProvider.System, Donors(access));
        var own = new OwnerScopedParentAccess(childId, parentId, true);
        var unowned = new OwnerScopedParentAccess(childId, parentId, false);
        var proposal = new NativeOriginProposal("same-owner-descendant", NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [new("saved-dwarf", new(NativeOriginInputKind.BiologicalParent),
                new(NativeOriginSourceKind.ManifestedProfile, parentId.ToString("D"), "1")),
             new("catalog-human", new(NativeOriginInputKind.BiologicalParent),
                new(NativeOriginSourceKind.Native, "species.human"))], [], [],
            BiologicalTransmission: new([]));
        JsonElement Input(NativeOriginProposal input) => JsonSerializer.SerializeToElement(input, Wire);
        Task<CharacterOriginDraftResult> Save(ISiteCharacterAccessGateway access, NativeOriginProposal input, long rev) =>
            DraftService(access).SaveAsync(childId, catalog.RulesetId, catalog.Fingerprint, Input(input), rev);
        Assert.NotEqual(CharacterOriginDraftStatus.Ready, (await Save(unowned, proposal, 0)).Status);
        Assert.Null(await drafts.GetAsync(childId));
        var saved = await Save(own, proposal, 0);
        Assert.Equal(CharacterOriginDraftStatus.Ready, saved.Status);
        var projected = saved.Preview!["result"]!.Deserialize<NativeOriginConstructionResult>(Wire)!;
        Assert.NotNull(projected.BiologicalCombination);
        Assert.Null(projected.EvaluatedProposal.Contributors[0].ManifestedProfile);
        var parentCandidate = Assert.Single(projected.EvaluatedProposal.Candidates,
            c => c.ContributorId == "saved-dwarf" && c.Identity.MechanicalDefinitionId == "trait.stonebound-tremorsense");
        Assert.Equal(NativeOriginEligibility.Eligible, parentCandidate.SelectionBasis.Eligibility);

        var foundation = projected.EvaluatedProposal.Candidates.Where(c => c.ContributorId == "saved-dwarf" &&
            c.Identity.IntrinsicSlotId is "creatureType" or "size" or "walkingSpeedFeet").ToArray();
        Assert.Equal(3, foundation.Length);
        var selected = foundation.Append(parentCandidate).ToArray();
        proposal = proposal with
        {
            BiologicalTransmission = new(selected.Select(c => c.Id).ToArray()),
            Manifestations = selected.Select((c, i) => new NativeOriginManifestation("selected-" + i, c.Id,
                SelectedValue: c.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic ? c.OfferedValue : null)).ToArray()
        };
        saved = await Save(own, proposal, 1);
        Assert.Equal(CharacterOriginDraftStatus.Ready, saved.Status);
        await using var sheet = await MixedOriginEndpointHost.StartAsync(database.ConnectionString, native, own);
        var draftRoute = $"/api/characters/{childId}/origin/draft";
        var reviewed = await sheet.Client.GetFromJsonAsync<JsonObject>(draftRoute);
        Assert.True(reviewed!["preview"]!["result"]!["status"]!.GetValue<int>() == 4,
            reviewed["preview"]!["result"]!["issues"]!.ToJsonString());
        var request = new CharacterEstablishmentRequest(Guid.NewGuid(), (await builds.GetAsync(childId))!.MutationRevision,
            0, 2, catalog.RulesetId, catalog.Fingerprint);
        var establishment = new CustomOriginEstablishmentService(own, builds, drafts, origins, native,
            TimeProvider.System, Donors(own));
        var checkedPlan = await establishment.VerifyAsync(childId, request);
        Assert.True(checkedPlan.Command is not null, string.Join("; ", checkedPlan.Issues ?? []));
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE character_authorized_origins SET "UpdatedAt" = "UpdatedAt" + interval '1 day' WHERE "CharacterId" = {parentId}""");
        Assert.Equal(AuthorizedOriginStoreStatus.ParentOriginChanged,
            (await origins.CommitVerifiedAsync(checkedPlan.Command!)).Status);
        Assert.Null(await origins.GetAsync(childId));
        Assert.Empty(await origins.GetEventsAsync(childId));

        using var result = await sheet.Client.PostAsJsonAsync(
            $"/api/characters/{childId}/origin/establish-custom-draft", new
            {
                request.RequestId, request.ExpectedDraftRevision, request.RulesetId, request.Fingerprint
            });
        var applied = await result.Content.ReadFromJsonAsync<JsonObject>();
        Assert.True(result.IsSuccessStatusCode, applied?.ToJsonString());
        Assert.Equal("Applied", applied!["status"]!.GetValue<string>());
        // Changing the private parent after the successful transaction must
        // not modify the child's verified projection after a fresh load.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE character_authorized_origins SET "Revision" = 2 WHERE "CharacterId" = {parentId}""");
        await using var reopened = new CharacterSheetDbContext(database.CreateOptions());
        var child = (await new PostgresCharacterAuthorizedOriginStore(reopened).GetAsync(childId))!;
        using var evidence = JsonDocument.Parse(child.ConstructionEvidenceJson!);
        var stored = evidence.RootElement;
        var replay = await CharacterPresentationService.ReevaluateCommittedBiologicalAsync(
            native, childId, child.RulesetId, child.Revision, child.ProfileJson,
            Input(proposal), default, stored.GetProperty("replayProposal"), stored.GetProperty("directDonorRecipes"));
        Assert.NotNull(replay);
        Assert.NotNull(replay.Tremorsense);
    }

    [Fact]
    public async Task FunctionalB_RealRedBronzeRecombinationCommitsExactProfileAndAllocation()
    {
        await using var core = await RealCore.StartAsync();
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var id = Guid.NewGuid();
        var native = new HttpNativeGateway(core.Client);
        var proposal = new NativeOriginProposal("functional-red-bronze", NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [new("red", new(NativeOriginInputKind.BiologicalParent), new(NativeOriginSourceKind.Native, "ancestry.dragonborn.red")),
             new("bronze", new(NativeOriginInputKind.BiologicalParent), new(NativeOriginSourceKind.Native, "ancestry.dragonborn.bronze"))],
            [], [], BiologicalTransmission: new([]));
        // Follow the authored real Red/Bronze recombination example, not
        // hardcoded grant IDs or a fabricated authorized mechanics response.
        var discovered = new NativeOriginConstructionEngine(catalog).Evaluate(new(proposal,
            AutoManifestDirectDefaults: false));
        var breath = Assert.Single(discovered.BiologicalCombination!.Characteristics,
            g => g.CharacteristicId == "trait.breath-weapon");
        var red = Assert.Single(breath.Offers, o => o.Candidate.ContributorId == "red").Candidate;
        var bronze = Assert.Single(breath.Offers, o => o.Candidate.ContributorId == "bronze").Candidate;
        var foundation = discovered.EvaluatedProposal.Candidates.Where(c => c.ContributorId == "red" &&
            c.Identity.IntrinsicSlotId is "creatureType" or "size" or "walkingSpeedFeet").ToArray();
        var selected = foundation.Append(red).Append(bronze).ToArray();
        proposal = proposal with
        {
            BiologicalTransmission = new(selected.Select(c => c.Id).ToArray()),
            Manifestations = selected.Select((c, i) => new NativeOriginManifestation("selected-" + i, c.Id,
                SelectedValue: c.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic ? c.OfferedValue : null)).ToArray(),
            Relationships = [new("compose-breath", NativeOriginRelationshipKind.Substitution,
                [red.Id, bronze.Id], AuthoredRuleReference: "trait.breath-weapon")],
            Resolutions = [new("compose-breath", NativeOriginResolutionAction.Replace,
                new(NativeOriginAdjudication.Supported, NativeRuleReference: "trait.breath-weapon"),
                red.Id, new Dictionary<string, JsonElement> {
                    ["damageType"] = red.OfferedParameters!["damageType"],
                    ["area"] = bronze.OfferedParameters!["area"] },
                new Dictionary<string, string> { ["damageType"] = red.Id, ["area"] = bronze.Id })]
        };
        var input = JsonSerializer.SerializeToElement(proposal, Wire);
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        await drafts.SaveAsync(id, catalog.RulesetId, catalog.Fingerprint, input.GetRawText(), 0, DateTimeOffset.UtcNow);
        var builds = new PostgresCharacterBuildStore(db);
        var origins = new PostgresCharacterAuthorizedOriginStore(db);
        var service = new CustomOriginEstablishmentService(new OwnerScopedParentAccess(id, id, true),
            builds, drafts, origins, native, TimeProvider.System);
        var root = (await builds.GetAsync(id))!;
        var request = new CharacterEstablishmentRequest(Guid.NewGuid(), root.MutationRevision, 0, 1,
            catalog.RulesetId, catalog.Fingerprint);
        var stale = await service.EstablishAsync(id, request with { ExpectedCharacterRevision = root.MutationRevision + 1 });
        Assert.Equal(CharacterEstablishmentStatus.Conflict, stale.Status);
        var denied = await new CustomOriginEstablishmentService(new OwnerScopedParentAccess(Guid.NewGuid(), id, false),
            builds, drafts, origins, native, TimeProvider.System).EstablishAsync(id, request);
        Assert.NotEqual(CharacterEstablishmentStatus.Applied, denied.Status);
        Assert.Null(await origins.GetAsync(id));
        Assert.Equal(root.MutationRevision, (await builds.GetAsync(id))!.MutationRevision);
        var result = await service.EstablishAsync(id, request);
        Assert.True(result.Status == CharacterEstablishmentStatus.Applied, string.Join("; ", result.Issues ?? []));
        Assert.Equal(CharacterEstablishmentStatus.AlreadyApplied, (await service.EstablishAsync(id, request)).Status);
        await using var reloaded = new CharacterSheetDbContext(database.CreateOptions());
        var stored = (await new PostgresCharacterAuthorizedOriginStore(reloaded).GetAsync(id))!;
        using var evidence = JsonDocument.Parse(stored.ConstructionEvidenceJson!);
        Assert.True(JsonElement.DeepEquals(input, evidence.RootElement.GetProperty("proposal")));
        var nativeResult = evidence.RootElement.GetProperty("nativeResult");
        Assert.Equal("within-allowance", nativeResult.GetProperty("creationAllocation").GetProperty("status").GetString());
        var traits = nativeResult.GetProperty("biologicalCombination").GetProperty("characteristics");
        var expressed = Assert.Single(traits.EnumerateArray(), g => g.GetProperty("characteristicId").GetString() == "trait.breath-weapon")
            .GetProperty("expressions");
        var grant = Assert.Single(expressed.EnumerateArray());
        Assert.Equal("fire", grant.GetProperty("parameters").GetProperty("damageType").GetString());
        Assert.Equal("cone", grant.GetProperty("parameters").GetProperty("area").GetProperty("shape").GetString());
        Assert.Equal(2, grant.GetProperty("sourceCandidateIds").GetArrayLength());
        using var committedProfile = JsonDocument.Parse(stored.ProfileJson);
        var feature = Assert.Single(EstablishedOriginFeatureReader.ReadCommittedConstruction(
            evidence.RootElement, committedProfile.RootElement, stored.Revision), x => x.SourceConceptKey == "trait.breath-weapon");
        Assert.Equal("fire", feature.Effects!.Single(x => x.Key == "parameter.damageType").Value);
        Assert.Contains("cone", feature.Effects!.Single(x => x.Key == "parameter.area").Value);
        Assert.Contains("Length Feet", feature.Effects!.Single(x => x.Key == "parameter.area").Value);
        Assert.Contains(feature.SourceAttributions!, x => x.Key.EndsWith(":parameter:damageType") &&
            x.Label == "ancestry.dragonborn.red");
        Assert.Contains(feature.SourceAttributions!, x => x.Key.EndsWith(":parameter:area") &&
            x.Label == "ancestry.dragonborn.bronze");
        var projection = await CharacterPresentationService.ReevaluateCommittedBiologicalAsync(
            native, id, stored.RulesetId, stored.Revision, stored.ProfileJson,
            evidence.RootElement.GetProperty("proposal"), default);
        Assert.NotNull(projection);
        Assert.Equal(catalog.Fingerprint, projection.Fingerprint);
        Assert.Equal(stored.Revision, projection.CommittedRevision);
        Assert.True(projection.NumericCoverage?.AbilityScores);
        Assert.True(projection.NumericCoverage?.TrainingTotals);
        Assert.True(projection.NumericCoverage?.Defenses);
        Assert.Single(await reloaded.OriginEventReceipts.ToArrayAsync());
        Assert.Empty(await reloaded.EstablishmentReceipts.ToArrayAsync());
    }

    [Fact]
    public async Task FunctionalB_RealMediumConstructInstallsExactAssemblyWithoutClaimingLivePower()
    {
        var authority = new OperatingAuthority();
        await using var core = await RealCore.StartAsync(services => services.AddSingleton<CoreHost::RulesCore.Host.INativeConstructHostOperatingAuthorityProvider>(authority));
        await using var database = await PostgresTestDatabase.CreateAsync();
        var catalog = core.App.Services.GetRequiredService<NativeCatalogStore>().Snapshot!;
        var id = Guid.NewGuid();
        var native = new HttpNativeGateway(core.Client);
        var dataRoot = Environment.GetEnvironmentVariable("RULES_CORE_CONTENT_ROOT")!;
        var fixture = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(dataRoot, "..", "reference", "construct-basic-starting-build-20261120.json")))!;
        var assembly = fixture["assembly"]!.DeepClone();
        assembly["initialConstruction"] = true;
        var proposal = new NativeOriginProposal("functional-construct", NativeOriginIntent.Custom,
            new("rule.creature-origination", "construct-assembly"), [], [], []);
        var typedAssembly = assembly.Deserialize<NativeConstructAssemblyRequest>(Wire)!;
        var service = new NativeConstructOriginConstructionService(catalog);
        var discovered = service.Evaluate(new(new(proposal), typedAssembly));
        Assert.True(discovered.Assembly.IsAuthorized);
        var selected = proposal with { Manifestations = discovered.Origin.EvaluatedProposal.Candidates
            .Select((candidate, i) => new NativeOriginManifestation("selected-" + i, candidate.Id,
                SelectedValue: candidate.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic
                    ? candidate.OfferedValue : null)).ToArray() };
        var draftJson = JsonSerializer.SerializeToNode(selected, Wire)!.AsObject();
        draftJson["intent"] = "Custom";
        draftJson["constructAssembly"] = assembly;
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        var builds = new PostgresCharacterBuildStore(db);
        var origins = new PostgresCharacterAuthorizedOriginStore(db);
        var site = new OwnerScopedParentAccess(id, id, true);
        var saved = await new CharacterOriginDraftService(site, builds, drafts, origins, native, TimeProvider.System)
            .SaveAsync(id, catalog.RulesetId, catalog.Fingerprint,
                JsonSerializer.SerializeToElement(draftJson, Wire), 0);
        Assert.Equal(CharacterOriginDraftStatus.Ready, saved.Status);
        var request = new CharacterEstablishmentRequest(Guid.NewGuid(), (await builds.GetAsync(id))!.MutationRevision,
            0, saved.Draft!.Revision, catalog.RulesetId, catalog.Fingerprint);
        var establishment = new CustomOriginEstablishmentService(site, builds, drafts, origins, native, TimeProvider.System);
        var result = await establishment.EstablishAsync(id, request);
        Assert.True(result.Status == CharacterEstablishmentStatus.Applied, string.Join("; ", result.Issues ?? []));
        await using var reload = new CharacterSheetDbContext(database.CreateOptions());
        var stored = (await new PostgresCharacterAuthorizedOriginStore(reload).GetAsync(id))!;
        using var evidence = JsonDocument.Parse(stored.ConstructionEvidenceJson!);
        Assert.True(evidence.RootElement.GetProperty("installationAuthorized").GetBoolean());
        Assert.Equal("unverified", evidence.RootElement.GetProperty("operatingState").GetString());
        var evaluated = evidence.RootElement.GetProperty("nativeResult").GetProperty("assembly");
        Assert.Equal(163, evaluated.GetProperty("knownConstructionCost").GetInt32());
        Assert.Equal("medium", evaluated.GetProperty("derivedCreatureSize").GetString());
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(assembly, Wire),
            evidence.RootElement.GetProperty("proposal").GetProperty("constructAssembly")));
        var staticProjection = await CharacterPresentationService.ReevaluateCommittedConstructAsync(
            native, stored.RulesetId, stored.Revision, stored.ProfileJson,
            evidence.RootElement.GetProperty("proposal"), default);
        Assert.NotNull(staticProjection);
        Assert.Equal("construct", staticProjection.Intrinsics.CreatureType);
        Assert.Equal("medium", staticProjection.Intrinsics.Size);
        Assert.Null(staticProjection.Intrinsics.BaseWalkingSpeedFeet);
        Assert.True(staticProjection.NumericCoverage?.AbilityScores);
        Assert.True(staticProjection.NumericCoverage?.TrainingTotals);
        Assert.True(staticProjection.NumericCoverage?.Defenses);
        Assert.Single(await reload.OriginEventReceipts.ToArrayAsync());
        Assert.Empty(await reload.EstablishmentReceipts.ToArrayAsync());

        // A fixture supplies independent evidence of a healthy power source.
        // Neither the installation nor the rated generator output authorizes it.
        var constructed = service.Evaluate(new(new(selected), typedAssembly));
        Assert.True(constructed.IsMechanicallyAuthorized);
        var session = constructed.OperatingSession!;
        var baseline = session.CapturePreset("all-installed").Preset!;
        var target = session.CapturePreset("drive-off", new Dictionary<string, bool> { ["drive"] = false }).Preset!;
        Assert.NotNull(baseline);
        Assert.NotNull(target);
        var operating = new PostgresConstructOperatingStore(reload);
        var reloadedOrigins = new PostgresCharacterAuthorizedOriginStore(reload);
        var reloadedBuilds = new PostgresCharacterBuildStore(reload);
        var action = new CharacterConstructOperatingService(site, reloadedOrigins, operating, native,
            [new OperatingSourceAuthority()], TimeProvider.System);
        var transition = new ConstructOperatingRequest(Guid.NewGuid(), (await reloadedBuilds.GetAsync(id))!.MutationRevision,
            stored.Revision, 0, catalog.RulesetId, catalog.Fingerprint, JsonSerializer.SerializeToElement(target, Wire));
        Assert.Equal(CharacterEstablishmentStatus.Blocked, (await action.ApplyAsync(id, transition)).Status);
        var initial = transition with { EventId = Guid.NewGuid(), OperatingRevision = -1,
            Target = JsonSerializer.SerializeToElement(baseline, Wire) };
        Assert.Equal(CharacterEstablishmentStatus.Applied, (await operating.CommitVerifiedAsync(id, initial,
            "fixture:independently-verified-initial-source", "{}", DateTimeOffset.UtcNow)).Status);
        authority.Authorization = new(id, stored.Revision, 0, catalog.RulesetId, catalog.Fingerprint, constructed, baseline);
        transition = transition with { ExpectedCharacterRevision = (await reloadedBuilds.GetAsync(id))!.MutationRevision };
        var noSource = new CharacterConstructOperatingService(site, reloadedOrigins, operating, native, [], TimeProvider.System);
        Assert.Equal(CharacterEstablishmentStatus.VerificationUnavailable, (await noSource.ApplyAsync(id, transition)).Status);
        var applied = await action.ApplyAsync(id, transition);
        Assert.True(applied.Status == CharacterEstablishmentStatus.Applied, string.Join("; ", applied.Issues ?? []));
        Assert.Equal(1L, applied.OperatingRevision);
        Assert.Equal(CharacterEstablishmentStatus.AlreadyApplied, (await action.ApplyAsync(id, transition)).Status);
        Assert.Equal(CharacterEstablishmentStatus.Conflict, (await action.ApplyAsync(id, transition with { EventId = Guid.NewGuid() })).Status);
        Assert.Equal(CharacterEstablishmentStatus.Conflict, (await action.ApplyAsync(id, transition with { Target = initial.Target })).Status);
        await using var final = new CharacterSheetDbContext(database.CreateOptions());
        var finalEvent = await new PostgresConstructOperatingStore(final).GetCurrentAsync(id);
        Assert.Equal(1L, finalEvent!.OperatingRevision);
        Assert.Equal(2, await final.ConstructOperatingEvents.CountAsync());
        var finalOrigin = (await new PostgresCharacterAuthorizedOriginStore(final).GetAsync(id))!;
        Assert.Equal(stored.Revision, finalOrigin.Revision);
        Assert.Equal(stored.ConstructionEvidenceJson, finalOrigin.ConstructionEvidenceJson);
        Assert.Single(await final.OriginEventReceipts.ToArrayAsync());
    }

    private sealed class OperatingAuthority : CoreHost::RulesCore.Host.INativeConstructHostOperatingAuthorityProvider
    {
        public CoreHost::RulesCore.Host.VerifiedConstructOperatingAuthorization? Authorization { get; set; }
        public Task<CoreHost::RulesCore.Host.VerifiedConstructOperatingAuthorization?> VerifyAsync(Guid actor,
            CoreHost::RulesCore.Host.NativeOriginApiEndpoints.VerifiedConstructOperatingRequest request, CancellationToken ct)
        {
            var a = Authorization;
            return Task.FromResult(actor == Actor && a is not null && a.CharacterId == request.CharacterId &&
                a.OriginRevision == request.OriginRevision && a.OperatingRevision == request.OperatingRevision
                ? a : null);
        }
    }

    private sealed class OperatingSourceAuthority : IConstructOperatingSourceAuthority
    {
        public Task<string?> VerifySourceEventAsync(Guid characterId, ConstructOperatingRequest request,
            CharacterConstructOperatingEvent current, CancellationToken ct) =>
            Task.FromResult<string?>(current.CharacterId == characterId && current.OperatingRevision == request.OperatingRevision
                ? "fixture:verified-source-for-" + request.EventId : null);
    }
#endif

    private sealed class InnateActor : ICharacterInnateSpellActorSource
    {
        public Guid? GetActorUserId() => Actor;
    }
#endif

    private static CharacterOriginMixedActivationService Service(
        CharacterSheetDbContext db, INativeRulesCoreGateway native, bool allow) =>
        new(new TestDmScope(allow),
            new PostgresCharacterBuildStore(db),
            new PostgresCharacterOriginDraftStore(db),
            new PostgresCharacterAuthorizedOriginStore(db),
            native, TimeProvider.System);

    /// <summary>
    /// This fixture grants child+parent access only when the Site projection
    /// explicitly owns both. A DM role never supplies private parent access.
    /// </summary>
    private sealed class OwnerScopedParentAccess(
        Guid childId, Guid parentId, bool allowParent) : ISiteCharacterAccessGateway
    {
        public Task<SiteCharacterAccessResult> GetAuthorizedCharacterAsync(
            Guid characterId, CancellationToken cancellationToken = default)
        {
            if (characterId == childId ||
                characterId == parentId && allowParent)
                return Task.FromResult(SiteCharacterAccessResult.Authorized(
                    new SiteCharacterProjection(characterId, "Verified parent input",
                        SiteCharacterLifecycleState.Active, null, [])));
            return Task.FromResult(new SiteCharacterAccessResult(
                SiteCharacterAccessStatus.NotFoundOrNotOwned));
        }
    }

    private sealed class OwnerRevokedBeforeFinalSourceReturn(
        Guid childId, IReadOnlyList<Guid> allowedParentIds,
        Guid revokedParentId, int revokeAfterReads) : ISiteCharacterAccessGateway
    {
        private int _reads;

        public Task<SiteCharacterAccessResult> GetAuthorizedCharacterAsync(
            Guid characterId, CancellationToken cancellationToken = default)
        {
            var count = Interlocked.Increment(ref _reads);
            if (characterId != childId && !allowedParentIds.Contains(characterId) ||
                characterId == revokedParentId && count > revokeAfterReads)
                return Task.FromResult(new SiteCharacterAccessResult(
                    SiteCharacterAccessStatus.NotFoundOrNotOwned));
            return Task.FromResult(SiteCharacterAccessResult.Authorized(
                new SiteCharacterProjection(characterId, "Owner-visible character",
                    SiteCharacterLifecycleState.Active, null, [])));
        }
    }

    private sealed class MultipleOwnerParentAccess(
        Guid childId, IReadOnlyList<Guid> allowedParentIds) : ISiteCharacterAccessGateway
    {
        public Task<SiteCharacterAccessResult> GetAuthorizedCharacterAsync(
            Guid characterId, CancellationToken cancellationToken = default)
        {
            if (characterId == childId || allowedParentIds.Contains(characterId))
                return Task.FromResult(SiteCharacterAccessResult.Authorized(
                    new SiteCharacterProjection(characterId, "Owner-visible character",
                        SiteCharacterLifecycleState.Active, null, [])));
            return Task.FromResult(new SiteCharacterAccessResult(
                SiteCharacterAccessStatus.NotFoundOrNotOwned));
        }
    }

    private sealed class RevocableDmScope(Guid allowedCharacterId)
        : ISiteOriginDmAccessGateway
    {
        public bool Allow { get; set; } = true;

        public Task<SiteOriginDmAccessResult> CheckAsync(
            Guid campaignId, Guid characterId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Allow && campaignId == Campaign &&
                            characterId == allowedCharacterId
                ? new SiteOriginDmAccessResult(SiteOriginDmAccessStatus.Authorized,
                    Actor, campaignId, characterId)
                : new SiteOriginDmAccessResult(SiteOriginDmAccessStatus.NotAuthorized));
    }

    private sealed class TestDmScope(bool allow) : ISiteOriginDmAccessGateway
    {
        public Task<SiteOriginDmAccessResult> CheckAsync(
            Guid campaignId, Guid characterId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(allow && campaignId == Campaign
                ? new SiteOriginDmAccessResult(SiteOriginDmAccessStatus.Authorized,
                    Actor, campaignId, characterId)
                : new SiteOriginDmAccessResult(SiteOriginDmAccessStatus.NotAuthorized));
    }

    private static async Task<string[]> FiveNativeHumanElfOffers(
        INativeRulesCoreGateway native, string fingerprint)
    {
        using var document = JsonDocument.Parse(HumanElf);
        var preview = await native.PreviewNativeOriginAsync(
            JsonSerializer.SerializeToElement(new
            {
                rulesetId = "first-party-001",
                fingerprint,
                proposal = document.RootElement
            }, Wire), CancellationToken.None);
        var candidates = preview["result"]?["evaluatedProposal"]?["candidates"]?
            .AsArray() ?? throw new InvalidOperationException("No real native Origin candidates.");
        var paths = new (string Species, string Path)[]
        {
            ("species.human", "/creatureType"),
            ("species.elf", "/size"),
            ("species.human", "/walkingSpeedFeet"),
            ("species.elf", "/traits/0"),
            ("species.human", "/traits/2")
        };
        return paths.Select(choice =>
            candidates.Single(candidate =>
                candidate?["identity"]?["occurrence"]?["source"]?["id"]?
                    .GetValue<string>() == choice.Species &&
                candidate?["identity"]?["occurrence"]?["occurrencePath"]?
                    .GetValue<string>() == choice.Path)!["id"]!.GetValue<string>())
            .ToArray();
    }

    private sealed class HttpNativeGateway(HttpClient http, string? malformedReply = null,
        Func<int, Task>? afterPreview = null,
        Func<Task>? afterEvaluation = null, bool allowLedgerTransitions = false) : INativeRulesCoreGateway
    {
        private int _previewCount;

        public async Task<JsonNode> PreviewNativeOriginAsync(
            JsonElement request, CancellationToken cancellationToken)
        {
            var response = await SendAsync(
                "/api/mechanics/v1/origins/preview", request, cancellationToken);
            if (afterPreview is not null)
                await afterPreview(Interlocked.Increment(ref _previewCount));
            return response;
        }

        public async Task<JsonNode> EvaluateApprovedMixedOriginAsync(
            JsonElement request, CancellationToken cancellationToken)
        {
            var evaluated = await SendAsync(
                "/api/mechanics/v1/origins/evaluate-approved-mixed",
                request, cancellationToken);
            if (afterEvaluation is not null)
                await afterEvaluation();
            return evaluated;
        }

        private async Task<JsonNode> SendAsync(
            string path, JsonElement request, CancellationToken cancellationToken, bool allowUnprocessable = false)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(request, options: Wire)
            };
            Authorize(message);
            using var response = await http.SendAsync(message, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode && !(allowUnprocessable && (int)response.StatusCode == 422))
                throw new RulesCoreGatewayException(
                    $"Real Rules Core returned {(int)response.StatusCode} at {path}: {body}");
            var json = JsonNode.Parse(body) ??
                throw new RulesCoreGatewayException("Real Rules Core returned no JSON.");
            if (!response.IsSuccessStatusCode && json is JsonObject rejected)
                rejected["hostRejected"] = true;
            var preview = path.EndsWith("/origins/preview", StringComparison.Ordinal);
            var evaluation = path.EndsWith("/origins/evaluate-approved-mixed",
                StringComparison.Ordinal);
            if (malformedReply == "preview-fingerprint" && preview ||
                malformedReply == "evaluation-fingerprint" && evaluation)
                json["fingerprint"] = "unreviewed-native-fingerprint";
            else if (malformedReply == "preview-missing-freshness" && preview ||
                     malformedReply == "evaluation-missing-freshness" && evaluation)
                json.AsObject().Remove("contentChangedSinceRequest");
            else if (malformedReply == "preview-duplicate-offer" && preview)
            {
                var offers = json["result"]!["evaluatedProposal"]!["candidates"]!.AsArray();
                offers.Add(offers[0]!.DeepClone());
            }
            else if (malformedReply == "evaluation-grant-wrong-decision" && evaluation)
            {
                // Preserve every actual native value, source candidate and
                // configuration while corrupting only its approval provenance.
                // Both configurations must agree so the exact-ruling check,
                // rather than the Underlying/Current equality guard, rejects it.
                var profile = json["result"]!["profile"]!;
                foreach (var part in new[] { "underlying", "current" })
                    profile[part]!["inherentGrants"]![0]!["authorization"]![
                        "tableDecisionId"] = "unrelated-approval";
            }
            return json;
        }

        public async Task<JsonNode> GetNativeRulesetAsync(CancellationToken ct)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get, "/api/mechanics/v1/ruleset");
            Authorize(request);
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new RulesCoreGatewayException(
                    $"Real Rules Core ruleset returned {(int)response.StatusCode}: {body}");
            return JsonNode.Parse(body) ??
                throw new RulesCoreGatewayException("Real Core omitted ruleset JSON.");
        }

        public Task<JsonNode> PreviewNativeConstructAsync(JsonElement request, CancellationToken ct) =>
            SendAsync("/api/mechanics/v1/origins/construct/preview", request, ct);

        public async Task<JsonNode> DiscoverNativeOriginMethodsAsync(string fingerprint,
            string? creatureTypeId, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                "/api/mechanics/v1/origins/methods?fingerprint=" + Uri.EscapeDataString(fingerprint) +
                (creatureTypeId is null ? "" : "&creatureTypeId=" + Uri.EscapeDataString(creatureTypeId)));
            Authorize(request);
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new RulesCoreGatewayException(
                    $"Real Core method discovery returned {(int)response.StatusCode}: {body}");
            return JsonNode.Parse(body) ?? throw new RulesCoreGatewayException("Real Core omitted method discovery.");
        }

#if FUNCTIONAL_B_ESTABLISHMENT
        public Task<JsonNode> PreviewVerifiedBiologicalOriginAsync(JsonElement request, CancellationToken ct) =>
            SendAsync("/api/mechanics/v1/origins/biological/verified-preview", request, ct);

        public Task<JsonNode> PlanVerifiedConstructOperatingAsync(JsonElement request, CancellationToken ct) =>
            SendAsync("/api/mechanics/v1/origins/construct/operating/plan", request, ct);
#endif

        public Task<JsonNode> PreviewDirectInnateSpellLedgerBootstrapAsync(
            JsonElement request, CancellationToken ct) =>
            SendAsync("/api/mechanics/v1/origins/innate-spells/ledger/initialize-preview",
                request, ct);
        public Task<JsonNode> PreviewDirectInnateSpellLedgerTransitionAsync(
            JsonElement request, CancellationToken ct) => allowLedgerTransitions
                ? SendAsync("/api/mechanics/v1/origins/innate-spells/ledger/transition-preview", request, ct,
                    allowUnprocessable: true)
                : Task.FromException<JsonNode>(new RulesCoreGatewayException("Native transition is not enabled in this fixture."));

        private static void Authorize(HttpRequestMessage message)
        {
            message.Headers.Add("X-Dorks-Tool-Auth-Ticket",
                "site-ticket-for-character-sheet");
            message.Headers.Add("X-Dorks-Tool-Auth-Introspection-Path",
                "/tool-host/registrations/rules-core/api/introspect");
        }

        public async Task<JsonNode> SearchNativeOptionsAsync(
            string fingerprint, string category, string? query, int limit, int offset,
            CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                "/api/mechanics/v1/catalog/options?fingerprint=" + Uri.EscapeDataString(fingerprint) +
                "&category=" + Uri.EscapeDataString(category) + "&q=" + Uri.EscapeDataString(query ?? "") +
                "&limit=" + limit + "&offset=" + offset);
            Authorize(request);
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            return JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
        }
        public Task<JsonNode> VerifyNativeLifeExperiencePlanAsync(JsonElement request, CancellationToken ct) =>
            SendAsync("/api/mechanics/v1/origins/life-experiences/verified-plan", request, ct, allowUnprocessable: true);
        public Task<JsonNode> EvaluateNativeAdvancementAsync(
            JsonElement request, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonNode> ProjectNativeCharacterAsync(
            JsonElement request, CancellationToken ct) =>
            SendAsync("/api/mechanics/v1/characters/project", request, ct);
    }

    private sealed class SiteTicketHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.True(request.Method == HttpMethod.Post ||
                request.Method == HttpMethod.Get);
            Assert.Equal("/tool-host/registrations/rules-core/api/introspect",
                request.RequestUri?.AbsolutePath);
            Assert.Equal("site-ticket-for-character-sheet",
                request.Headers.Authorization?.Parameter);
            var body = JsonSerializer.Serialize(new
            {
                contractVersion = 1,
                toolKey = "rules-core",
                siteMode = "dorks-and-dice",
                user = new { id = Actor.ToString("D") },
                delegatedFromToolKey = "character-sheet",
                privateTunnelSourceToolKey = (string?)null,
                campaigns = new[] { new { id = Campaign, name = "Real-core-test", role = "DM" } }
            }, Wire);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    /// <summary>
    /// Minimal actual Character Sheet endpoint host: Site roles are supplied
    /// by the fixed, authorized test actor; all database writes use PostgreSQL.
    /// </summary>
    private sealed class MixedOriginEndpointHost(
        WebApplication app, HttpClient client, RecordingOriginLogger logger)
        : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;
        public RecordingOriginLogger Logger { get; } = logger;

        public static async Task<MixedOriginEndpointHost> StartAsync(
            string connectionString, INativeRulesCoreGateway native, ISiteCharacterAccessGateway? owner = null)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddDbContext<CharacterSheetDbContext>(options =>
                options.UseNpgsql(connectionString));
            builder.Services.AddScoped<ICharacterBuildStore,
                PostgresCharacterBuildStore>();
            builder.Services.AddScoped<ICharacterOriginDraftStore,
                PostgresCharacterOriginDraftStore>();
            builder.Services.AddScoped<ICharacterAuthorizedOriginStore,
                PostgresCharacterAuthorizedOriginStore>();
            builder.Services.AddSingleton<ISiteOriginDmAccessGateway>(
                new TestDmScope(true));
            builder.Services.AddSingleton(native);
            builder.Services.AddSingleton<INativeRulesCoreGateway>(native);
            builder.Services.AddSingleton(TimeProvider.System);
            var originLogger = new RecordingOriginLogger();
            builder.Services.AddSingleton<ILogger<CharacterOriginMixedActivationService>>(
                originLogger);
            // Minimal APIs classify service parameters against the complete
            // application's DI registry when compiling the route group, even
            // though this test invokes only the mixed-activation endpoint.
            builder.Services.AddScoped<CharacterOriginDraftService>();
            builder.Services.AddScoped<CharacterOriginStateService>();
            builder.Services.AddScoped<CharacterOriginInitialActivationService>();
            builder.Services.AddScoped<CharacterOriginMixedReviewService>();
            builder.Services.AddScoped<CharacterOriginParentSnapshotService>();
            builder.Services.AddScoped<CharacterOriginParentNativeReviewService>();
            builder.Services.AddScoped<CharacterOriginParentSourceAlignmentService>();
            builder.Services.AddScoped<CharacterOriginMixedActivationService>();
            if (owner is not null)
            {
                builder.Services.AddSingleton(owner);
                builder.Services.AddScoped<SameOwnerBiologicalDonorService>();
                builder.Services.AddScoped<CustomOriginEstablishmentService>();
            }
            var app = builder.Build();
            if (owner is null) app.MapDeferredMixedOriginPrototypeEndpoints();
            else
            {
                app.MapCharacterOriginDraftEndpoints();
                app.MapCustomOriginEstablishmentEndpoints();
            }
            await app.StartAsync();
            var server = app.Services.GetRequiredService<IServer>();
            var url = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return new MixedOriginEndpointHost(app,
                new HttpClient { BaseAddress = new Uri(url) }, originLogger);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
        }
    }

    private static string Shape(Exception error) =>
        error.GetType().Name +
        (error is PostgresException postgres ? ":" + postgres.SqlState : "") +
        (error.InnerException is { } inner ? " -> " + Shape(inner) : "");

    private sealed class RecordingOriginLogger : ILogger<CharacterOriginMixedActivationService>
    {
        public List<Exception> Exceptions { get; } = [];
        public bool IsEnabled(LogLevel logLevel) => true;
        public IDisposable BeginScope<TState>(TState state) where TState : notnull =>
            NoopScope.Instance;
        public void Log<TState>(LogLevel logLevel, EventId eventId,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (exception is not null) Exceptions.Add(exception);
        }

        private sealed class NoopScope : IDisposable
        {
            public static readonly NoopScope Instance = new();
            public void Dispose() { }
        }
    }

    private sealed class RealCore(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public WebApplication App { get; } = app;
        public HttpClient Client { get; } = client;

        public static async Task<RealCore> StartAsync(Action<IServiceCollection>? configure = null)
        {
            var root = Environment.GetEnvironmentVariable("RULES_CORE_CONTENT_ROOT");
            if (string.IsNullOrWhiteSpace(root) ||
                !Directory.Exists(Path.Combine(root, "first-party-001", "native")))
                throw new InvalidOperationException(
                    "RULES_CORE_CONTENT_ROOT must contain the real Phase 5 native catalog.");
            var app = CoreApplication.Create([], builder =>
            {
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                builder.Configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["RulesCore:ApiSurface"] = "PublicOnly",
                        ["Rulesets:ContentRoot"] = root,
                        ["Rulesets:DefaultRuleset"] = "first-party-001",
                        ["ToolHost:BaseUrl"] = "https://site.test",
                    });
            }, services =>
            {
                services.AddHttpClient<CoreTicketValidator>()
                    .ConfigurePrimaryHttpMessageHandler(() => new SiteTicketHandler());
                configure?.Invoke(services);
            });
            await app.StartAsync();
            var server = app.Services.GetRequiredService<IServer>();
            var url = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return new RealCore(app, new HttpClient { BaseAddress = new Uri(url) });
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.DisposeAsync();
        }
    }
}
#endif
