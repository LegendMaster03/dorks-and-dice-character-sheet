using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

/// <summary>Actual persisted class authority. No client supplies an entitlement,
/// maximum, balance, class level, or prior receipt. The source is deliberately
/// not an action/clock/physical/target/roll authority.</summary>
public sealed class SiteNativeClassMagicEvidenceSource(CharacterBuildService builds,
    ICharacterStateStore states, INativeRulesCoreGateway core, SiteNativeMagicPlanClient client,
    IConfiguration configuration, CharacterPresentationService presentation,
    ICharacterInnateSpellLedgerStore innateLedgers, ICharacterAuthorizedOriginStore origins) : INativeMagicVerifiedEvidenceSource, INativeMagicEstablishmentVerifier
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value, Wire);
    // A configured signing key opts into this native advancement path; no
    // implicit default balance or acquisition-window policy.
    public bool AdvancementConfigured => !string.IsNullOrWhiteSpace(configuration["CharacterAuthority:MagicSigningKey"]);
    public bool IsConfigured => AdvancementConfigured;
    private bool? OpenAccess => bool.TryParse(configuration["CharacterAuthority:OpenSpellAccess"], out var enabled) ? enabled : null;
    public bool AcquisitionUsesCurrentLevel => AcquisitionConfigured;
    private bool AcquisitionConfigured => configuration["CharacterAuthority:SpellAcquisitionWindow"] == "current-earned-level" &&
        OpenAccess is not null;

    // Explicit opt-in to externally adjudicated owner table facts, analogous
    // to the existing short-rest path. This is NOT an encounter action ledger
    // or permission to infer missing physical, roll or target evidence.
    private bool TableCastingConfigured => AcquisitionConfigured &&
        configuration["CharacterAuthority:LocalCastingTablePolicy"] == CharacterMagicTableCastEvidence.LocalPolicy;

    // Separate explicit review of actual maintenance policies, not a
    // general entitlement to terminate any occurrence or advance the clock.
    private HashSet<string> ReviewedVoluntaryEndPolicies() =>
        configuration.GetSection("CharacterAuthority:ReviewedVoluntaryMagicEndPolicies").GetChildren()
            .Select(x => x.Value).OfType<string>().Where(x => x.Length is > 0 and <= 256)
            .Take(1000).ToHashSet(StringComparer.Ordinal);

    private sealed record ReviewedDefinition(string DefinitionId, string SpellId, string SourceRelease,
        int SourcePage, int TargetKind, int MinimumActualTier, int MaximumActualTier);

    private async Task<ReviewedDefinition[]> ReviewedDefinitionsAsync(string fingerprint, CancellationToken token)
    {
        if (!TableCastingConfigured) return [];
        try
        {
            var result = await core.GetReviewedLocalMagicDefinitionsAsync(fingerprint, token);
            if (result["contractVersion"]?.GetValue<int>() != 1 ||
                result["rulesetId"]?.GetValue<string>() != "first-party-001" ||
                result["fingerprint"]?.GetValue<string>() != fingerprint ||
                result["definitions"]?.Deserialize<ReviewedDefinition[]>(Wire) is not { Length: <= 100 } definitions ||
                definitions.Any(d => d is null || d.DefinitionId is not { Length: > 0 and <= 160 } ||
                    d.SpellId is not { Length: > 0 and <= 160 } ||
                    d.SourceRelease is not { Length: > 0 and <= 160 } || d.SourcePage <= 0 ||
                    d.TargetKind is not (0 or 1) || d.MinimumActualTier is < 1 or > 9 ||
                    d.MaximumActualTier < d.MinimumActualTier || d.MaximumActualTier > 9) ||
                definitions.Select(d => d.SpellId).Distinct(StringComparer.Ordinal).Count() != definitions.Length)
                return [];
            return definitions;
        }
        catch (RulesCoreGatewayException) { return []; }
    }

    public async Task<NativeMagicOwnerCapabilities?> GetCapabilitiesAsync(Guid characterId, string ownerId,
        string fingerprint, CancellationToken token)
    {
        if (!AdvancementConfigured) return null;
        var definitions = await ReviewedDefinitionsAsync(fingerprint, token);
        // Pending cast interruption must remain possible after a review is
        // withdrawn. New execution still requires a current approved definition.
        return new(ownerId, fingerprint, AcquisitionConfigured,
            TableCastingConfigured && (definitions.Length > 0 ||
                (await states.GetPendingTableCastsAsync(characterId, token)).Count > 0),
            ReviewedVoluntaryEndPolicies().Count > 0);
    }

    private async Task<(NativeMagicClassInput Input, JsonObject State, IReadOnlyList<CharacterEarnedClassLevelReceipt> Earned)?> LoadAsync(
        NativeMagicOwnerCapabilities authority, CharacterStateView saved,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> accepted, CancellationToken token)
    {
        if (!authority.Acquisition || !AcquisitionConfigured || OpenAccess is not bool open) return null;
        var build = await builds.GetAsync(saved.CharacterId, token);
        if (build.Status != CharacterBuildAccessStatus.Ready || build.View is not { } view ||
            NativeMagicClassInput.Build(view, saved, authority.Fingerprint) is not { } input) return null;
        var earned = await states.GetEarnedClassLevelReceiptsAsync(saved.CharacterId, token);
        if (input.VerifiedSpellState(saved, history, accepted, open, earned) is not { } spellState) return null;
        // Only a previously committed, exact earned level in the currently
        // selected source satisfies this explicitly configured window policy.
        var available = earned.Where(x => x.Fingerprint == authority.Fingerprint &&
            view.ProgressionEntries.Any(e => e.Id == x.OccurrenceId &&
                e.RuleConceptKey == x.ClassId && e.Level == x.ClassLevel)).ToArray();
        return (input, spellState, available);
    }

    // Ordinary and external opportunities share the same acquisition window.
    // Additional grants must be present in verified receipt-derived state.
    private static bool HasEarnedOpportunity(JsonObject opportunity, Guid occurrence,
        JsonObject state, IReadOnlyList<CharacterEarnedClassLevelReceipt> earned)
    {
        var classId = opportunity["classId"]?.GetValue<string>();
        var level = opportunity["classLevel"]?.GetValue<int>();
        if (!earned.Any(e => e.OccurrenceId == occurrence && e.ClassId == classId && e.ClassLevel == level))
            return false;
        var grantId = opportunity["grantOccurrenceId"]?.GetValue<string>();
        if (grantId is null) return true;
        return state["additionalGrants"] is JsonArray grants && grants.OfType<JsonObject>().Any(g =>
            g["grantOccurrenceId"]?.GetValue<string>() == grantId &&
            g["sourceId"]?.GetValue<string>() == opportunity["grantSourceId"]?.GetValue<string>() &&
            g["targetClassId"]?.GetValue<string>() == classId &&
            g["targetOccurrenceId"]?.GetValue<string>() == occurrence.ToString("D") &&
            g["grantedAtClassLevel"]?.GetValue<int>() == level);
    }

    private static JsonElement Context(NativeMagicOwnerCapabilities owner, CharacterStateView saved,
        NativeMagicClassInput input, JsonObject state) => Element(new {
            ownerId = owner.OwnerId, characterId = saved.CharacterId.ToString("D"),
            revision = saved.MutationRevision, character = input.Character, state
        });

    public Task<NativeMagicAccessView?> ReadAccessAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, IReadOnlyList<CharacterSpellAcquisitionReceipt> history,
        IReadOnlyList<string> acceptedEvents, CancellationToken token) =>
        ReadAccessCoreAsync(authority, saved, history, acceptedEvents, token, includeAccuracy: true);

    private async Task<NativeMagicAccessView?> ReadAccessCoreAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, IReadOnlyList<CharacterSpellAcquisitionReceipt> history,
        IReadOnlyList<string> acceptedEvents, CancellationToken token, bool includeAccuracy)
    {
        var loaded = await LoadAsync(authority, saved, history, acceptedEvents, token);
        if (loaded is not { } data) return null;
        var context = Context(authority, saved, data.Input, data.State);
        var result = await client.PlanAsync(authority, saved, new("access", "access:" + Guid.NewGuid().ToString("D"),
            new(Acquisition: context)), token);
        if (result?["status"]?.GetValue<string>() != "resolved" ||
            result["committed"]?.GetValue<bool>() != false ||
            result["rulesetId"]?.GetValue<string>() != "first-party-001" ||
            result["ownerId"]?.GetValue<string>() != authority.OwnerId ||
            result["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
            result["expectedRevision"]?.GetValue<long>() != saved.MutationRevision ||
            result["fingerprint"]?.GetValue<string>() != authority.Fingerprint ||
            result["entitlements"] is not JsonArray grants || result["opportunities"] is not JsonArray opportunities)
            return null;
        var reviewedDefinitions = authority.Casting ? await ReviewedDefinitionsAsync(authority.Fingerprint, token) : [];
        var entitlements = new List<NativeMagicEntitlementView>();
        // LoadAsync already validates receipt history. Preserve acquisition provenance
        // separately from the source of the resulting casting entitlement.
        var acquisitions = CharacterSpellAcquisitionReceipt.Replay(history)
            .ToDictionary(receipt => receipt.EventId, StringComparer.Ordinal);
        foreach (var grant in grants.OfType<JsonObject>())
        {
            if (grant["access"] is not JsonObject access || access["facts"] is not JsonObject facts ||
                access["spellId"]?.GetValue<string>() is not { } spell ||
                access["grantId"]?.GetValue<string>() is not { } grantId ||
                access["sourceId"]?.GetValue<string>() is not { } sourceId ||
                access["occurrenceId"]?.GetValue<string>() is not { } occurrence ||
                access["castingAbility"]?.GetValue<string>() is not { } ability ||
                facts["level"]?.GetValue<int>() is not int level ||
                access["compatibleMethods"]?.Deserialize<int[]>(Wire) is not { } methods ||
                grant["paymentRoute"]?.GetValue<string>() is not { } payment)
                return null;
            var definition = data.Input.Managed is not null && payment == "ordinary" && methods.Contains(0) &&
                facts["material"]?.GetValue<bool>() == false &&
                data.Earned.Any(e => e.OccurrenceId.ToString("D") == occurrence)
                ? reviewedDefinitions.SingleOrDefault(d => d.SpellId == spell) : null;
            var acquisitionEventId = grant["acquisitionEventId"]?.GetValue<string>();
            CharacterSpellAcquisitionReceipt? acquisition = null;
            if (acquisitionEventId is not null &&
                (!acquisitions.TryGetValue(acquisitionEventId, out acquisition) ||
                 acquisition.OccurrenceId.ToString("D") != occurrence || acquisition.SpellId != spell))
                return null;
            var attackStatus = grant["attackProfile"]?["status"]?.GetValue<string>();
            var attackDelivery = grant["attackProfile"]?["delivery"]?.GetValue<string>();
            if (attackStatus == "attack" && attackDelivery is not ("melee" or "ranged"))
                attackStatus = "unresolved";
            entitlements.Add(new(spell, grantId, sourceId, occurrence, ability, level, methods, payment,
                acquisitionEventId, facts["verbal"]?.GetValue<bool>() == true,
                facts["somatic"]?.GetValue<bool>() == true, facts["material"]?.GetValue<bool>() == true,
                definition?.MinimumActualTier, definition?.MaximumActualTier,
                acquisition?.GrantSourceId, acquisition?.GrantOccurrenceId,
                attackStatus, attackStatus == "attack" ? attackDelivery : null,
                AttackAccuracyReason: attackStatus == "unresolved"
                    ? "Native spell attack profile requires separate review." : null));
        }
        // The independent verified access read establishes entitlement, not
        // effective ability, armor or condition contributions. Join the current
        // owner projection at the same root and catalog revision.
        long? accuracyOriginRevision = null;
        if (includeAccuracy && entitlements.Any(e => e.AttackProfileStatus == "attack"))
        {
            // Optional presentation must not break the established spell
            // access/acquisition/payment authority if the attack read fails.
            CharacterPresentationResult? accuracy = null;
            try { accuracy = await presentation.GetAsync(saved.CharacterId, token); }
            catch (Exception e) when (e is RulesCoreGatewayException or InvalidOperationException or
                JsonException or ArgumentException or NotSupportedException or FormatException or OverflowException)
            { }

            if (accuracy?.Status == CharacterPresentationAccessStatus.Ready &&
                accuracy.DecisionPrimary is { OriginRevision: > 0 } primary &&
                primary.CharacterId == saved.CharacterId &&
                primary.CharacterRevision == saved.MutationRevision &&
                primary.Fingerprint == authority.Fingerprint &&
                accuracy.View?.Mechanics?.OrdinarySpellAccuracy is { } basis)
            {
                accuracyOriginRevision = primary.OriginRevision;
                for (var i = 0; i < entitlements.Count; i++)
                {
                    var grant = entitlements[i];
                    if (grant.AttackProfileStatus != "attack") continue;
                    var option = basis.SingleOrDefault(o => o.GoverningAbility == grant.CastingAbility);
                    if (option is not null && Guid.TryParseExact(grant.OccurrenceId, "D", out var occurrence) &&
                        primary.Primary.GetProperty("advancements").EnumerateArray().Any(a =>
                            a.GetProperty("occurrenceId").GetString() == occurrence.ToString("D")))
                        entitlements[i] = grant with
                        {
                            AttackAccuracy = option with { Delivery = grant.AttackDelivery! }
                        };
                }
            }
            for (var i = 0; i < entitlements.Count; i++)
                if (entitlements[i] is { AttackProfileStatus: "attack", AttackAccuracy: null } unresolved)
                    entitlements[i] = unresolved with
                    {
                        AttackAccuracyReason = "Verified ability, armor or attack effect coverage is unavailable."
                    };
        }
        // Prefer the exact repertoire from the already verified Core access
        // response. A separate public preview cannot reconstruct earned
        // source-scoped method grants. Retain the old preview only for older
        // Core deployments which do not yet expose this additive field.
        JsonArray repertoires;
        if (result["classRepertoires"] is JsonArray verifiedRepertoires)
        {
            if (result["status"]?.GetValue<string>() != "resolved" ||
                result["rulesetId"]?.GetValue<string>() != "first-party-001")
                return null;
            repertoires = verifiedRepertoires;
        }
        else
        {
            if (result["classRepertoires"] is not null) return null;
            var character = data.Input.Character.DeepClone().AsObject();
            character["learnedSpellSelections"] = JsonSerializer.SerializeToNode(
                CharacterSpellAcquisitionReceipt.Replay(history).Select(r => new {
                    occurrenceId = r.OccurrenceId.ToString("D"), spellId = r.SpellId }), Wire);
            var preview = await core.PreviewNativeSpellcastingAsync(Element(new { character,
                ordinaryProfile = data.Input.SelectedProfile, highTierMask = data.Input.Managed?.HighTierMask }), token);
            if (preview["fingerprint"]?.GetValue<string>() != authority.Fingerprint ||
                preview["rulesetId"]?.GetValue<string>() != "first-party-001" ||
                preview["contractVersion"]?.GetValue<int>() != 1 ||
                preview["result"]?["access"]?["classRepertoires"] is not JsonArray legacyRepertoires) return null;
            repertoires = legacyRepertoires;
        }
        var available = new List<NativeMagicOpportunityView>();
        foreach (var opportunity in opportunities.OfType<JsonObject>())
        {
            if (!Guid.TryParseExact(opportunity["occurrenceId"]?.GetValue<string>(), "D", out var occurrence) ||
                opportunity["classId"]?.GetValue<string>() is not { } classId ||
                opportunity["classLevel"]?.GetValue<int>() is not int classLevel ||
                opportunity["id"]?.GetValue<string>() is not { } id ||
                opportunity["operation"]?.GetValue<int>() is not int op ||
                opportunity["category"]?.GetValue<int>() is not int category ||
                opportunity["maximumAccessLevel"]?.GetValue<int>() is not int max ||
                !HasEarnedOpportunity(opportunity, occurrence, data.State, data.Earned)) continue;
            var repertoire = repertoires.OfType<JsonObject>().SingleOrDefault(x => x["occurrenceId"]?.GetValue<string>() == occurrence.ToString("D"));
            var candidates = opportunity["candidates"] as JsonArray;
            if (candidates is null && repertoire?["status"]?.GetValue<string>() == "resolved")
                candidates = repertoire["eligibleCandidates"] as JsonArray;
            if (candidates is null) continue;
            var scoped = entitlements.Where(e => e.OccurrenceId == occurrence.ToString("D") &&
                e.AcquisitionEventId is not null &&
                (e.PaymentRoute == "mystic-arcanum") == (category == 2)).ToArray();
            var eligible = candidates.OfType<JsonObject>().Where(c => c["spellId"]?.GetValue<string>() is not null &&
                c["facts"]?["level"]?.GetValue<int>() is int tier && tier <= max && (tier == 0) == (category == 0) &&
                !scoped.Any(e => e.SpellId == c["spellId"]?.GetValue<string>()))
                .Select(c => new NativeMagicCandidateView(c["spellId"]!.GetValue<string>(),
                    c["facts"]!["level"]!.GetValue<int>())).ToArray();
            available.Add(new(id, classId, occurrence, classLevel, op, max, category,
                eligible, scoped.Where(e => (e.Level == 0) == (category == 0)).ToArray(),
                opportunity["grantSourceId"]?.GetValue<string>(), opportunity["grantOccurrenceId"]?.GetValue<string>()));
        }
        // Read-only results must not be published at a newer root revision.
        var pending = authority.Casting ? await states.GetPendingTableCastsAsync(saved.CharacterId, token) : [];
        if (pending.Count > 1) return null;
        NativePendingTableCastView? pendingView = pending.SingleOrDefault() is { TableEvidence: { } table } receipt
            && table.ActorId.ToString("D") == authority.OwnerId
            ? new(receipt.Event.Context.Identity, table.RollRequirement, table.Facts.GestureManipulatorId) : null;
        var pactTier = repertoires.OfType<JsonObject>().SingleOrDefault(repertoire =>
            repertoire["classId"]?.GetValue<string>() == "class.warlock")?["maximumAccessLevel"]?.GetValue<int>();
        var fresh = await states.GetAsync(saved.CharacterId, token);
        if (accuracyOriginRevision is long originRevision &&
            (await origins.GetAsync(saved.CharacterId, token))?.Revision != originRevision)
            for (var i = 0; i < entitlements.Count; i++)
                if (entitlements[i].AttackAccuracy is not null)
                    entitlements[i] = entitlements[i] with
                    {
                        AttackAccuracy = null,
                        AttackAccuracyReason = "Origin changed during accuracy calculation; reload verified access."
                    };
        return fresh?.MutationRevision == saved.MutationRevision
            ? new("resolved", saved.MutationRevision, entitlements, available,
                authority.Casting && (pendingView is not null || entitlements.Any(e => e.ReviewedMinimumTier is not null)),
                PendingCast: pendingView, TablePaymentAvailable: TableCastingConfigured && pendingView is null,
                PactPaymentTier: pactTier,
                TableOrdinaryRestAvailable: TableCastingConfigured && pendingView is null && data.Input.Managed is not null)
            : null;
    }

    public async Task<NativeVerifiedMagicEvidence?> PrepareAcquisitionAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeSpellAcquisitionIntent intent,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> acceptedEvents,
        CancellationToken token)
    {
        var loaded = await LoadAsync(authority, saved, history, acceptedEvents, token);
        if (loaded is not { } data || acceptedEvents.Contains(intent.EventId, StringComparer.Ordinal)) return null;
        var context = Context(authority, saved, data.Input, data.State);
        var access = await client.PlanAsync(authority, saved, new("access", "access:" + Guid.NewGuid().ToString("D"),
            new(Acquisition: context)), token);
        if (access?["opportunities"] is not JsonArray opportunities) return null;
        var matches = opportunities.OfType<JsonObject>().Where(x => x["id"]?.GetValue<string>() == intent.OpportunityId &&
            x["occurrenceId"]?.GetValue<string>() == intent.OccurrenceId.ToString("D") &&
            x["operation"]?.GetValue<int>() == (intent.PriorAcquisitionEventId is null ? 0 : intent.SpellId is null ? 2 : 1) &&
            HasEarnedOpportunity(x, intent.OccurrenceId, data.State, data.Earned)).Take(2).ToArray();
        if (matches.Length != 1) return null;
        var command = Element(new { eventId = intent.EventId, expectedRevision = saved.MutationRevision,
            opportunityId = intent.OpportunityId, occurrenceId = intent.OccurrenceId.ToString("D"),
            operation = intent.PriorAcquisitionEventId is null ? 0 : intent.SpellId is null ? 2 : 1,
            spellId = intent.SpellId, priorAcquisitionEventId = intent.PriorAcquisitionEventId });
        return new("acquisition", intent.EventId, new(Acquisition: context, AcquisitionCommand: command));
    }

    public async Task<NativeMagicAdvancementEvidence?> PrepareAdvancementAsync(NativeMagicOwnerCapabilities authority,
        CharacterBuildView build, CharacterStateView saved, CharacterAdvancementPlanView reviewed,
        CharacterClassAdvancementRequest request, Guid occurrenceId, string eventId, CancellationToken token)
    {
        if (!AdvancementConfigured || reviewed.NativeFingerprint != authority.Fingerprint ||
            saved.MutationRevision is not >= 0 ||
            NativeMagicClassInput.Build(build, saved, authority.Fingerprint) is not { } prior ||
            NativeMagicClassInput.Build(build, saved, authority.Fingerprint, reviewed, request, occurrenceId) is not { } next)
            return null;
        var accepted = await states.GetVerifiedEventIdsAsync(saved.CharacterId, token);
        var history = await states.GetSpellAcquisitionReceiptsAsync(saved.CharacterId, token);
        if (accepted.Count > 16384 || accepted.Contains(eventId, StringComparer.Ordinal)) return null;
        JsonObject? spellState = null;
        if (history.Count > 0 || OpenAccess is not null)
        {
            var earned = await states.GetEarnedClassLevelReceiptsAsync(saved.CharacterId, token);
            if (OpenAccess is not bool open || prior.VerifiedSpellState(saved, history, accepted, open, earned) is not { } verified)
                return null;
            spellState = verified;
        }
        var profile = prior.SelectedProfile switch { "spell-points" => (int?)0, "spell-slots" => 1, _ => null };
        var op = prior.Managed is null ? 0 : 2;
        if (op == 0)
        {
            var before = await PreviewAsync(prior, authority.Fingerprint, token);
            if (before?["status"]?.GetValue<string>() != "resolved" ||
                before["effectiveLevel"]?.GetValue<int>() != 0) return null;
            var after = await PreviewAsync(next, authority.Fingerprint, token);
            if (after?["status"]?.GetValue<string>() == "resolved" && after["effectiveLevel"]?.GetValue<int>() == 0)
                return new(-1);
            if (after?["effectiveLevel"]?.GetValue<int>() is not (> 0)) return null;
        }
        JsonObject? nextSpellState = null;
        if (reviewed.RequiresResolvedDecisions)
        {
            if (reviewed.ClassDecisionResponse is not { } response ||
                NativeMagicAdvancementTranslator.ReadClassDecisions(response, saved, reviewed, occurrenceId,
                    authority.Fingerprint) is not { } decisions) return null;
            if (spellState is not null)
            {
                var advanced = next.WithProspectiveClassGrants(spellState, decisions,
                    reviewed.ClassConceptKey, occurrenceId, reviewed.TargetClassLevel);
                if (advanced is null) return null;
                if (op == 0) spellState = advanced;
                else nextSpellState = advanced;
            }
        }
        int? balancePolicy = configuration["CharacterAuthority:OrdinaryAdvancementBalancePolicy"] switch {
            "preserve-remaining" => 0, "preserve-expenditure" => 1, _ => null
        };
        var context = Element(new {
            ownerId = authority.OwnerId, characterId = saved.CharacterId.ToString("D"), revision = saved.MutationRevision,
            character = op == 0 ? next.Character : prior.Character, hasManagedState = prior.Managed is not null,
            profile, highTierMask = prior.Managed?.HighTierMask, priorCharacter = op == 0 ? prior.Character : null,
            nextCharacter = op == 2 ? next.Character : null, spellState, nextSpellState, acceptedEventIds = accepted
        });
        var command = Element(new { eventId, expectedRevision = saved.MutationRevision, operation = op,
            occurrenceId = occurrenceId.ToString("D"), advancementBalancePolicy = op == 2 ? balancePolicy : null });
        return new(op, new("ordinary", eventId, new(Ordinary: context, OrdinaryCommand: command)));
    }

    public Task<NativeMagicEstablishmentPlan?> PlanInitialAsync(Guid characterId,
        CharacterEstablishmentRequest request, CharacterStateView saved, CancellationToken token) =>
        PlanInitialWithDecisionsAsync(characterId, request, saved, null, token);

    public async Task<NativeMagicEstablishmentPlan?> PlanInitialWithDecisionsAsync(Guid characterId,
        CharacterEstablishmentRequest request, CharacterStateView saved,
        CharacterEarnedClassDecisions? decisions, CancellationToken token)
    {
        // The aggregate establishment provider has already independently
        // reviewed mandatory class choices, Origin and whole-character
        // requirements. It calls this only for a real creation candidate.
        var actual = await client.IdentifyAsync(characterId, token);
        if (!AdvancementConfigured || actual is not { } identity || identity.Fingerprint != request.Fingerprint ||
            saved.CharacterId != characterId || saved.MutationRevision != request.ExpectedCharacterRevision)
            return null;
        var build = await builds.GetAsync(characterId, token);
        if (build.Status != CharacterBuildAccessStatus.Ready || build.View is not { } view ||
            view.ProgressionEntries.Count != 1 || view.ProgressionEntries[0] is not { Level: 1, Ordinal: 0 } track ||
            NativeMagicClassInput.Build(view, saved, identity.Fingerprint) is not { Managed: null } prospective ||
            (saved.RulesInputs ?? []).Any(r => r.Kind == CharacterRulesInputKinds.KnownSpell || CharacterNativeMagicKeys.IsLearned(r.Key))) return null;
        var accepted = await states.GetVerifiedEventIdsAsync(characterId, token);
        if (accepted.Count > 16384 || (await states.GetEarnedClassLevelReceiptsAsync(characterId, token)).Count != 0 ||
            (await states.GetSpellAcquisitionReceiptsAsync(characterId, token)).Count != 0) return null;
        var eventId = NativeMagicEstablishmentPlan.EventId(request.RequestId);
        if (accepted.Contains(eventId, StringComparer.Ordinal)) return null;
        var earned = new CharacterEarnedClassLevelReceipt(eventId, request.ExpectedCharacterRevision,
            identity.Fingerprint, track.Id, track.RuleConceptKey, 1, decisions);
        if (decisions is not null && (decisions.ExpectedOriginRevision != request.ExpectedOriginRevision ||
            decisions.RulesetId != request.RulesetId)) return null;
        _ = earned.Encode();
        JsonObject? initialSpellState = null;
        if (AcquisitionConfigured && OpenAccess is bool open)
        {
            initialSpellState = prospective.VerifiedSpellState(saved, [], accepted, open, []);
            if (initialSpellState is null) return null;
            if (decisions is not null)
            {
                initialSpellState = prospective.WithProspectiveClassGrants(initialSpellState, decisions,
                    track.RuleConceptKey, track.Id, 1);
                if (initialSpellState is null) return null;
            }
        }
        var after = await PreviewAsync(prospective, identity.Fingerprint, token);
        if (after?["status"]?.GetValue<string>() == "resolved" && after["effectiveLevel"]?.GetValue<int>() == 0)
            return new(characterId, request.RequestId, earned, null);
        if (after?["effectiveLevel"]?.GetValue<int>() is not (> 0)) return null;
        // The saved choice is prospective, not yet an earned class level.
        // Zero earned levels is independently established by creation status
        // and absence of any earned/magic state, not by missing balances alone.
        var prior = prospective.Character.DeepClone().AsObject();
        prior["advancements"] = new JsonArray();
        prior["selectedOptions"] = new JsonArray();
        prior["abilityImprovements"] = new JsonObject();
        var profile = prospective.SelectedProfile switch { "spell-points" => (int?)0, "spell-slots" => 1, _ => null };
        var context = Element(new { ownerId = identity.OwnerId, characterId = characterId.ToString("D"),
            revision = saved.MutationRevision, character = prospective.Character, hasManagedState = false,
            profile, priorCharacter = prior, spellState = initialSpellState, acceptedEventIds = accepted });
        var command = Element(new { eventId, expectedRevision = saved.MutationRevision,
            operation = 0, occurrenceId = track.Id.ToString("D") });
        var caps = new NativeMagicOwnerCapabilities(identity.OwnerId, identity.Fingerprint, false, false, false);
        var result = await client.PlanAsync(caps, saved, new("ordinary", eventId,
            new(Ordinary: context, OrdinaryCommand: command)), token);
        var batch = result is null ? null : NativeOrdinaryCastingPlanTranslator.TranslateVerifiedOperation(
            saved, identity.OwnerId, identity.Fingerprint, eventId, 0, result);
        return batch?.OrdinaryCasting is { Expected: null } ordinary
            ? new(characterId, request.RequestId, earned, ordinary.Next) : null;
    }

    private async Task<JsonNode?> PreviewAsync(NativeMagicClassInput input, string fingerprint, CancellationToken token)
    {
        var result = await core.PreviewNativeSpellcastingAsync(Element(new {
            character = input.Character, ordinaryProfile = input.SelectedProfile, highTierMask = input.Managed?.HighTierMask
        }), token);
        return result["contractVersion"]?.GetValue<int>() == 1 && result["rulesetId"]?.GetValue<string>() == "first-party-001" &&
            result["fingerprint"]?.GetValue<string>() == fingerprint && result["committed"]?.GetValue<bool>() == false
            ? result["result"]?["ordinary"] : null;
    }

    public async Task<CharacterVerifiedIntegerBatch?> PlanTablePaymentAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeTableSpellPaymentIntent intent, CancellationToken token)
    {
        if (!TableCastingConfigured || !intent.CompletedAtTable || saved.MutationRevision != intent.ExpectedRevision ||
            (await states.GetPendingTableCastsAsync(saved.CharacterId, token)).Count != 0) return null;
        var history = await states.GetSpellAcquisitionReceiptsAsync(saved.CharacterId, token);
        var events = await states.GetVerifiedEventIdsAsync(saved.CharacterId, token);
        var access = await ReadAccessCoreAsync(authority, saved, history, events, token, includeAccuracy: false);
        var entitlement = access?.Entitlements?.SingleOrDefault(row => row.GrantId == intent.GrantId &&
            row.SpellId == intent.SpellId && row.OccurrenceId == intent.OccurrenceId.ToString("D") &&
            row.CompatibleMethods.Contains(intent.Method) && row.Level > 0 && row.Level <= intent.ActualTier);
        if (entitlement is null || entitlement.PaymentRoute is not ("ordinary" or "pact-magic" or "mystic-arcanum") ||
            await LoadAsync(authority, saved, history, events, token) is not { } data) return null;
        var managed = data.Input.Managed;
        int? profile = managed?.Profile switch { "spell-points" => 0, "spell-slots" => 1, _ => null };
        var context = Element(new { authority.OwnerId, characterId = saved.CharacterId.ToString("D"),
            revision = saved.MutationRevision, character = data.Input.Character, hasManagedState = managed is not null,
            profile, highTierMask = managed?.HighTierMask, spellState = data.State, acceptedEventIds = events });
        var command = Element(new { intent.EventId, intent.ExpectedRevision, operation = 1,
            occurrenceId = intent.OccurrenceId.ToString("D"), intent.SpellId, intent.Method, intent.ActualTier, intent.GrantId });
        var result = await client.PlanAsync(authority, saved, new("table-payment", intent.EventId,
            new(Ordinary: context, OrdinaryCommand: command)), token);
        if (result is null) return null;
        if (entitlement.PaymentRoute == "ordinary")
            return NativeOrdinaryCastingPlanTranslator.TranslateVerifiedOperation(saved, authority.OwnerId,
                authority.Fingerprint, intent.EventId, 1, result, intent.GrantId, entitlement.AcquisitionEventId);

        var resourceId = entitlement.PaymentRoute == "pact-magic"
            ? "resource.pact-magic" : "resource.mystic-arcanum." + entitlement.Level;
        var current = saved.RulesInputs?.SingleOrDefault(row => row.Kind == CharacterRulesInputKinds.Resource &&
            row.Key == resourceId)?.IntegerValue;
        if (current is not (> 0) || result["status"]?.GetValue<string>() != "resolved" ||
            result["committed"]?.GetValue<bool>() != false || result["operation"]?.GetValue<int>() != 1 ||
            result["ownerId"]?.GetValue<string>() != authority.OwnerId ||
            result["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
            result["rulesetId"]?.GetValue<string>() != "first-party-001" ||
            result["fingerprint"]?.GetValue<string>() != authority.Fingerprint ||
            result["expectedRevision"]?.GetValue<long>() != intent.ExpectedRevision ||
            result["eventId"]?.GetValue<string>() != intent.EventId ||
            result["grantId"]?.GetValue<string>() != intent.GrantId ||
            result["acquisitionEventId"]?.GetValue<string>() != entitlement.AcquisitionEventId ||
            result["previousIndependentBalance"]?.GetValue<int>() != current ||
            result["independentPayment"] is not JsonObject payment || payment["status"]?.GetValue<string>() != "resolved" ||
            payment["resourceId"]?.GetValue<string>() != resourceId ||
            payment["current"]?.GetValue<int>() is not int next || next < 0 || next >= current)
            return null;
        return new(intent.ExpectedRevision, [intent.EventId], [
            new(CharacterIntegerStateMutationTarget.Resource, CharacterIntegerStateMutationOperation.Set,
                next, resourceId, ExpectedValue: current)]);
    }

    public async Task<NativeTableOrdinaryRestPlan?> PlanTableOrdinaryRestAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeTableOrdinaryRestIntent intent, CancellationToken token)
    {
        if (!TableCastingConfigured || !intent.CompletedLongRest || saved.MutationRevision != intent.ExpectedRevision ||
            (await states.GetPendingTableCastsAsync(saved.CharacterId, token)).Count != 0) return null;
        var build = await builds.GetAsync(saved.CharacterId, token);
        if (build.Status != CharacterBuildAccessStatus.Ready || build.View is not { } view ||
            NativeMagicClassInput.Build(view, saved, authority.Fingerprint) is not { Managed: { } managed } input)
            return null;
        var events = await states.GetVerifiedEventIdsAsync(saved.CharacterId, token);
        int profile = managed.Profile == "spell-points" ? 0 : 1;
        var context = Element(new { authority.OwnerId, characterId = saved.CharacterId.ToString("D"),
            revision = saved.MutationRevision, character = input.Character, hasManagedState = true,
            profile, highTierMask = managed.HighTierMask, acceptedEventIds = events });
        var command = Element(new { intent.EventId, intent.ExpectedRevision, operation = 3 });
        var result = await client.PlanAsync(authority, saved, new("ordinary-rest", intent.EventId,
            new(Ordinary: context, OrdinaryCommand: command)), token);
        if (result?["status"]?.GetValue<string>() != "resolved" ||
            result["committed"]?.GetValue<bool>() != false || result["operation"]?.GetValue<int>() != 3 ||
            result["ownerId"]?.GetValue<string>() != authority.OwnerId ||
            result["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
            result["rulesetId"]?.GetValue<string>() != "first-party-001" ||
            result["fingerprint"]?.GetValue<string>() != authority.Fingerprint ||
            result["expectedRevision"]?.GetValue<long>() != intent.ExpectedRevision ||
            result["eventId"]?.GetValue<string>() != intent.EventId) return null;
        var translated = NativeOrdinaryCastingPlanTranslator.TranslateRest(managed,
            result["previous"], result["recovery"], 1);
        return translated.Status == "resolved" ? new(translated.Change) : null;
    }

    public async Task<NativeVerifiedMagicEvidence?> PrepareCastingAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, VerifiedCastingTransitionInput input, CancellationToken token)
    {
        var id = input.Identity;
        if (!TableCastingConfigured || !authority.Casting || input.TableFacts is not { } facts ||
            !facts.Valid(input.Phase) || saved.MutationRevision != input.ExpectedRevision ||
            id.CasterId != saved.CharacterId.ToString("D") || id.TargetRef != id.CasterId ||
            id.Fingerprint != authority.Fingerprint || id.RulesetId != "first-party-001" ||
            id.EncounterId is not null || id.FormId != "base" || id.Method != 0 || id.PaymentRoute != 0 ||
            id.ActualTier is < 1 or > 9 || id.TimingIndex != 0 ||
            !Guid.TryParseExact(id.OccurrenceId, "D", out var occurrence) || occurrence == Guid.Empty ||
            !Guid.TryParseExact(authority.OwnerId, "D", out var actor)) return null;

        var pending = await states.GetPendingTableCastsAsync(saved.CharacterId, token);
        var prior = input.Phase <= 1 ? null : pending.SingleOrDefault(p => p.Event == input.PriorEvent);
        if (input.Phase <= 1 ? pending.Count != 0 :
            pending.Count != 1 || prior?.TableEvidence is not { } previous || previous.ActorId != actor)
            return null;
        var history = await states.GetSpellAcquisitionReceiptsAsync(saved.CharacterId, token);
        var events = await states.GetVerifiedEventIdsAsync(saved.CharacterId, token);
        var loaded = await LoadAsync(authority, saved, history, events, token);
        if (loaded is not { } data) return null;

        var request = new { identity = id, expectedRevision = input.ExpectedRevision, phase = input.Phase };
        if (await innateLedgers.GetAsync(saved.CharacterId, token) is not null) return null;
        if (input.Phase == 3)
        {
            // B explicitly permits interruption after loss of qualification.
            // No payment, effects or refund are inferred. Preserve prior roll
            // evidence for review and retain the unresolved settlement state.
            var table = prior!.TableEvidence!;
            var origin = await origins.GetAsync(saved.CharacterId, token);
            if (origin?.Revision != table.OriginRevision) return null;
            var interruption = Element(new { request, currentRevision = input.ExpectedRevision,
                grant = (object?)null, qualification = new { interruption = 1 },
                priorEvent = input.PriorEvent, actionClaimId = prior.Event.ActionClaimId,
                paymentClaimId = prior.Event.PaymentClaimId });
            return new("casting", id.EventId, new(Acquisition: Context(authority, saved, data.Input, data.State),
                Casting: interruption), table.RollRequirement.DefinitionId, table.RollRequirement.SourceRelease,
                table.RollRequirement.SourcePage, table.OriginRevision, table.RollRequirement);
        }
        if (!data.Earned.Any(e => e.OccurrenceId == occurrence) ||
            data.Input.Managed is not { } managed ||
            (await states.GetMagicLifecycleAsync(saved.CharacterId, token))?.Occurrences.Any(
                e => e.Phase != CharacterMagicEffectPhase.Terminated) == true)
            return null;
        // A complete primary projection is required for the actual living
        // target and effective ability scores, never bare class/base scores.
        var projection = await presentation.GetAsync(saved.CharacterId, token);
        if (projection.Status != CharacterPresentationAccessStatus.Ready ||
            projection.RestPrimary is not { OriginRevision: > 0 } primary ||
            primary.CharacterRevision != input.ExpectedRevision || primary.Fingerprint != authority.Fingerprint ||
            prior?.TableEvidence is { } priorTable && priorTable.OriginRevision != primary.OriginRevision ||
            primary.Projection["effectiveAbilityScores"] is not JsonObject effective ||
            NativeVerifiedHealthSnapshotBuilder.Prepare(saved, primary).Snapshot is not { } health ||
            !NativeOrdinaryCastingPlanTranslator.MatchesProjection(managed, health.OrdinaryCasting)) return null;
        var exactCharacter = data.Input.Character.DeepClone().AsObject();
        exactCharacter["abilityScores"] = effective.DeepClone();
        exactCharacter["abilityScoresAreBaseInputs"] = false;
        exactCharacter.Remove("abilityImprovements");
        var exact = data.Input with { Character = exactCharacter };
        var acquisition = Context(authority, saved, exact, data.State);
        var access = await client.PlanAsync(authority, saved,
            new("access", "access:" + Guid.NewGuid().ToString("D"), new(Acquisition: acquisition)), token);
        if (access?["ownerId"]?.GetValue<string>() != authority.OwnerId ||
            access["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
            access["expectedRevision"]?.GetValue<long>() != input.ExpectedRevision ||
            access["fingerprint"]?.GetValue<string>() != authority.Fingerprint ||
            access["entitlements"] is not JsonArray entitlements) return null;
        var matching = entitlements.OfType<JsonObject>().Where(e => e["paymentRoute"]?.GetValue<string>() == "ordinary" &&
            e["access"]?["spellId"]?.GetValue<string>() == id.SpellId &&
            e["grant"]?["grantId"]?.GetValue<string>() == id.GrantId &&
            e["grant"]?["occurrenceId"]?.GetValue<string>() == id.OccurrenceId).Take(2).ToArray();
        if (matching.Length != 1 || matching[0]["grant"] is not JsonObject grant ||
            matching[0]["access"] is not JsonObject spellAccess ||
            spellAccess["facts"] is not JsonObject intrinsic ||
            intrinsic["material"]?.GetValue<bool>() != false ||
            intrinsic["somatic"]?.GetValue<bool>() is not bool somatic ||
            intrinsic["verbal"]?.GetValue<bool>() is not bool verbal ||
            spellAccess["compatibleMethods"]?.Deserialize<int[]>(Wire)?.Contains(0) != true ||
            (somatic ? facts.GestureManipulatorId is null : facts.GestureManipulatorId is not null)) return null;
        var definitions = await ReviewedDefinitionsAsync(authority.Fingerprint, token);
        var definition = definitions.SingleOrDefault(d => d.SpellId == id.SpellId);
        if (definition is null || id.ActualTier < definition.MinimumActualTier || id.ActualTier > definition.MaximumActualTier ||
            prior?.TableEvidence is { } earlier &&
                (earlier.RollRequirement.DefinitionId != definition.DefinitionId ||
                 earlier.RollRequirement.SourceRelease != definition.SourceRelease ||
                 earlier.RollRequirement.SourcePage != definition.SourcePage)) return null;

        // Claims are local event identities under the explicit out-of-encounter
        // table policy, never transferable encounter action reservations.
        var actionClaim = input.PriorEvent?.ActionClaimId ?? "table-action:" + Guid.NewGuid().ToString("D");
        var paymentClaim = input.PriorEvent?.PaymentClaimId ?? "table-payment:" + Guid.NewGuid().ToString("D");
        var casting = Element(new {
            request, currentRevision = input.ExpectedRevision, grant,
            qualification = new { action = 1, conditionsAndOtherRequirements = 1, target = 1,
                tierAndPaymentRoute = 1, vocalCapability = verbal ? 1 : 0, gestureCapability = somatic ? 1 : 0,
                completion = facts.ProcedureCompleted ? 1 : 0, effectHandoff = 1 },
            priorEvent = input.PriorEvent, actionClaimId = actionClaim, paymentClaimId = paymentClaim,
            ordinary = health.OrdinaryCasting,
            actionBudget = new { claimId = actionClaim, casterId = id.CasterId, eventId = id.EventId,
                encounterId = (string?)null, revision = input.ExpectedRevision, timingUnit = "action", authorizedUnits = 1 },
            physical = somatic ? new { gestureManipulatorId = facts.GestureManipulatorId } : null,
            conditionIds = Array.Empty<string>()
        });
        JsonElement? effect = null;
        if (input.Phase == 2)
        {
            var roll = prior!.TableEvidence!.RollRequirement;
            if (facts.Rolls is not { } rolls || rolls.Length != roll.DiceCount ||
                rolls.Any(r => r < 1 || r > roll.Faces) ||
                !roll.TemporaryHitPoints && facts.TemporaryChoice is not null) return null;
            // These approved definitions are automatic. Attack bonus/DC are
            // unused; the effect engine computes all magnitude/health arithmetic.
            effect = Element(new { definitionId = definition.DefinitionId, attackBonus = 0, baseSaveDc = 0,
                target = new { targetId = id.CasterId, kind = definition.TargetKind, health = health.Health,
                    flatFooted = false, conditions = Array.Empty<string>(), resistance = 0,
                    componentRolls = new Dictionary<string, int[]> { [roll.ComponentId] = rolls },
                    temporaryChoice = facts.TemporaryChoice } });
        }
        return new("casting", id.EventId, new(Acquisition: acquisition, Casting: casting, Effect: effect),
            definition.DefinitionId, definition.SourceRelease, definition.SourcePage, primary.OriginRevision,
            prior?.TableEvidence?.RollRequirement);
    }

    public Task<IReadOnlyList<string>> ReadVoluntaryEndsAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState scope, CancellationToken token) =>
        Task.FromResult(authority.Lifecycle && !saved.ReadOnly
            ? NativeMagicVoluntaryEnd.Eligible(scope, saved.CharacterId.ToString("D"), authority.Fingerprint,
                ReviewedVoluntaryEndPolicies()) : []);

    public Task<NativeVerifiedMagicEvidence?> PrepareVoluntaryEndAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState scope, NativeMagicVoluntaryEndIntent intent,
        CancellationToken token)
    {
        var command = authority.Lifecycle ? NativeMagicVoluntaryEnd.Prepare(saved, authority.OwnerId,
            authority.Fingerprint, scope, intent, ReviewedVoluntaryEndPolicies()) : null;
        return Task.FromResult<NativeVerifiedMagicEvidence?>(command is null ? null :
            new("lifecycle", command.EventId, new(Lifecycle: Element(scope), LifecycleCommand: Element(command))));
    }

    // No independent world-time or ongoing-effect establishment authority has been supplied.
    // Never use an owner's wall-clock or elapsed-time assertion as game time.
    public Task<NativeVerifiedMagicEvidence?> PrepareLifecycleAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState? persisted, string verifiedEventReference, CancellationToken token) =>
        Task.FromResult<NativeVerifiedMagicEvidence?>(null);
    public Task<NativeVerifiedMagicEvidence?> PreparePersistentEffectAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicCastContext cast, NativeLocalEffectAuthorityResult effect,
        CharacterMagicLifecycleState? persisted, CancellationToken token) =>
        Task.FromResult<NativeVerifiedMagicEvidence?>(null);
}
