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
    IConfiguration configuration) : INativeMagicVerifiedEvidenceSource, INativeMagicEstablishmentVerifier
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value, Wire);
    // A configured signing key opts into this native advancement path; no
    // implicit default balance or acquisition-window policy.
    public bool AdvancementConfigured => !string.IsNullOrWhiteSpace(configuration["CharacterAuthority:MagicSigningKey"]);
    public bool IsConfigured => AdvancementConfigured;
    private bool? OpenAccess => bool.TryParse(configuration["CharacterAuthority:OpenSpellAccess"], out var enabled) ? enabled : null;
    private bool AcquisitionConfigured => configuration["CharacterAuthority:SpellAcquisitionWindow"] == "current-earned-level" &&
        OpenAccess is not null;

    public Task<NativeMagicOwnerCapabilities?> GetCapabilitiesAsync(Guid characterId, string ownerId,
        string fingerprint, CancellationToken token) => Task.FromResult<NativeMagicOwnerCapabilities?>(
            AdvancementConfigured ? new(ownerId, fingerprint, AcquisitionConfigured, false, false) : null);

    private async Task<(NativeMagicClassInput Input, JsonObject State, IReadOnlyList<CharacterEarnedClassLevelReceipt> Earned)?> LoadAsync(
        NativeMagicOwnerCapabilities authority, CharacterStateView saved,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> accepted, CancellationToken token)
    {
        if (!authority.Acquisition || !AcquisitionConfigured || OpenAccess is not bool open) return null;
        var build = await builds.GetAsync(saved.CharacterId, token);
        if (build.Status != CharacterBuildAccessStatus.Ready || build.View is not { } view ||
            NativeMagicClassInput.Build(view, saved, authority.Fingerprint) is not { } input ||
            input.VerifiedSpellState(saved, history, accepted, open) is not { } spellState) return null;
        var earned = await states.GetEarnedClassLevelReceiptsAsync(saved.CharacterId, token);
        if (earned.Any(x => x.ExpectedRevision >= saved.MutationRevision ||
            !accepted.Contains(x.EventId, StringComparer.Ordinal))) return null;
        // Only a previously committed, exact earned level in the currently
        // selected source satisfies this explicitly configured window policy.
        var available = earned.Where(x => x.Fingerprint == authority.Fingerprint &&
            view.ProgressionEntries.Any(e => e.Id == x.OccurrenceId &&
                e.RuleConceptKey == x.ClassId && e.Level == x.ClassLevel)).ToArray();
        return (input, spellState, available);
    }

    private static JsonElement Context(NativeMagicOwnerCapabilities owner, CharacterStateView saved,
        NativeMagicClassInput input, JsonObject state) => Element(new {
            ownerId = owner.OwnerId, characterId = saved.CharacterId.ToString("D"),
            revision = saved.MutationRevision, character = input.Character, state
        });

    public async Task<NativeMagicAccessView?> ReadAccessAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, IReadOnlyList<CharacterSpellAcquisitionReceipt> history,
        IReadOnlyList<string> acceptedEvents, CancellationToken token)
    {
        var loaded = await LoadAsync(authority, saved, history, acceptedEvents, token);
        if (loaded is not { } data) return null;
        var context = Context(authority, saved, data.Input, data.State);
        var result = await client.PlanAsync(authority, saved, new("access", "access:" + Guid.NewGuid().ToString("D"),
            new(Acquisition: context)), token);
        if (result?["ownerId"]?.GetValue<string>() != authority.OwnerId ||
            result["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
            result["expectedRevision"]?.GetValue<long>() != saved.MutationRevision ||
            result["fingerprint"]?.GetValue<string>() != authority.Fingerprint ||
            result["entitlements"] is not JsonArray grants || result["opportunities"] is not JsonArray opportunities)
            return null;
        var entitlements = new List<NativeMagicEntitlementView>();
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
            entitlements.Add(new(spell, grantId, sourceId, occurrence, ability, level, methods, payment,
                grant["acquisitionEventId"]?.GetValue<string>(), facts["verbal"]?.GetValue<bool>() == true,
                facts["somatic"]?.GetValue<bool>() == true, facts["material"]?.GetValue<bool>() == true));
        }
        // Candidate menus are read-only Core repertoires projected against
        // verified decisions only. They are not extra opportunity grants.
        var character = data.Input.Character.DeepClone().AsObject();
        character["learnedSpellSelections"] = JsonSerializer.SerializeToNode(
            CharacterSpellAcquisitionReceipt.Replay(history).Select(r => new {
                occurrenceId = r.OccurrenceId.ToString("D"), spellId = r.SpellId }), Wire);
        var preview = await core.PreviewNativeSpellcastingAsync(Element(new { character,
            ordinaryProfile = data.Input.SelectedProfile, highTierMask = data.Input.Managed?.HighTierMask }), token);
        if (preview["fingerprint"]?.GetValue<string>() != authority.Fingerprint ||
            preview["rulesetId"]?.GetValue<string>() != "first-party-001" ||
            preview["contractVersion"]?.GetValue<int>() != 1 ||
            preview["result"]?["access"]?["classRepertoires"] is not JsonArray repertoires) return null;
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
                opportunity["grantOccurrenceId"] is not null ||
                !data.Earned.Any(e => e.OccurrenceId == occurrence && e.ClassId == classId && e.ClassLevel == classLevel)) continue;
            var repertoire = repertoires.OfType<JsonObject>().SingleOrDefault(x => x["occurrenceId"]?.GetValue<string>() == occurrence.ToString("D"));
            if (repertoire?["status"]?.GetValue<string>() != "resolved" ||
                repertoire["eligibleCandidates"] is not JsonArray candidates) continue;
            var scoped = entitlements.Where(e => e.OccurrenceId == occurrence.ToString("D") &&
                e.AcquisitionEventId is not null).ToArray();
            var eligible = candidates.OfType<JsonObject>().Where(c => c["spellId"]?.GetValue<string>() is not null &&
                c["facts"]?["level"]?.GetValue<int>() is int tier && tier <= max && (tier == 0) == (category == 0) &&
                !scoped.Any(e => e.SpellId == c["spellId"]?.GetValue<string>()))
                .Select(c => new NativeMagicCandidateView(c["spellId"]!.GetValue<string>(),
                    c["facts"]!["level"]!.GetValue<int>())).ToArray();
            available.Add(new(id, classId, occurrence, classLevel, op, max, category,
                eligible, scoped.Where(e => (e.Level == 0) == (category == 0)).ToArray()));
        }
        // Read-only results must not be published at a newer root revision.
        var fresh = await states.GetAsync(saved.CharacterId, token);
        return fresh?.MutationRevision == saved.MutationRevision
            ? new("resolved", saved.MutationRevision, entitlements, available, authority.Casting)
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
            x["grantOccurrenceId"] is null && data.Earned.Any(e => e.OccurrenceId == intent.OccurrenceId &&
                e.ClassId == x["classId"]?.GetValue<string>() && e.ClassLevel == x["classLevel"]?.GetValue<int>())).Take(2).ToArray();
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
            if (OpenAccess is not bool open || prior.VerifiedSpellState(saved, history, accepted, open) is not { } verified)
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
        int? balancePolicy = configuration["CharacterAuthority:OrdinaryAdvancementBalancePolicy"] switch {
            "preserve-remaining" => 0, "preserve-expenditure" => 1, _ => null
        };
        var context = Element(new {
            ownerId = authority.OwnerId, characterId = saved.CharacterId.ToString("D"), revision = saved.MutationRevision,
            character = op == 0 ? next.Character : prior.Character, hasManagedState = prior.Managed is not null,
            profile, highTierMask = prior.Managed?.HighTierMask, priorCharacter = op == 0 ? prior.Character : null,
            nextCharacter = op == 2 ? next.Character : null, spellState, acceptedEventIds = accepted
        });
        var command = Element(new { eventId, expectedRevision = saved.MutationRevision, operation = op,
            occurrenceId = occurrenceId.ToString("D"), advancementBalancePolicy = op == 2 ? balancePolicy : null });
        return new(op, new("ordinary", eventId, new(Ordinary: context, OrdinaryCommand: command)));
    }

    public async Task<NativeMagicEstablishmentPlan?> PlanInitialAsync(Guid characterId,
        CharacterEstablishmentRequest request, CharacterStateView saved, CancellationToken token)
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
            (saved.RulesInputs ?? []).Any(r => CharacterNativeMagicKeys.IsLearned(r.Key))) return null;
        var accepted = await states.GetVerifiedEventIdsAsync(characterId, token);
        if (accepted.Count > 16384 || (await states.GetEarnedClassLevelReceiptsAsync(characterId, token)).Count != 0 ||
            (await states.GetSpellAcquisitionReceiptsAsync(characterId, token)).Count != 0) return null;
        var eventId = NativeMagicEstablishmentPlan.EventId(request.RequestId);
        if (accepted.Contains(eventId, StringComparer.Ordinal)) return null;
        var earned = new CharacterEarnedClassLevelReceipt(eventId, request.ExpectedCharacterRevision,
            identity.Fingerprint, track.Id, track.RuleConceptKey, 1);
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
            profile, priorCharacter = prior, acceptedEventIds = accepted });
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

    // No independent action, world-time, or effect applicability authority is
    // available in this class-only producer. Never convert a player assertion
    // into a permission to cast or advance a lifecycle clock.
    public Task<NativeVerifiedMagicEvidence?> PrepareCastingAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, VerifiedCastingTransitionInput input, CancellationToken token) =>
        Task.FromResult<NativeVerifiedMagicEvidence?>(null);
    public Task<NativeVerifiedMagicEvidence?> PrepareLifecycleAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState? persisted, string verifiedEventReference, CancellationToken token) =>
        Task.FromResult<NativeVerifiedMagicEvidence?>(null);
    public Task<NativeVerifiedMagicEvidence?> PreparePersistentEffectAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicCastContext cast, NativeLocalEffectAuthorityResult effect,
        CharacterMagicLifecycleState? persisted, CancellationToken token) =>
        Task.FromResult<NativeVerifiedMagicEvidence?>(null);
}
