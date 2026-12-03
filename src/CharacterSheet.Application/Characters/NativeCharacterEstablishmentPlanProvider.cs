using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// C owns mandatory Life Experiences verification and grants. The planned
/// Origin is the detached initial command (revision 1) or the current stored
/// Origin. The verifier may return deferred publication issues separately,
/// but must withhold its plan for unresolved mandatory authored requirements.
/// </summary>
public interface IEstablishmentLifeExperienceVerifier
{
    Task<EstablishmentLifeExperiencePlan> VerifyAsync(Guid characterId,
        CharacterEstablishmentRequest request, CharacterAuthorizedOriginState? existingOrigin,
        VerifiedOriginPersistenceCommand? plannedOrigin, CancellationToken ct);
}

public sealed record EstablishmentLifeExperiencePlan(
    IReadOnlyList<string> Issues, IReadOnlyList<VerifiedEstablishmentParticipantPlan> Participants,
    IReadOnlyList<string> DeferredContent);

/// <summary>
/// Whole-character verifier; reads the persisted build and delegates native
/// mechanical evaluation. It never publishes a projection or writes grants.
/// One transaction consumes its plan, guarded by the exact root revision.
/// </summary>
public sealed class NativeCharacterEstablishmentPlanProvider(
    ICharacterBuildStore builds, ICharacterOriginDraftStore drafts,
    ICharacterAuthorizedOriginStore origins, CharacterOriginInitialActivationService conventional,
    CustomOriginEstablishmentService custom, CharacterOriginParentNativeReviewService directReviews,
    CharacterStateService states, CharacterAdvancementService advancement,
    INativeRulesCoreGateway core, IEnumerable<IEstablishmentLifeExperienceVerifier> experiences,
    INativeMagicEstablishmentVerifier? magic = null,
    CharacterPresentationService? presentation = null)
    : ICharacterEstablishmentPlanProvider
{
    private static readonly string[] Abilities =
        ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"];

    public async Task<CharacterEstablishmentVerification> VerifyAsync(
        SiteCharacterProjection character, CharacterEstablishmentRequest request,
        CancellationToken cancellationToken = default)
    {
        var id = character.CharacterId;
        var ct = cancellationToken;
        var issues = new List<string>();
        CharacterEstablishmentVerification Block(params string[] codes) => new(null, codes);
        if (!character.AllowsOrdinaryEditingByLifecycle || !CharacterEstablishmentService.Valid(request))
            return Block("invalid-establishment-request");
        var root = await builds.GetAsync(id, ct);
        if (root is null) return Block("character-sheet-not-initialized");
        if (root.MutationRevision != request.ExpectedCharacterRevision)
            return Block("character-revision-conflict");

        var existing = await origins.GetAsync(id, ct);
        var draft = await drafts.GetAsync(id, ct);
        if ((existing?.Revision ?? 0) != request.ExpectedOriginRevision ||
            draft?.Revision != request.ExpectedDraftRevision)
            return Block("origin-revision-conflict");
        // Preserve existing conventional characters. Unclassified legacy
        // roots with no committed Origin are never silently reopened.
        if (!root.CreationCandidate && existing is null)
            return Block("creation-eligibility-unclassified");
        if (root.BaseAbilityScoreInputs.Count != Abilities.Length ||
            Abilities.Any(key => root.BaseAbilityScoreInputs.Count(s => s.AbilityKey == key) != 1))
            issues.Add("mandatory-base-ability-scores");
        var classes = root.AdvancementEntries.Where(x => x.Kind == CharacterAdvancementKind.Class).ToArray();
        if (classes.Length == 0 || classes.Count(x => x.Ordinal == 0) != 1)
            issues.Add("mandatory-starting-class");
        if (root.AdvancementEntries.Any(x => x.Kind != CharacterAdvancementKind.Class) ||
            classes.Any(x => x.Level is not > 0))
            issues.Add("unsupported-advancement-occurrence");

        VerifiedOriginPersistenceCommand? initial = null;
        VerifiedOriginProjectionContext? plannedProjection = null;
        NativeClassDecisionPrimarySnapshot? initialDecisionPrimary = null;
        var reviewedClasses = new Dictionary<Guid, CharacterAdvancementPlanView>();
        CharacterEarnedClassDecisions? initialDecisions = null;
        var deferred = new List<string>();
        try
        {
            if (!Matches(await core.GetNativeRulesetAsync(ct), request))
                return Block("native-ruleset-changed");

            if (existing is null)
            {
                if (draft is null || draft.RulesetId != request.RulesetId ||
                    draft.Fingerprint != request.Fingerprint)
                    issues.Add("mandatory-origin-review");
                else
                {
                    using var proposal = JsonDocument.Parse(draft.ProposalJson);
                    var intent = proposal.RootElement.TryGetProperty("intent", out var value)
                        ? value : default;
                    var direct = intent.ValueKind == JsonValueKind.Number && intent.TryGetInt32(out var ordinal) && ordinal == 0 ||
                        intent.ValueKind == JsonValueKind.String && intent.GetString() == "Direct";
                    if (direct)
                    {
                        var plan = await conventional.VerifyAsync(id, draft.Revision, ct);
                        initial = plan.Command;
                        plannedProjection = plan.PlannedProjection;
                        if (initial is null) issues.Add("origin:" + plan.Status);
                    }
                    else
                    {
                        var plan = await custom.VerifyAsync(id, request, ct);
                        initial = plan.Command;
                        plannedProjection = plan.PlannedProjection;
                        if (initial is null) issues.AddRange(plan.Issues ?? ["origin:" + plan.Status]);
                    }
                }
            }
            else if (existing.RulesetId != request.RulesetId || existing.Fingerprint != request.Fingerprint ||
                existing.SourceDraftRevision != draft?.Revision)
                issues.Add("committed-origin-reconciliation-required");
            else if (existing.ConstructionEvidenceJson is null)
            {
                var reviewed = await directReviews.ReviewAsync(id, id, ct);
                if (reviewed.Status != CharacterOriginParentNativeReviewStatus.Ready ||
                    reviewed.Review?.StoredRevision != existing.Revision ||
                    reviewed.Review.LatestNativeFingerprint != request.Fingerprint)
                    issues.Add("committed-origin-native-revalidation-required");
            }
            else if (!await CustomEvidenceMatchesAsync(existing, draft, ct))
                issues.Add("committed-custom-origin-reconciliation-required");

            if (root.CreationCandidate && presentation is not null)
            {
                initialDecisionPrimary = initial is not null && plannedProjection is not null
                    ? await presentation.PrepareInitialDecisionPrimaryAsync(id, request, initial, plannedProjection, ct)
                    : existing is not null ? (await presentation.GetAsync(id, ct)).DecisionPrimary : null;
                if (initialDecisionPrimary is not { TrainingSourcesComplete: true } source ||
                    source.CharacterRevision != request.ExpectedCharacterRevision ||
                    source.OriginRevision != request.ExpectedOriginRevision ||
                    source.Fingerprint != request.Fingerprint || source.RulesetId != request.RulesetId)
                    initialDecisionPrimary = null;
            }

            // Validate the saved native class/option configuration using the
            // existing advancement verifier; do not reapply advancement.
            foreach (var entry in classes.Where(x => x.Level is > 0))
            {
                var selection = new CharacterClassAdvancementRequest(
                    ClassAdvancementEntryId: entry.Id, ClassConceptKey: entry.RuleConceptKey,
                    ConfigureCurrentLevel: true, ExpectedClassLevel: entry.Level);
                var review = initialDecisionPrimary is { } primary
                    ? await advancement.ReviewEstablishmentAsync(id, selection, primary, ct)
                    : (await advancement.PreviewAsync(id, selection, ct)).Plan;
                if (review?.CanApply != true)
                    issues.Add("mandatory-class-choices:" + entry.RuleConceptKey);
                else if (review.RequiresResolvedDecisions && (initialDecisionPrimary is null ||
                    !review.DraftDecisionConfiguration || review.ClassDecisionResponse is null))
                    issues.Add("initial-class-decision-source-unverified:" + entry.RuleConceptKey);
                else reviewedClasses.Add(entry.Id, review);
            }

            var state = await states.GetAsync(id, ct);
            if (state.Status != CharacterStateAccessStatus.Ready || state.View is null)
                issues.Add("character-state-unavailable");
            else if (classes.Length > 0 && root.BaseAbilityScoreInputs.Count == Abilities.Length)
            {
                var choices = NativeCharacterOptionSelections.FromState(state.View);
                if (choices.HasUnmappedChoices) issues.Add("unmapped-native-option");
                else
                {
                    // Read-only mandatory input validation. A owns actual
                    // effective projection and interpretation of Origin grants.
                    // Do not use absent Origin/equipment context as a readiness
                    // result or grant a derived value from this evaluation.
                    var gains = (state.View.HitPointGains ?? [])
                        .ToDictionary(x => x.AdvancementOccurrenceId.ToString("D") + ":" + x.ClassLevel,
                            x => x.HitDieValue, StringComparer.Ordinal);
                    var raw = await core.ProjectNativeCharacterAsync(JsonSerializer.SerializeToElement(new
                    {
                        rulesetId = request.RulesetId, fingerprint = request.Fingerprint,
                        abilityScores = root.BaseAbilityScoreInputs.ToDictionary(x => x.AbilityKey, x => x.Score),
                        advancements = classes.Select(x => new { classId = x.RuleConceptKey,
                            level = x.Level, occurrenceId = x.Id.ToString("D") }),
                        selectedOptions = choices.Ids, hitPointGains = gains
                    }), ct);
                    if (!Matches(raw, request) || raw["issues"] is not JsonArray nativeIssues ||
                        raw["requiredChoices"] is not JsonArray mandatory ||
                        Text(raw, "status") is not ("resolved" or "partial"))
                        issues.Add("native-build-validation-unavailable");
                    else
                    {
                        var resolvedKeys = new HashSet<string>(StringComparer.Ordinal);
                        if (raw["classDecisionTracks"] is JsonArray tracks)
                            foreach (var track in tracks)
                            {
                                if (track is not JsonObject ||
                                    !Guid.TryParseExact(Text(track, "occurrenceId"), "D", out var occurrence) ||
                                    Text(track, "classId") is not { } classId ||
                                    !reviewedClasses.TryGetValue(occurrence, out var review) ||
                                    review.ClassConceptKey != classId || review.TargetClassLevel != 1 ||
                                    classes.Length != 1 || initialDecisions is not null ||
                                    initialDecisionPrimary is null || review.ClassDecisionResponse is not { } response ||
                                    track["requiredChoiceKeys"] is not JsonArray keys ||
                                    NativeMagicAdvancementTranslator.ReadClassDecisions(response, state.View,
                                        review with { CurrentClassLevel = 0 }, occurrence, request.Fingerprint) is not { } decisions ||
                                    decisions.ExpectedOriginRevision != request.ExpectedOriginRevision)
                                {
                                    issues.Add("initial-class-decisions-unverified");
                                    continue;
                                }
                                initialDecisions = decisions;
                                foreach (var key in keys)
                                    if (key?.GetValue<string>() is { Length: > 0 } name) resolvedKeys.Add(name);
                            }
                        foreach (var choice in mandatory)
                            if (choice?.GetValue<string>() is not { } name || !resolvedKeys.Contains(name))
                                issues.Add("mandatory-native-choice:" + choice?.ToString());
                        foreach (var issue in nativeIssues)
                        {
                            var code = Text(issue, "code") ?? "unknown-native-requirement";
                            // These two inputs depend on effective Origin and
                            // equipment projection, not class-build completion.
                            // All other native issues remain blocking, including
                            // missing HP, unsupported advancement, and choices.
                            if (code is not ("movement-input-required" or "defense-input-required"))
                                issues.Add("native-build:" + code);
                        }
                    }
                }
            }

            // The exact catalog can establish that an entire optional content
            // category is unpublished. Never infer that a missing individual
            // option or unresolved authored requirement may be waived.
            foreach (var category in new[] { "item", "spell" })
            {
                var page = await core.SearchNativeOptionsAsync(request.Fingerprint, category, null, 1, 0, ct);
                if (!Matches(page, request) || Text(page, "category") != category ||
                    page["total"] is not JsonValue total || !total.TryGetValue<int>(out var count) || count < 0)
                    issues.Add("publication-status-unavailable:" + category);
                else if (count == 0)
                    deferred.Add("unpublished-" + category + "-catalog");
            }

            var available = experiences.Take(2).ToArray();
            if (available.Length != 1) issues.Add("mandatory-life-experiences-verifier-unavailable");
            IReadOnlyList<VerifiedEstablishmentParticipantPlan> participants = [];
            if (available.Length == 1 && (existing is not null || initial is not null))
            {
                var reviewed = await available[0].VerifyAsync(id, request, existing, initial, ct);
                issues.AddRange(reviewed.Issues);
                participants = reviewed.Participants;
                deferred.AddRange(reviewed.DeferredContent);
                if (reviewed.Issues.Count == 0 && participants.Count == 0)
                    issues.Add("mandatory-life-experiences-plan-missing");
                if (reviewed.Issues.Count == 0 && participants.Count > 0)
                {
                    var sourcePlans = participants.Where(p => p.ParticipantId ==
                        NativeLifeExperienceEstablishmentVerifier.ParticipantId).ToArray();
                    var projection = initialDecisionPrimary?.TrainingProjection;
                    if (initialDecisions is not null && classes.Length == 1 &&
                        reviewedClasses.TryGetValue(classes[0].Id, out var reviewedClass))
                        projection = reviewedClass.ClassDecisionResponse?["result"]?["projection"];
                    if (initialDecisionPrimary is null || sourcePlans.Length != 1 ||
                        NativeLifeExperienceEstablishmentVerifier.ReadParticipant(sourcePlans[0]) is not { } sourcePlan ||
                        !NativeEstablishmentTrainingVerification.Matches(initialDecisionPrimary, sourcePlan,
                            request, id, projection))
                        issues.Add("whole-character-training-composition-unverified");
                }
            }

            // Participate only in the existing aggregate creation workflow.
            // A legacy existing Origin is not proof of first class entitlement.
            if (initialDecisions is not null && magic is not { IsConfigured: true })
                issues.Add("initial-class-decision-transaction-unavailable");
            if (issues.Count == 0 && magic is { IsConfigured: true })
            {
                if (!root.CreationCandidate || state.View is not { } saved)
                    issues.Add("initial-magic-entitlement-unverified");
                else
                {
                    var plan = await magic.PlanInitialWithDecisionsAsync(id, request, saved, initialDecisions, ct);
                    if (plan is null) issues.Add("initial-magic-entitlement-unresolved");
                    else participants = participants.Append(plan.Participant()).ToArray();
                }
            }
            if (!Matches(await core.GetNativeRulesetAsync(ct), request))
                issues.Add("native-ruleset-changed");
            if (issues.Count != 0) return new(null, issues.Distinct(StringComparer.Ordinal).ToArray());
            return new(new VerifiedCharacterEstablishmentPlan(id, request, initial, participants,
                deferred.Distinct(StringComparer.Ordinal).ToArray()), []);
        }
        catch (Exception error) when (error is RulesCoreGatewayException or JsonException or
            ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {
            return Block("native-establishment-verification-unavailable");
        }
    }

    private async Task<bool> CustomEvidenceMatchesAsync(CharacterAuthorizedOriginState existing,
        CharacterOriginDraftState? draft, CancellationToken ct)
    {
        if (draft is null) return false;
        using var evidence = JsonDocument.Parse(existing.ConstructionEvidenceJson!);
        using var proposal = JsonDocument.Parse(draft.ProposalJson);
        using var profile = JsonDocument.Parse(existing.ProfileJson);
        var stored = evidence.RootElement;
        if (!stored.TryGetProperty("proposal", out var original) ||
            !JsonElement.DeepEquals(original, proposal.RootElement) ||
            !stored.TryGetProperty("nativeResult", out var result) ||
            !stored.TryGetProperty("methodId", out var method) ||
            method.ValueKind != JsonValueKind.String ||
            !stored.TryGetProperty("sourceDraftRevision", out var revision) ||
            revision.ValueKind != JsonValueKind.Number || revision.GetInt64() != draft.Revision)
            return false;
        var origin = method.GetString() == "construct-assembly"
            ? result.GetProperty("origin") : result;
        if (!origin.TryGetProperty("profile", out var nativeProfile) ||
            !JsonElement.DeepEquals(nativeProfile, profile.RootElement))
            return false;
        var events = await origins.GetEventsAsync(existing.CharacterId, ct);
        return events.Count == 1 && events[0].CommittedRevision == existing.Revision &&
            events[0].MethodId == method.GetString() &&
            events[0].EventId == "construction:" + profile.RootElement.GetProperty("proposalId").GetString();
    }

    private static bool Matches(JsonNode? node, CharacterEstablishmentRequest request) =>
        node is JsonObject && Text(node, "rulesetId") == request.RulesetId &&
        Text(node, "fingerprint") == request.Fingerprint &&
        node["contractVersion"] is JsonValue version && version.TryGetValue<int>(out var v) && v == 1;

    private static string? Text(JsonNode? node, string key) =>
        node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text : null;
}
