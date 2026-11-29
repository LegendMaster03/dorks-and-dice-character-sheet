using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// First source-verified native ledger integration: initialize a previously
/// uninitialized, direct biological Origin from its still-current committed
/// source draft and the owner's current Class/ability progression. A changed
/// draft, mixed adjudication, historical Origin, or disputed Class source
/// remains unsupported. Expenditure and recovery use the native ledger;
/// single-class advancement preserves existing pool balances.
/// </summary>
public sealed class NativeDirectInnateSpellLedgerEvaluator(
    ICharacterOriginDraftStore drafts,
    CharacterBuildService builds,
    CharacterStateService characterStates,
    INativeRulesCoreGateway core,
    ICharacterMutationRevisionReader mutationRevisions) : ITrustedInnateSpellLedgerEvaluator
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static readonly string[] Abilities =
        ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"];

    public async Task<TrustedInnateSpellLedgerCandidate?> CalculateAsync(
        TrustedInnateSpellLedgerEvaluation input, CancellationToken cancellationToken)
    {
        // The coordinator checks Site owner and actor. Gameplay actions are ordinary
        // player declarations, calculated natively against saved state.
        if ((input.Action == CharacterInnateSpellLedgerAction.Initialize) != (input.CurrentLedger is null) ||
            (input.Action == CharacterInnateSpellLedgerAction.SpendFreeCast) != (input.GrantId is not null) ||
            input.SiteActorId == Guid.Empty ||
            input.CommittedOrigin.CharacterId != input.CharacterId ||
            input.CommittedOrigin.SourceDraftRevision is not > 0)
            return null;

        // Capture BEFORE any build/state read or delegated native call. The
        // subsequent PostgreSQL CAS checks this exact root revision while
        // holding FOR UPDATE, preventing a concurrent score/class/option
        // mutation from publishing a ledger based on stale inputs.
        var expectedMutationRevision = await mutationRevisions.GetRevisionAsync(
            input.CharacterId, cancellationToken);
        if (expectedMutationRevision is not >= 0)
            return null;

        var origin = input.CommittedOrigin;
        var draft = await drafts.GetAsync(input.CharacterId, cancellationToken);
        // Both stored fingerprints record the source's historical catalog.
        // Core will reconstruct the unchanged proposal against the current
        // catalog and must match the exact committed profile before any use
        // ledger can be initialized or changed.
        if (draft is null || draft.CharacterId != input.CharacterId ||
            draft.Revision != origin.SourceDraftRevision ||
            draft.RulesetId != origin.RulesetId)
            throw new NativeInnateSpellUnresolvedException("committed-origin-source-draft-unavailable");

        using var proposal = JsonDocument.Parse(draft.ProposalJson);
        if (!CharacterOriginInitialActivationService.TryInitialProposal(
                proposal.RootElement, out var proposalId, out _, out _, out _, out _) ||
            proposalId is null)
            throw new NativeInnateSpellUnresolvedException("committed-origin-not-supported-direct-proposal");

        using var storedProfile = JsonDocument.Parse(origin.ProfileJson);
        if (storedProfile.RootElement.ValueKind != JsonValueKind.Object ||
            !storedProfile.RootElement.TryGetProperty("proposalId", out var storedProposalId) ||
            storedProposalId.ValueKind != JsonValueKind.String ||
            storedProposalId.GetString() != proposalId ||
            CharacterInnateSpellLedgerState.ReadProfileId(origin.ProfileJson) !=
                "origin:" + proposalId)
            throw new NativeInnateSpellUnresolvedException("committed-origin-profile-identity-mismatch");

        var build = await builds.GetAsync(input.CharacterId, cancellationToken);
        var state = await characterStates.GetAsync(input.CharacterId, cancellationToken);
        if (build.Status != CharacterBuildAccessStatus.Ready ||
            build.View is not { ReadOnly: false } sheet ||
            state.Status != CharacterStateAccessStatus.Ready ||
            state.View is not { ReadOnly: false } current)
            return null;

        var scores = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var ability in sheet.BaseAbilityScoreInputs)
        {
            if (!Abilities.Contains(ability.AbilityKey, StringComparer.Ordinal) ||
                // The native kernel bounds transported scores at 0..1000;
                // do not introduce an unrelated first-party game cap here.
                ability.Score is < 0 or > 1000 ||
                !scores.TryAdd(ability.AbilityKey, ability.Score))
                return null;
        }
        // Fixed-use innate entitlements do not require all six ability scores.
        // The native ledger checks the actual level and any formula dependencies.

        // Only native Class occurrences are currently covered by this
        // bootstrap slice. Do not guess how a custom/prestige progression,
        // shared class level, or unresolved occurrence affects the total.
        var progression = sheet.ProgressionEntries
            .OrderBy(x => x.Ordinal ?? int.MaxValue)
            .ThenBy(x => x.Id).ToArray();
        if (progression.Length is 0 or > 40 ||
            progression.Any(x =>
                x.Kind != CharacterBuildAdvancementKinds.Class ||
                x.Level is not > 0 or > 1000 ||
                !x.RuleConceptKey.StartsWith("class.", StringComparison.Ordinal) ||
                x.Id == Guid.Empty))
            throw new NativeInnateSpellUnresolvedException("native-class-progression-unavailable");
        var choices = NativeCharacterOptionSelections.FromState(current);
        if (choices.HasUnmappedChoices)
            throw new NativeInnateSpellUnresolvedException("saved-class-option-unmapped");

        var gains = (current.HitPointGains ?? [])
            .Where(x => x.ClassLevel > 0 && x.HitDieValue >= 0)
            .GroupBy(x => x.AdvancementOccurrenceId.ToString("D") + ":" +
                x.ClassLevel, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.Last().HitDieValue,
                StringComparer.Ordinal);

        var metadata = await core.GetNativeRulesetAsync(cancellationToken);
        if (ReadInt(metadata, "contractVersion") != 1 ||
            ReadText(metadata, "rulesetId") != origin.RulesetId ||
            ReadText(metadata["capabilities"], "innateSpellLedgerBootstrap") !=
                "source-matched-preview")
            throw new NativeInnateSpellUnresolvedException("native-innate-ledger-contract-unavailable");
        if (ReadText(metadata, "fingerprint") is not { Length: > 0 and <= 200 } fingerprint)
            throw new NativeInnateSpellUnresolvedException("native-catalog-identity-unavailable");
        // An uninitialized ledger has no previous balance to migrate. Rebuild
        // the saved source against the active catalog, without rewriting the
        // committed Origin. An initialized ledger is different: never reset
        // or silently rebase its balances on a different entitlement course.
        if (input.CurrentLedger is { } savedLedger && savedLedger.Fingerprint != fingerprint)
            throw new NativeInnateSpellUnresolvedException("initialized-ledger-catalog-changed");

        var ledger = input.CurrentLedger is null ? null : JsonNode.Parse(input.CurrentLedger.LedgerJson);
        var previousLevel = ReadInt(ledger, "characterLevel");
        if (input.Action == CharacterInnateSpellLedgerAction.Advance &&
            (progression.Length != 1 || previousLevel is not > 0 || previousLevel >= progression[0].Level))
            throw new NativeInnateSpellUnresolvedException("innate_spell_advancement_history_unresolved");
        object Character(int? level = null) => new
        {
            rulesetId = origin.RulesetId,
            fingerprint,
            abilityScores = scores,
            advancements = progression.Select(x => new
            {
                classId = x.RuleConceptKey,
                level = level ?? x.Level!.Value,
                occurrenceId = x.Id.ToString("D")
            }).ToArray(),
            selectedOptions = choices.Ids,
            hitPointGains = level is not null || gains.Count == 0 ? null : gains
        };
        var kind = input.Action switch
        {
            CharacterInnateSpellLedgerAction.SpendFreeCast => (int?)0,
            CharacterInnateSpellLedgerAction.ShortRest => 3,
            CharacterInnateSpellLedgerAction.LongRest => 4,
            _ => null
        };
        var request = JsonSerializer.SerializeToElement(new
        {
            rulesetId = origin.RulesetId,
            fingerprint,
            proposal = proposal.RootElement,
            committedProfile = storedProfile.RootElement,
            character = Character(),
            ledger,
            command = kind is int actionKind ? new
            {
                kind = actionKind, expectedRevision = input.CurrentLedger!.LedgerRevision,
                grantId = input.GrantId
            } : null,
            previousCharacter = input.Action == CharacterInnateSpellLedgerAction.Advance
                ? Character(previousLevel) : null
        }, Wire);
        JsonNode answer;
        try
        {
            answer = input.Action == CharacterInnateSpellLedgerAction.Initialize
                ? await core.PreviewDirectInnateSpellLedgerBootstrapAsync(request, cancellationToken)
                : await core.PreviewDirectInnateSpellLedgerTransitionAsync(request, cancellationToken);
        }
        catch (RulesCoreGatewayException error)
        {
            throw new NativeInnateSpellUnresolvedException(error.StatusCode is int status
                ? "native-ledger-http-" + status : "native-ledger-transport-unavailable");
        }
        if (ReadBool(answer, "hostRejected") == true)
        {
            // Only known native machine-readable failures cross the boundary.
            var code = ReadText(answer, "error");
            var reason = ReadText(answer, "reason");
            if (code == "native_innate_spell_bootstrap_unresolved" && reason is
                ("insufficient-free-casts" or "spell-ledger-snapshot-mismatch" or "spell-ledger-revision-mismatch" or
                 "spell-ledger-state-invalid" or "spell-ledger-spell-locked" or "spell-ledger-grant-not-selected" or
                 "spell-ledger-free-cast-not-granted" or "spell-ledger-course-changed" or
                 "spell-ledger-capacity-change-requires-policy" or "spell-ledger-level-not-advanced" or
                 "spell-free-use-formula-unresolved" or "spell-ledger-recovery-unresolved" or "spell-progression-unresolved"))
                throw new NativeInnateSpellUnresolvedException(reason);
            throw new NativeInnateSpellUnresolvedException(code is
                "committed_origin_source_mismatch" or "native_character_projection_unresolved" or
                "native_innate_spell_bootstrap_unresolved" or "innate_spell_advancement_history_unresolved"
                ? code : "native-ledger-rejected");
        }
        if (ReadInt(answer, "contractVersion") != 1 ||
            ReadText(answer, "rulesetId") != origin.RulesetId ||
            ReadText(answer, "fingerprint") != fingerprint ||
            ReadBool(answer, "previewOnly") != true ||
            ReadBool(answer, "committedOriginMatched") != true ||
            ReadText(answer["result"], "status") != "resolved" ||
            ReadBool(answer["result"], "previewOnly") != true ||
            answer["result"]?["state"] is not JsonObject stateJson ||
            ReadText(stateJson, "originProfileId") != "origin:" + proposalId ||
            ReadText(stateJson, "proposalId") != proposalId ||
            ReadText(stateJson, "rulesetId") != origin.RulesetId ||
            ReadText(stateJson, "catalogFingerprint") != fingerprint ||
            ReadLong(stateJson, "revision") != (input.CurrentLedger is null ? 0 : input.CurrentLedger.LedgerRevision + 1) ||
            answer["result"]?["appliedCapacityDecisionIds"] is JsonArray { Count: > 0 })
            throw new NativeInnateSpellUnresolvedException("native-ledger-result-inconsistent");

        // This is only a candidate; the coordinator + PostgreSQL perform
        // create-once CAS. No user-supplied JSON is accepted as entitlement.
        var ledgerJson = stateJson.ToJsonString();
        try
        {
            CharacterInnateSpellLedgerState.ValidateLedgerJson(ledgerJson,
                origin.RulesetId, fingerprint, "origin:" + proposalId,
                proposalId, input.CurrentLedger is null ? 0 : input.CurrentLedger.LedgerRevision + 1);
        }
        catch (ArgumentException)
        {
            return null;
        }
        return new TrustedInnateSpellLedgerCandidate(ledgerJson,
            "origin:" + proposalId, proposalId,
            "native-direct:" + fingerprint,
            ExpectedCharacterMutationRevision: expectedMutationRevision.Value,
            CatalogFingerprint: fingerprint);
    }

    private static string? ReadText(JsonNode? node, string key) =>
        node is JsonObject obj &&
        obj[key] is JsonValue value &&
        value.TryGetValue<string>(out var text)
            ? text : null;

    private static int? ReadInt(JsonNode? node, string key) =>
        node is JsonObject obj &&
        obj[key] is JsonValue value &&
        value.TryGetValue<int>(out var number)
            ? number : null;

    private static long? ReadLong(JsonNode? node, string key) =>
        node is JsonObject obj &&
        obj[key] is JsonValue value &&
        value.TryGetValue<long>(out var number)
            ? number : null;

    private static bool? ReadBool(JsonNode? node, string key) =>
        node is JsonObject obj &&
        obj[key] is JsonValue value &&
        value.TryGetValue<bool>(out var boolean)
            ? boolean : null;
}
