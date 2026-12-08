using CharacterSheet.Application.Persistence;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public enum CharacterAdvancementAccessStatus
{
    Ready,
    NotFoundOrNotOwned,
    ProjectionUnavailable,
    Unauthenticated,
    SheetNotInitialized,
    ArchivedReadOnly,
    EntryNotFound,
    InvalidRequest
}

public sealed record CharacterClassAdvancementRequest(
    Guid? ClassAdvancementEntryId = null,
    string? ClassConceptKey = null,
    int? HitDieValue = null,
    string? SubclassConceptKey = null,
    Guid? PrestigeClassAdvancementEntryId = null,
    string? PrestigeClassConceptKey = null,
    IReadOnlyDictionary<string, string>? SelectedOptions = null,
    bool ConfigureCurrentLevel = false,
    int? ExpectedClassLevel = null);

public sealed record CharacterAdvancementChangeView(
    string Kind,
    string Label,
    string? Detail = null);

public sealed record CharacterAdvancementPlanView(
    string Operation,
    Guid ClassAdvancementEntryId,
    string ClassConceptKey,
    string ClassDisplayName,
    bool StartingClass,
    int CurrentClassLevel,
    int TargetClassLevel,
    int CurrentCharacterLevel,
    int TargetCharacterLevel,
    bool HitPointGainRequired,
    int? HitDieValue,
    string Status,
    bool CanApply,
    IReadOnlyList<RulesCoreCharacterPrerequisiteView> Prerequisites,
    IReadOnlyList<RulesCoreCharacterChoiceView> RequiredChoices,
    IReadOnlyList<RulesCoreCharacterProjectionConflictView> BlockingConflicts,
    IReadOnlyList<CharacterAdvancementChangeView> Changes,
    string? SubclassConceptKey = null,
    string? SubclassDisplayName = null,
    RulesCoreCharacterAdvancementEligibilityView? SubclassEligibility = null,
    string AdvancementKind = CharacterBuildAdvancementKinds.Class,
    RulesCoreCharacterAdvancementEligibilityView? AdvancementEligibility = null,
    [property: System.Text.Json.Serialization.JsonIgnore] string? NativeFingerprint = null,
    [property: System.Text.Json.Serialization.JsonIgnore] bool RequiresResolvedDecisions = false,
    [property: System.Text.Json.Serialization.JsonIgnore] Guid? ProposedOccurrenceId = null,
    [property: System.Text.Json.Serialization.JsonIgnore] JsonNode? ClassDecisionResponse = null,
    [property: System.Text.Json.Serialization.JsonIgnore] bool DraftDecisionConfiguration = false,
    [property: System.Text.Json.Serialization.JsonIgnore] NativeClassDecisionPrimarySnapshot? DecisionPrimary = null,
    [property: System.Text.Json.Serialization.JsonIgnore] bool NativeMagicPlanningAvailable = false);

public sealed record CharacterAdvancementPreviewResult(
    CharacterAdvancementAccessStatus Status,
    CharacterAdvancementPlanView? Plan = null,
    string? Message = null);

public sealed record CharacterAdvancementApplyResult(
    CharacterAdvancementAccessStatus Status,
    CharacterAdvancementPlanView? Plan = null,
    CharacterBuildView? Build = null,
    string? Message = null);

/// <summary>
/// Native-only class advancement. A preview is a read-only eligibility decision.
/// Application persistence is owned by Character Sheet; every apply reevaluates
/// native eligibility before mutating the Character advancement occurrence.
/// </summary>
public sealed class CharacterAdvancementService(
    CharacterBuildService buildService,
    CharacterStateService stateService,
    ICharacterBuildStore buildStore,
    INativeRulesCoreGateway native,
    TimeProvider timeProvider,
    INativeMagicAdvancementAuthority? magicAdvancement = null,
    INativeClassDecisionAuthority? classDecisionAuthority = null,
    CharacterPresentationService? presentation = null,
    INativeMagicEstablishmentVerifier? initialMagic = null,
    ICharacterStateStore? receiptStore = null)
{
    public async Task<CharacterAdvancementPreviewResult> PreviewAsync(
        Guid characterId,
        CharacterClassAdvancementRequest request,
        CancellationToken cancellationToken = default)
    {
        var buildResult = await buildService.GetAsync(characterId, cancellationToken);
        if (MapBuildAccess(buildResult.Status) is { } denied)
            return new(denied);
        if (buildResult.View is null)
            return new(CharacterAdvancementAccessStatus.SheetNotInitialized);

        var stateResult = await stateService.GetAsync(characterId, cancellationToken);
        if (MapStateAccess(stateResult.Status) is { } stateDenied)
            return new(stateDenied);
        try
        {
            var plan = await BuildPlanAsync(
                buildResult.View, stateResult.View, request, cancellationToken);
            return new(CharacterAdvancementAccessStatus.Ready, plan);
        }
        catch (RulesCoreGatewayException exception)
        {
            return new(CharacterAdvancementAccessStatus.ProjectionUnavailable,
                Message: exception.Message);
        }
        catch (Exception exception) when (exception is ArgumentException
            or InvalidOperationException or OverflowException or JsonException
            or FormatException or KeyNotFoundException)
        {
            return new(CharacterAdvancementAccessStatus.InvalidRequest,
                Message: exception.Message);
        }
    }

    public async Task<CharacterAdvancementApplyResult> ApplyAsync(
        Guid characterId,
        CharacterClassAdvancementRequest request,
        CancellationToken cancellationToken = default)
    {
        // Re-evaluate eligibility on apply rather than trusting a previously
        // displayed preview or a client-supplied CanApply flag.
        CharacterAdvancementPreviewResult preview = new(CharacterAdvancementAccessStatus.ProjectionUnavailable);
        try
        {
            // Evaluate once against the exact owned state used by the signed
            // authority and eventual root-revision transaction. Repeating the
            // complete preview in this same request consumes the bounded Site
            // delegation without adding any independent evidence.
            var buildResult = await buildService.GetAsync(characterId, cancellationToken);
            if (MapBuildAccess(buildResult.Status) is { } denied)
                return new(denied);
            if (buildResult.View is not { ReadOnly: false } reviewedBuild)
                return new(CharacterAdvancementAccessStatus.SheetNotInitialized);
            var saved = await stateService.GetAsync(characterId, cancellationToken);
            if (MapStateAccess(saved.Status) is { } stateDenied)
                return new(stateDenied);
            if (saved.View is not { ReadOnly: false } state)
                return new(CharacterAdvancementAccessStatus.ProjectionUnavailable);
            if (reviewedBuild.MutationRevision != state.MutationRevision)
                return new(CharacterAdvancementAccessStatus.InvalidRequest,
                    Message: "Character state changed since advancement review.");
            var plan = await BuildPlanAsync(reviewedBuild, state, request, cancellationToken,
                validateSelectedOnly: true);
            preview = new(CharacterAdvancementAccessStatus.Ready, plan);
            if (!plan.CanApply)
                return new(CharacterAdvancementAccessStatus.InvalidRequest, plan,
                    Message: "Native class eligibility or hit point gain remains unresolved.");
            var managed = (state.RulesInputs ?? []).Any(r => CharacterNativeMagicKeys.IsManaged(r.Key));
            if (request.ConfigureCurrentLevel && preview.Plan.StartingClass && preview.Plan.CurrentClassLevel == 1 &&
                !managed && plan.NativeMagicPlanningAvailable && initialMagic is { IsConfigured: true } && receiptStore is not null && presentation is not null)
            {
                var startingRoot = await buildStore.GetAsync(characterId, cancellationToken);
                var earned = await receiptStore.GetEarnedClassLevelReceiptsAsync(characterId, cancellationToken);
                if (startingRoot?.CreationCandidate == true && startingRoot.MutationRevision == state.MutationRevision &&
                    reviewedBuild.ProgressionEntries.Count == 1 && earned.Count == 0)
                {
                    var exact = plan;
                    var primary = exact.DecisionPrimary ??
                        (await presentation.GetAsync(characterId, cancellationToken)).DecisionPrimary;
                    if (primary is not null && primary.CharacterRevision == state.MutationRevision &&
                        primary.Fingerprint == exact.NativeFingerprint &&
                        NativeClassDecisionPlanning.InitialTrainingReady(primary) &&
                        state.HitPointGains is { Count: 1 } gains &&
                        gains[0].AdvancementOccurrenceId == exact.ClassAdvancementEntryId &&
                        gains[0].ClassLevel == 1 && gains[0].HitDieValue > 0)
                    {
                        var ordinary = NativeClassDecisionPlanning.OrdinaryOptions(request.SelectedOptions);
                        var proposed = NativeClassDecisionPlanning.WithOrdinaryOptions(state, ordinary);
                        var decisions = exact.ClassDecisionResponse is { } response
                            ? NativeMagicAdvancementTranslator.ReadClassDecisions(response, state,
                                exact with { CurrentClassLevel = 0 }, exact.ClassAdvancementEntryId, primary.Fingerprint)
                            : null;
                        if (exact.RequiresResolvedDecisions && decisions is null)
                            return new(CharacterAdvancementAccessStatus.InvalidRequest, exact,
                                Message: "Starting class decision plan is unresolved.");
                        var initialRequest = new CharacterEstablishmentRequest(Guid.NewGuid(),
                            primary.CharacterRevision, primary.OriginRevision, null, primary.RulesetId, primary.Fingerprint);
                        var initial = await initialMagic.PlanInitialWithDecisionsAsync(characterId,
                            initialRequest, proposed, decisions, cancellationToken);
                        if (initial is null || !initial.Matches(characterId, initialRequest) ||
                            initial.EarnedLevel.OccurrenceId != exact.ClassAdvancementEntryId ||
                            initial.EarnedLevel.ClassId != exact.ClassConceptKey ||
                            initial.EarnedLevel.Decisions?.ExpectedOriginRevision != decisions?.ExpectedOriginRevision)
                            return new(CharacterAdvancementAccessStatus.ProjectionUnavailable, exact,
                                Message: "Verified starting class entitlement is unavailable.");
                        var change = new CharacterVerifiedAdvancementChange(initial.EarnedLevel.EventId,
                            initial.EarnedLevel.OccurrenceId, initial.EarnedLevel.ClassId, 0, 1,
                            gains[0].HitDieValue, ordinary, null, primary.Fingerprint, decisions,
                            FinalizeStartingLevel: true);
                        var batch = new CharacterVerifiedIntegerBatch(primary.CharacterRevision,
                            [change.EventId], [], ExpectedOriginRevision: primary.OriginRevision,
                            OrdinaryCasting: initial.InitialOrdinary is { } casting ? new(null, casting) : null,
                            Advancement: change);
                        var committed = await stateService.CommitVerifiedIntegerBatchAsync(characterId, batch, cancellationToken);
                        if (committed.Status != CharacterStateAccessStatus.Ready)
                            return new(MapStateAccess(committed.Status) ?? CharacterAdvancementAccessStatus.ProjectionUnavailable, exact);
                        var updated = await buildService.GetAsync(characterId, cancellationToken);
                        return updated.Status == CharacterBuildAccessStatus.Ready && updated.View is not null
                            ? new(CharacterAdvancementAccessStatus.Ready,
                                exact with { Status = "applied", CanApply = false }, updated.View)
                            : new(MapBuildAccess(updated.Status) ?? CharacterAdvancementAccessStatus.ProjectionUnavailable, exact);
                    }
                }
            }
            if (plan.NativeMagicPlanningAvailable && magicAdvancement is { IsConfigured: true } && !request.ConfigureCurrentLevel)
            {
                if (state.MutationRevision is not >= 0)
                    return new(CharacterAdvancementAccessStatus.InvalidRequest, plan,
                        Message: "Character state revision is unavailable.");
                var current = reviewedBuild;
                // Generate the new track identity before evaluation, never
                // after Core has authorized an advancement on another track.
                var occurrence = preview.Plan.ProposedOccurrenceId ??
                    request.ClassAdvancementEntryId ?? Guid.NewGuid();
                var ordinaryRequest = request with { SelectedOptions =
                    NativeClassDecisionPlanning.OrdinaryOptions(request.SelectedOptions) };
                var eventId = "native-advancement:" + Guid.NewGuid().ToString("D");
                var decision = await magicAdvancement.PlanAsync(current, state, preview.Plan, ordinaryRequest,
                    occurrence, eventId, cancellationToken);
                if (decision is null)
                    return new(CharacterAdvancementAccessStatus.ProjectionUnavailable, preview.Plan,
                        Message: "Verified magic advancement authority is unavailable.");
                var metadata = await native.GetNativeRulesetAsync(cancellationToken);
                if (ReadInt(metadata, "contractVersion") != 1 || Text(metadata, "rulesetId") != "first-party-001" ||
                    Text(metadata, "fingerprint") != decision.Fingerprint)
                    return new(CharacterAdvancementAccessStatus.ProjectionUnavailable, preview.Plan,
                        Message: "Verified magic advancement catalog changed.");
                {
                    var batch = NativeMagicAdvancementTranslator.Translate(state, current, preview.Plan, ordinaryRequest,
                        occurrence, eventId, decision with { ClassDecisionResponse = preview.Plan.ClassDecisionResponse });
                    if (batch is null)
                        return new(CharacterAdvancementAccessStatus.InvalidRequest, preview.Plan,
                            Message: "Verified ordinary casting advancement remains unresolved.");
                    var committed = await stateService.CommitVerifiedIntegerBatchAsync(characterId, batch, cancellationToken);
                    if (committed.Status != CharacterStateAccessStatus.Ready)
                        return new(MapStateAccess(committed.Status) ?? CharacterAdvancementAccessStatus.ProjectionUnavailable, preview.Plan);
                    var updated = await buildService.GetAsync(characterId, cancellationToken);
                    return updated.Status == CharacterBuildAccessStatus.Ready && updated.View is not null
                        ? new(CharacterAdvancementAccessStatus.Ready,
                            preview.Plan with { Status = "applied", CanApply = false,
                                ClassAdvancementEntryId = occurrence }, updated.View)
                        : new(MapBuildAccess(updated.Status) ?? CharacterAdvancementAccessStatus.ProjectionUnavailable, preview.Plan);
                }
            }
            if (preview.Plan.RequiresResolvedDecisions && !preview.Plan.DraftDecisionConfiguration)
                return new(CharacterAdvancementAccessStatus.InvalidRequest, preview.Plan,
                    Message: "Earned class decisions require the existing verified advancement transaction.");
            if (managed)
                return new(CharacterAdvancementAccessStatus.InvalidRequest, preview.Plan,
                    Message: "Managed ordinary casting requires a verified advancement transition.");
            var root = await buildStore.ApplyProgressionAdvancementAsync(
                characterId,
                request.ClassAdvancementEntryId,
                CharacterAdvancementKind.Class,
                preview.Plan.ClassConceptKey,
                request.HitDieValue,
                null,
                timeProvider.GetUtcNow(),
                cancellationToken,
                request.SelectedOptions,
                request.ConfigureCurrentLevel,
                preview.Plan.CurrentClassLevel);
            if (root is null)
                return new(CharacterAdvancementAccessStatus.SheetNotInitialized, preview.Plan);
            var refreshed = await buildService.GetAsync(characterId, cancellationToken);
            if (refreshed.Status != CharacterBuildAccessStatus.Ready ||
                refreshed.View is null)
                return new(MapBuildAccess(refreshed.Status) ??
                    CharacterAdvancementAccessStatus.ProjectionUnavailable, preview.Plan);
            return new(CharacterAdvancementAccessStatus.Ready,
                preview.Plan with { Status = "applied", CanApply = false },
                refreshed.View);
        }
        catch (RulesCoreGatewayException exception)
        {
            return new(CharacterAdvancementAccessStatus.ProjectionUnavailable, preview.Plan, Message: exception.Message);
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or ArgumentException or KeyNotFoundException or OverflowException or NotSupportedException or JsonException)
        {
            return new(CharacterAdvancementAccessStatus.InvalidRequest,
                preview.Plan, Message: exception.Message);
        }
    }

    internal async Task<CharacterAdvancementPlanView?> ReviewEstablishmentAsync(
        Guid characterId, CharacterClassAdvancementRequest request,
        NativeClassDecisionPrimarySnapshot source, CancellationToken token)
    {
        var build = await buildService.GetAsync(characterId, token);
        var state = await stateService.GetAsync(characterId, token);
        if (build.View is not { ReadOnly: false } b || state.View is not { ReadOnly: false } s ||
            b.MutationRevision != source.CharacterRevision || s.MutationRevision != b.MutationRevision ||
            source.CharacterId != characterId || !source.TrainingSourcesComplete) return null;
        return await BuildPlanAsync(b, s, request, token, source);
    }

    private async Task<CharacterAdvancementPlanView> BuildPlanAsync(
        CharacterBuildView build,
        CharacterStateView? state,
        CharacterClassAdvancementRequest request,
        CancellationToken cancellationToken,
        NativeClassDecisionPrimarySnapshot? establishmentSource = null,
        bool validateSelectedOnly = false)
    {
        var decisionPrimary = establishmentSource;
        ArgumentNullException.ThrowIfNull(request);
        if (request.PrestigeClassAdvancementEntryId is not null ||
            !string.IsNullOrWhiteSpace(request.PrestigeClassConceptKey) ||
            !string.IsNullOrWhiteSpace(request.SubclassConceptKey))
            throw new ArgumentException(
                "Prestige Class and Subclass advancement require a native eligibility policy.");

        var classes = build.ProgressionEntries
            .Where(entry => entry.Kind == CharacterBuildAdvancementKinds.Class)
            .ToArray();
        var selected = request.ClassAdvancementEntryId is Guid occurrence
            ? classes.SingleOrDefault(entry => entry.Id == occurrence)
            : null;
        if (request.ClassAdvancementEntryId is not null && selected is null)
            throw new ArgumentException("Selected Class advancement occurrence was not found.");

        var classId = request.ClassConceptKey?.Trim() ?? selected?.RuleConceptKey;
        if (string.IsNullOrWhiteSpace(classId) ||
            !classId.StartsWith("class.", StringComparison.Ordinal) ||
            classId.Length > 160 ||
            (selected is not null && selected.RuleConceptKey != classId))
            throw new ArgumentException("A matching native Class ID is required.");
        if (selected is null && classes.Length == 0)
            throw new ArgumentException("Choose a starting Class before using the advancement workflow.");
        if (selected is null && classes.Any(entry => entry.RuleConceptKey == classId))
            throw new ArgumentException("The Class is already represented by an advancement occurrence.");
        if (classes.Any(entry => entry.Level is not > 0 or > 1000) ||
            classes.Select(entry => entry.RuleConceptKey).Distinct(StringComparer.Ordinal).Count() != classes.Length ||
            build.ProgressionEntries.Any(entry => entry.Kind != CharacterBuildAdvancementKinds.Class))
            throw new ArgumentException(
                "The saved advancement history includes an unsupported option or ambiguous class occurrence.");
        var suppliedDecisions = NativeClassDecisionPlanning.Selections(classId, request.SelectedOptions);
        if (suppliedDecisions is null) throw new ArgumentException("Invalid native class decision choice.");
        if (request.SelectedOptions is { Count: > 64 })
            throw new ArgumentException("Too many native option selections.");
        request = request with { SelectedOptions = NativeClassDecisionPlanning.OrdinaryOptions(request.SelectedOptions) };

        // Foundational choices, conditions, equipment and ordinary resource
        // state are not class-level advancements. Do not block advancement
        // merely because this routine state exists. Unknown rule choices must
        // still fail closed until they have native option identities.
        if (request.SelectedOptions is { Count: > 64 } ||
            request.SelectedOptions?.Any(pair =>
                !IsWellFormedOptionSlot(pair.Key, pair.Value) || string.IsNullOrWhiteSpace(pair.Value) ||
                pair.Value.Length > 160 || pair.Value != pair.Value.Trim()) == true)
            throw new ArgumentException("Invalid native option selections.");
        var savedOptionValues = (state?.RulesInputs ?? [])
            .Where(input => input.Kind == CharacterRulesInputKinds.Choice &&
                input.Key.StartsWith(NativeCharacterOptionSelections.SlotPrefix, StringComparison.Ordinal))
            .ToDictionary(input => input.Key, input => input.TextValue, StringComparer.Ordinal);
        if (request.SelectedOptions is { Count: > 0 })
        {
            var inputs = (state?.RulesInputs ?? []).Where(input =>
                input.Kind != CharacterRulesInputKinds.Choice ||
                !request.SelectedOptions.ContainsKey(input.Key)).ToList();
            inputs.AddRange(request.SelectedOptions.Select(pair => new CharacterRulesInputStateView(
                Guid.Empty, CharacterRulesInputKinds.Choice, pair.Key,
                null, null, pair.Value, default, default)));
            state = (state ?? throw new ArgumentException("Character state is unavailable.")) with { RulesInputs = inputs };
        }
        var nativeChoices = NativeCharacterOptionSelections.FromState(state);
        if (nativeChoices.HasUnmappedChoices)
            throw new ArgumentException(
                "Saved rule choices must have distinct native option slots and identities before advancement.");
        if (request.HitDieValue is < 1 or > 1000)
            throw new ArgumentException("Hit point gain must be a positive bounded integer.");

        var metadata = await native.GetNativeRulesetAsync(cancellationToken);
        var rulesetId = Text(metadata, "rulesetId");
        var fingerprint = Text(metadata, "fingerprint");
        if (ReadInt(metadata, "contractVersion") != 1 ||
            string.IsNullOrWhiteSpace(rulesetId) || string.IsNullOrWhiteSpace(fingerprint) ||
            fingerprint.Length != 64 ||
            metadata["capabilities"]?["advancementEligibility"]?.GetValue<string>() != "supported-subset")
            throw new RulesCoreGatewayException("Native class eligibility is not available.");

        var nativeMagicPlanningAvailable = metadata["capabilities"]?["verifiedMagicPlanning"]?.GetValue<string>() == "owner-revision-v1";
        var catalog = await native.SearchNativeOptionsAsync(
            fingerprint, "class", classId, 100, 0, cancellationToken);
        if (Text(catalog, "rulesetId") != rulesetId ||
            Text(catalog, "fingerprint") != fingerprint ||
            catalog["options"] is not JsonArray items)
            throw new RulesCoreGatewayException("Native class catalog response does not match the active snapshot.");
        var match = items.FirstOrDefault(item => Text(item, "id") == classId &&
            Text(item, "kind") == "class");
        var className = Text(match, "name");
        if (string.IsNullOrWhiteSpace(className))
            throw new ArgumentException("Class has no authoritative native identity.");

        if (request.SelectedOptions?.Any(pair =>
            !pair.Key.StartsWith("native-option." + classId + ".", StringComparison.Ordinal) &&
            !(selected is not null && pair.Key.StartsWith("native-asi." + selected.Id.ToString("D") + ":", StringComparison.Ordinal))) == true)
            throw new ArgumentException("The option slot does not belong to the Class being configured.");
        var currentLevel = selected?.Level ?? 0;
        if (request.ExpectedClassLevel is int expected && expected != currentLevel)
            throw new ArgumentException("The Class level changed. Reopen the advancement review.");
        if (request.ConfigureCurrentLevel && selected is null)
            throw new ArgumentException("Choose an existing Class to configure its current choices.");
        if (request.ConfigureCurrentLevel && request.HitDieValue is not null)
            throw new ArgumentException("Current Class choices do not change hit point gains.");
        var targetLevel = request.ConfigureCurrentLevel ? currentLevel : checked(currentLevel + 1);
        var characterLevel = classes.Sum(entry => entry.Level!.Value);
        var scores = build.BaseAbilityScoreInputs
            .GroupBy(entry => entry.AbilityKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Last().Score, StringComparer.Ordinal);
        var nativeInput = new
        {
            rulesetId,
            fingerprint,
            abilityScores = scores,
            advancements = classes.Select(entry => new {
                classId = entry.RuleConceptKey,
                level = entry.Level!.Value,
                occurrenceId = entry.Id.ToString("D")
            }).ToArray(),
            selectedOptions = nativeChoices.Ids
        };
        var rawRequest = JsonSerializer.SerializeToElement(new
        {
            rulesetId, fingerprint, candidateId = classId, character = nativeInput,
            hitDieValue = request.HitDieValue
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        // A current-level configuration is not a request to acquire another
        // class level. In particular it must work even at the final authored
        // level, where a next-level decision would legitimately be ineligible.
        JsonNode? eligibility = null;
        var eligibilityStatus = "eligible";
        var requirements = new JsonArray();
        if (!request.ConfigureCurrentLevel)
        {
            eligibility = await native.EvaluateNativeAdvancementAsync(rawRequest, cancellationToken);
            eligibilityStatus = Text(eligibility, "status") ?? "invalid";
            if (Text(eligibility, "rulesetId") != rulesetId ||
                Text(eligibility, "fingerprint") != fingerprint ||
                Text(eligibility, "candidateId") != classId ||
                Text(eligibility, "candidateKind") != "class" ||
                ReadInt(eligibility, "contractVersion") != 1 ||
                eligibilityStatus is not ("eligible" or "ineligible" or "unresolved" or "invalid"))
                throw new RulesCoreGatewayException("Native eligibility result is inconsistent.");
            requirements = eligibility["requirements"] as JsonArray ??
                throw new RulesCoreGatewayException("Native eligibility requirements are missing.");
        }

        var blockers = new List<RulesCoreCharacterProjectionConflictView>();
        bool requiresResolvedDecisions = false, draftDecisionConfiguration = false;
        Guid? proposedOccurrence = null;
        JsonNode? classDecisionResponse = null;
        var displayChoices = new List<RulesCoreCharacterChoiceView>();
        var changes = new List<CharacterAdvancementChangeView> {
            new(request.ConfigureCurrentLevel ? "class-configuration" : "class-level", className,
                request.ConfigureCurrentLevel ? $"Configure level {currentLevel}" :
                    $"Level {currentLevel} → {targetLevel}")
        };
        if (!request.ConfigureCurrentLevel && currentLevel > 0 && magicAdvancement?.AcquisitionUsesCurrentLevel == true)
            changes.Add(new("spell-acquisition-window", "Spell selections",
                "Taking this level closes any unused limited spell selections from the current class level. Review Verified spell access before applying."));
        foreach (var requirement in requirements)
        {
            if (Text(requirement, "status") == "satisfied") continue;
            blockers.Add(new RulesCoreCharacterProjectionConflictView(
                Text(requirement, "key") ?? "native-requirement", "native-eligibility",
                Text(requirement, "detail") ?? "Native prerequisite unresolved.",
                [], [classId]));
        }
        // A class progression row alone does not settle Patron, Pact,
        // invocation or other mandatory option choices. Project the proposed
        // class state and block apply when Rules Core reports required choices.
        // Editing existing class choices is not a request for the next class
        // level. Its authorization comes from the current-level projection and
        // each selected option's eligibility below, not a next-level gate.
        // Editing existing selections and advancing a class take different
        // eligibility paths, but both must resolve required native choices.
        if (request.ConfigureCurrentLevel || eligibilityStatus == "eligible")
        {
            var proposedAdvancements = classes.Select(entry => new {
                classId = entry.RuleConceptKey,
                level = entry.Id == selected?.Id ? targetLevel : entry.Level!.Value,
                occurrenceId = entry.Id.ToString("D")
            }).ToList();
            if (selected is null)
                proposedAdvancements.Add(new {
                    classId, level = targetLevel, occurrenceId = "prospective-class"
                });
            const string improvementPrefix = "native-asi.";
            var improvements = (state?.RulesInputs ?? [])
                .Where(input => input.Kind == CharacterRulesInputKinds.Choice &&
                    input.Key.StartsWith(improvementPrefix, StringComparison.Ordinal) &&
                    !string.IsNullOrWhiteSpace(input.TextValue))
                .ToDictionary(input => input.Key[improvementPrefix.Length..], input => input.TextValue!, StringComparer.Ordinal);
            var proposedInput = JsonSerializer.SerializeToElement(new {
                rulesetId, fingerprint, abilityScores = scores,
                advancements = proposedAdvancements,
                abilityScoresAreBaseInputs = true,
                includeProvisionalAbilityValues = true,
                abilityImprovements = improvements,
                selectedOptions = nativeChoices.Ids
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var projected = await native.ProjectNativeCharacterAsync(
                proposedInput, cancellationToken);
            if (Text(projected, "rulesetId") != rulesetId ||
                Text(projected, "fingerprint") != fingerprint ||
                ReadInt(projected, "contractVersion") != 1)
                throw new RulesCoreGatewayException(
                    "Native projected character does not match the selected ruleset.");
            if (Text(projected, "status") == "invalid")
                blockers.Add(new RulesCoreCharacterProjectionConflictView(
                    "native-projection", "native-eligibility",
                    "Rules Core rejected the proposed class progression.", [], [classId]));
            // Projection may be partial for unrelated unresolved defenses,
            // movement, or spells. Only option errors block this advancement.
            // Individual selected option prerequisites are checked below.
            if (projected["issues"] is JsonArray projectedIssues)
                foreach (var issue in projectedIssues)
                {
                    var code = Text(issue, "code");
                    if (NativeCharacterOptionSelections.BlocksNativeOptionMechanics(code))
                        blockers.Add(new RulesCoreCharacterProjectionConflictView(
                            code ?? "native-option-issue", "native-option",
                            Text(issue, "detail") ?? "A selected native option is not valid.",
                            [], [Text(issue, "path") ?? classId]));
                }
            JsonNode effectiveProjection = projected;
            var resolvedDecisionKeys = new HashSet<string>(StringComparer.Ordinal);
            if (projected["classDecisionTracks"] is JsonArray { Count: > 1 })
                blockers.Add(new RulesCoreCharacterProjectionConflictView(
                    "native-class-decision-composition-unavailable", "native-choice",
                    "Multiple decision-bearing class histories require a single combined authoritative projection.",
                    [], [classId]));
            else if (projected["classDecisionTracks"] is JsonArray { Count: > 0 } decisionTracks)
            {
                foreach (var track in decisionTracks)
                {
                    if (Text(track, "classId") is not { Length: > 0 } decisionClass ||
                        Text(track, "occurrenceId") is not { Length: > 0 } decisionOccurrence ||
                        ReadInt(track, "classLevel") is not int decisionLevel ||
                        track?["requiredChoiceKeys"] is not JsonArray decisionKeys)
                        throw new RulesCoreGatewayException("Invalid native class decision track.");
                    var target = decisionClass == classId &&
                        decisionOccurrence == (selected?.Id.ToString("D") ?? "prospective-class") &&
                        decisionLevel == targetLevel;
                    var currentTrack = classes.SingleOrDefault(e => e.RuleConceptKey == decisionClass);
                    var root = target && request.ConfigureCurrentLevel
                        ? await buildStore.GetAsync(build.CharacterId, cancellationToken) : null;
                    var draft = target && request.ConfigureCurrentLevel && currentLevel == 1 &&
                        root?.CreationCandidate == true && root.MutationRevision == build.MutationRevision &&
                        (receiptStore is null || !(await receiptStore.GetEarnedClassLevelReceiptsAsync(
                            build.CharacterId, cancellationToken)).Any(r => r.OccurrenceId == currentTrack?.Id));
                    var advancing = target && (!request.ConfigureCurrentLevel || draft);
                    var id = currentTrack?.Id ?? NativeClassDecisionPlanning.ProposedOccurrence(build, decisionClass);
                    if (target)
                    {
                        proposedOccurrence = id;
                        requiresResolvedDecisions = true;
                        draftDecisionConfiguration = draft;
                    }
                    var chosen = advancing
                        ? NativeClassDecisionPlanning.CombineDraftSelections(draft ? state : null, decisionClass, suppliedDecisions)
                        : new Dictionary<string, string>();
                    JsonNode? response = null;
                    if (classDecisionAuthority is not null && presentation is not null &&
                        state is not null && build.MutationRevision == state.MutationRevision &&
                        (decisionPrimary ??= (await presentation.GetAsync(build.CharacterId, cancellationToken)).DecisionPrimary) is { } source &&
                        source.CharacterId == build.CharacterId && source.CharacterRevision == state.MutationRevision &&
                        source.Fingerprint == fingerprint && source.RulesetId == rulesetId &&
                        (!advancing || source.TrainingSourcesComplete))
                    {
                        var candidate = JsonNode.Parse(source.Primary.GetRawText())!.AsObject();
                        candidate["advancements"] = JsonSerializer.SerializeToNode(proposedAdvancements.Select(a =>
                            new { a.classId, a.level, occurrenceId = a.occurrenceId == "prospective-class"
                                ? (proposedOccurrence ?? NativeClassDecisionPlanning.ProposedOccurrence(build, classId)).ToString("D")
                                : a.occurrenceId }));
                        candidate["selectedOptions"] = JsonSerializer.SerializeToNode(nativeChoices.Ids);
                        candidate["abilityImprovements"] = JsonSerializer.SerializeToNode(improvements);
                        response = await classDecisionAuthority.ResolveAsync(new(build.CharacterId,
                            source.CharacterRevision, source.OriginRevision, rulesetId, fingerprint,
                            decisionClass, advancing && (draft || currentTrack is null) ? null : id, id,
                            decisionLevel, JsonSerializer.SerializeToElement(candidate), chosen,
                            advancing ? "advance" : "project"), cancellationToken);
                    }
                    var outcome = response?["result"];
                    var status = Text(outcome, "status");
                    if (advancing && target && outcome?["choices"] is JsonArray offered)
                        displayChoices.AddRange(NativeClassDecisionPlanning.ReadChoices(decisionClass, offered, chosen));
                    if (status == "resolved" && (!advancing || outcome?["plan"] is JsonObject) &&
                        outcome?["projection"] is JsonObject restored &&
                        Text(restored, "rulesetId") == rulesetId && Text(restored, "fingerprint") == fingerprint &&
                        ReadInt(restored, "contractVersion") == 1 &&
                        restored["requiredChoices"] is JsonArray remaining &&
                        decisionKeys.All(k => !remaining.Any(r => r?.GetValue<string>() == k?.GetValue<string>())))
                    {
                        foreach (var key in decisionKeys)
                            if (key?.GetValue<string>() is { Length: > 0 } name) resolvedDecisionKeys.Add(name);
                        // The response covers the entire proposed character,
                        // even if another class is the advancement target.
                        effectiveProjection = restored;
                        if (advancing && target) classDecisionResponse = response;
                    }
                    else
                    {
                        if (status == "choice-required" && outcome?["choices"] is JsonArray { Count: > 0 })
                            foreach (var key in decisionKeys)
                                if (key?.GetValue<string>() is { Length: > 0 } name) resolvedDecisionKeys.Add(name);
                        blockers.Add(new RulesCoreCharacterProjectionConflictView(
                            "native-class-decisions:" + decisionClass, "native-choice",
                            status == "choice-required" ? "Complete the native class acquisition choices."
                                : "Verified class decision plan unavailable: " + (status ?? "source-authority-unavailable"),
                            [], [decisionClass]));
                    }
                }
            }
            // These are resulting native grants and capacities, not a second
            // mechanical calculation or a mutation of the current resource balance.
            var previewOccurrence = selected?.Id.ToString("D") ??
                (ReferenceEquals(effectiveProjection, projected) ? "prospective-class" :
                    (proposedOccurrence ?? NativeClassDecisionPlanning.ProposedOccurrence(build, classId)).ToString("D"));
            changes.AddRange(NativeClassAdvancementPresentation.ReadChanges(effectiveProjection,
                classId, previewOccurrence, targetLevel));
            if (suppliedDecisions.Count > 0 && (!requiresResolvedDecisions ||
                request.ConfigureCurrentLevel && !draftDecisionConfiguration))
                blockers.Add(new RulesCoreCharacterProjectionConflictView(
                    "native-class-decision-not-earnable", "native-choice",
                    "The submitted class decisions are not part of this acquisition.", [], [classId]));
            if (projected["requiredChoices"] is not JsonArray required)
                throw new RulesCoreGatewayException(
                    "Native projection did not describe required advancement choices.");
            var requiredNames = new List<string>();
            foreach (var choice in required)
            {
                var name = choice?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(name) && !resolvedDecisionKeys.Contains(name))
                {
                    requiredNames.Add(name);
                    blockers.Add(new RulesCoreCharacterProjectionConflictView(
                        name, "native-choice",
                        "Resolve the mandatory native advancement choice: " + name, [], [classId]));
                }
            }
            var acceptedImprovements = new HashSet<string>(StringComparer.Ordinal);
            if (selected is not null && projected["abilityImprovementChoices"] is JsonArray earnedImprovements)
                foreach (var improvement in earnedImprovements)
                {
                    var key = improvementPrefix + Text(improvement, "key");
                    if (!key.StartsWith(improvementPrefix + selected.Id.ToString("D") + ":", StringComparison.Ordinal) ||
                        Text(improvement, "classId") != classId || ReadInt(improvement, "classLevel") is not int earnedLevel ||
                        improvement?["options"] is not JsonArray nativeOptions) continue;
                    var status = Text(improvement, "status");
                    var options = nativeOptions.Where(option => Text(option, "value") is { Length: > 0 } &&
                        Text(option, "displayName") is { Length: > 0 })
                        .Select(option => new RulesCoreCharacterChoiceOptionView(Text(option, "value")!,
                            Text(option, "displayName")!, null)).ToArray();
                    if (status == "resolved") acceptedImprovements.Add(key);
                    displayChoices.Add(new(key, key, $"Level {earnedLevel} Ability Score Improvement (may defer)",
                        "ability-score", status ?? "incomplete", options, Text(improvement, "selectedValue"),
                        classId, new RulesCoreCharacterMechanicProvenanceView([], [], [])));
                }
            if (request.SelectedOptions?.Any(pair => pair.Key.StartsWith(improvementPrefix, StringComparison.Ordinal) &&
                !acceptedImprovements.Contains(pair.Key)) == true)
                blockers.Add(new RulesCoreCharacterProjectionConflictView("native-asi-invalid", "native-choice",
                    "Select a valid allocation for an earned ability score improvement.", [], [classId]));
            var validatedOptionIds = new HashSet<string>(StringComparer.Ordinal);
            if (projected["classOptionGroups"] is JsonArray groups)
            {
                var choices = await LoadNativeClassChoicesAsync(groups, state, classId,
                    selected?.Id.ToString("D") ?? "prospective-class", targetLevel,
                    proposedInput, cancellationToken, validateSelectedOnly);
                displayChoices.AddRange(choices);
                var startingDraft = request.ConfigureCurrentLevel && currentLevel == 1 &&
                    (await buildStore.GetAsync(build.CharacterId, cancellationToken))?.CreationCandidate == true;
                foreach (var group in groups.Where(group => !startingDraft && Text(group, "classId") == classId &&
                    ReadInt(group, "replacementsPerLevel") is not null))
                {
                    var key = NativeCharacterOptionSelections.SlotPrefix + classId + "." + Text(group, "groupKey");
                    var maximum = request.ConfigureCurrentLevel ? 0 : ReadInt(group, "replacementsPerLevel")!.Value;
                    var replacements = choices.Count(choice =>
                        (choice.ChoiceKey == key || choice.ChoiceKey.StartsWith(key + ".", StringComparison.Ordinal)) &&
                        savedOptionValues.TryGetValue(choice.ChoiceKey, out var previous) &&
                        choice.SelectedValue != previous);
                    if (replacements > maximum)
                        blockers.Add(new RulesCoreCharacterProjectionConflictView(
                            "native-option-replacement-limit", "native-choice",
                            request.ConfigureCurrentLevel
                                ? "Replace earned " + Text(group, "displayName") + " choices when taking another level in this Class."
                                : $"This Class level allows at most {maximum} {Text(group, "displayName")} replacement.",
                            [], [classId]));
                }
                foreach (var choice in choices.Where(c => c.State == "resolved" && c.SelectedValue is not null))
                    validatedOptionIds.Add(choice.SelectedValue!);
                foreach (var choice in choices.Where(c => c.State is "required" or "invalid"))
                    blockers.Add(new RulesCoreCharacterProjectionConflictView(
                        choice.ChoiceKey, "native-choice",
                        choice.State == "required" ? "Resolve the mandatory native advancement choice: " + choice.DisplayName
                            : "The selected native option is not eligible.",
                        [], [classId]));
                // A structurally valid client key is not authority. Each
                // submitted option must occupy a group/slot actually returned
                // by Core for this exact prospective class occurrence.
                if (request.SelectedOptions?.Any(pair =>
                    pair.Key.StartsWith(NativeCharacterOptionSelections.SlotPrefix, StringComparison.Ordinal) &&
                    !choices.Any(c => c.ChoiceKey == pair.Key && c.SelectedValue == pair.Value &&
                        c.State == "resolved")) == true)
                    blockers.Add(new RulesCoreCharacterProjectionConflictView(
                        "native-option-slot-invalid", "native-choice",
                        "The selection does not match a resolved native choice slot.", [], [classId]));
            }
            else
            {
                // Temporary compatibility with older Core projections. Do not
                // accept new group keys without a structured Core response.
                if (request.SelectedOptions?.Any(pair => !IsSupportedOptionSlot(pair.Key, pair.Value)) == true)
                    throw new ArgumentException("Invalid legacy native option selections.");
                if (classId == "class.warlock")
                    displayChoices.AddRange(await LoadWarlockChoicesAsync(
                        state, rulesetId, fingerprint, requiredNames, proposedInput, cancellationToken));
                var subclassSlot = "native-option." + classId + ".subclass";
                var savedSubclass = state?.RulesInputs?.FirstOrDefault(input =>
                    input.Kind == CharacterRulesInputKinds.Choice && input.Key == subclassSlot)?.TextValue;
                if (requiredNames.Contains("advancement." + classId + ".subclass", StringComparer.Ordinal) ||
                    savedSubclass is not null)
                {
                    var subclass = await LoadSubclassChoiceAsync(classId, subclassSlot, savedSubclass,
                        rulesetId, fingerprint, proposedInput, cancellationToken);
                    displayChoices.Add(subclass);
                    if (subclass.Options.All(option => option.EligibilityStatus != "eligible"))
                        blockers.Add(new RulesCoreCharacterProjectionConflictView(
                            "native-subclass-unavailable", "native-choice",
                            "No eligible published native subclass is available for " + className + " at this level.",
                            [], [classId]));
                    // A saved subclass must belong to this slot, not another class.
                    if (savedSubclass is not null && !subclass.Options.Any(option =>
                        option.Value == savedSubclass && option.EligibilityStatus == "eligible"))
                        blockers.Add(new RulesCoreCharacterProjectionConflictView(
                            "native-subclass-invalid", "native-choice",
                            "The selected subclass does not belong to this class or is not eligible.", [], [classId]));
                }
            }
            // A class-level eligibility result alone does not validate selected
            // option prerequisites. Evaluate each option as a prospective choice
            // against the proposed level and the other already-selected options.
            // Structured slots have already evaluated the selected option
            // against the same prospective character minus that exact option.
            // Independently verify only options outside those resolved slots
            // (for example, selections from another class track).
            foreach (var selectedOption in nativeChoices.Ids.Where(id => !validatedOptionIds.Contains(id)))
            {
                var otherOptions = nativeChoices.Ids.Where(id => id != selectedOption).ToArray();
                var optionRequest = JsonSerializer.SerializeToElement(new {
                    rulesetId, fingerprint, candidateId = selectedOption,
                    character = new {
                        rulesetId, fingerprint, abilityScores = scores,
                        advancements = proposedAdvancements,
                        selectedOptions = otherOptions
                    }
                }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                var optionEligibility = await native.EvaluateNativeAdvancementAsync(
                    optionRequest, cancellationToken);
                if (Text(optionEligibility, "rulesetId") != rulesetId ||
                    Text(optionEligibility, "fingerprint") != fingerprint ||
                    Text(optionEligibility, "candidateId") != selectedOption ||
                    ReadInt(optionEligibility, "contractVersion") != 1)
                    throw new RulesCoreGatewayException(
                        "Native option eligibility result is inconsistent.");
                if (Text(optionEligibility, "status") != "eligible" ||
                    optionEligibility["eligible"]?.GetValue<bool>() != true)
                    blockers.Add(new RulesCoreCharacterProjectionConflictView(
                        selectedOption, "native-option",
                        string.Join(" ", (optionEligibility["requirements"] as JsonArray ?? new JsonArray())
                                .Where(requirement => Text(requirement, "status") != "satisfied")
                                .Select(requirement => Text(requirement, "detail") ??
                                    "Native option prerequisite is unresolved.")),
                        [], [selectedOption]));
            }
        }

        // Newly created starting tracks must earn their first level before
        // verified advancement. Historical characters and deployments without
        // the configured native authority retain their existing path.
        if (!request.ConfigureCurrentLevel && classes.Length == 1 && classes[0].Level == 1 &&
            nativeMagicPlanningAvailable && initialMagic is { IsConfigured: true } && receiptStore is not null &&
            (await buildStore.GetAsync(build.CharacterId, cancellationToken))?.CreationCandidate == true &&
            (await receiptStore.GetEarnedClassLevelReceiptsAsync(build.CharacterId, cancellationToken)).Count == 0)
            blockers.Add(new RulesCoreCharacterProjectionConflictView(
                "starting-class-not-earned", "native-choice",
                "Complete Origin, starting training, and the level-one Hit Die, then save the starting Class choices.", [],
                [classes[0].RuleConceptKey]));
        if (!request.ConfigureCurrentLevel && request.HitDieValue is null)
            blockers.Add(new RulesCoreCharacterProjectionConflictView(
                "hit-point-gain", "character-input",
                "Select the hit point gain for the next Class level.", [], [classId]));
        if (!request.ConfigureCurrentLevel && eligibilityStatus != "eligible" &&
            blockers.Count == 0)
            blockers.Add(new RulesCoreCharacterProjectionConflictView(
                "class-eligibility", "native-eligibility",
                "Native Rules Core did not authorize this advancement.", [], [classId]));

        var canApply = (request.ConfigureCurrentLevel ||
            (eligibilityStatus == "eligible" && eligibility?["eligible"]?.GetValue<bool>() == true)) &&
            (request.ConfigureCurrentLevel || request.HitDieValue is > 0) && blockers.Count == 0;
        return new CharacterAdvancementPlanView(
            Operation: request.ConfigureCurrentLevel ? "configure-class" : selected is null ? "add-class" : "advance-class",
            ClassAdvancementEntryId: selected?.Id ?? Guid.Empty,
            ClassConceptKey: classId,
            ClassDisplayName: className,
            StartingClass: selected is not null && selected.Ordinal == 0,
            CurrentClassLevel: currentLevel,
            TargetClassLevel: targetLevel,
            CurrentCharacterLevel: characterLevel,
            TargetCharacterLevel: request.ConfigureCurrentLevel ? characterLevel : checked(characterLevel + 1),
            HitPointGainRequired: !request.ConfigureCurrentLevel,
            HitDieValue: request.HitDieValue,
            Status: canApply ? "ready" : eligibilityStatus == "eligible"
                ? "choice-required" : eligibilityStatus,
            CanApply: canApply,
            Prerequisites: [],
            RequiredChoices: displayChoices,
            BlockingConflicts: blockers,
            Changes: changes, NativeFingerprint: fingerprint,
            RequiresResolvedDecisions: requiresResolvedDecisions,
            ProposedOccurrenceId: proposedOccurrence, ClassDecisionResponse: classDecisionResponse,
            DraftDecisionConfiguration: draftDecisionConfiguration, DecisionPrimary: decisionPrimary,
            NativeMagicPlanningAvailable: nativeMagicPlanningAvailable);
    }

    private async Task<IReadOnlyList<RulesCoreCharacterChoiceView>> LoadNativeClassChoicesAsync(
        JsonArray groups, CharacterStateView? state, string classId, string occurrenceId,
        int targetLevel, JsonElement proposedInput, CancellationToken cancellationToken,
        bool validateSelectedOnly = false)
    {
        var prefix = NativeCharacterOptionSelections.SlotPrefix + classId + ".";
        var saved = (state?.RulesInputs ?? []).Where(input =>
            input.Kind == CharacterRulesInputKinds.Choice && input.Key.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(input => input.Key, input => input.TextValue, StringComparer.Ordinal);
        var slots = new List<(string Group, string Kind, string Key, string Label)>();
        var candidates = new Dictionary<string, IReadOnlyList<RulesCoreCharacterChoiceOptionView>>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in groups.Where(group => Text(group, "classId") == classId))
        {
            var groupKey = Text(group, "groupKey");
            var name = Text(group, "displayName");
            var kind = Text(group, "optionKind");
            var mode = Text(group, "slotMode");
            if (Text(group, "occurrenceId") != occurrenceId || ReadInt(group, "classLevel") != targetLevel ||
                string.IsNullOrWhiteSpace(groupKey) || groupKey.Length > 80 ||
                !groupKey.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-') ||
                !seen.Add(groupKey) || string.IsNullOrWhiteSpace(name) ||
                string.IsNullOrWhiteSpace(kind) || mode is not ("single" or "numbered") ||
                ReadInt(group, "openSlots") is not int open || open is < 0 or > 64 ||
                group?["selectedValues"] is not JsonArray selectedValues || group["options"] is not JsonArray options ||
                options.Count > 5000)
                throw new RulesCoreGatewayException("Native class option group is inconsistent.");
            var available = options.Select(option =>
            {
                var value = Text(option, "value");
                var display = Text(option, "displayName");
                if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(display) ||
                    value.Length > 160)
                    throw new RulesCoreGatewayException("Native class option is inconsistent.");
                return new RulesCoreCharacterChoiceOptionView(value, display, value);
            }).ToArray();
            if (available.Select(option => option.Value).Distinct(StringComparer.Ordinal).Count() != available.Length)
                throw new RulesCoreGatewayException("Duplicate native class option.");
            candidates.Add(groupKey, available);

            var key = prefix + groupKey;
            if (key.Length > 156)
                throw new RulesCoreGatewayException("Native class option key exceeds the transport bound.");
            bool NumberedSlot(string slot)
            {
                var start = key + ".";
                return slot.StartsWith(start, StringComparison.Ordinal) &&
                    int.TryParse(slot[start.Length..], out var n) && n is >= 1 and <= 64 &&
                    slot == start + n;
            }
            var used = saved.Keys.Where(k => mode == "single" ? k == key : NumberedSlot(k))
                .OrderBy(k => k, StringComparer.Ordinal).ToArray();
            var reported = selectedValues.Select(v => v?.GetValue<string>()).ToArray();
            if (reported.Any(string.IsNullOrWhiteSpace) ||
                !reported.OrderBy(v => v, StringComparer.Ordinal)
                    .SequenceEqual(used.Select(k => saved[k]).OrderBy(v => v, StringComparer.Ordinal), StringComparer.Ordinal) ||
                mode == "single" && (open > 1 || open + used.Length > 1) ||
                mode == "numbered" && open + used.Length > 64)
                throw new ArgumentException("Native class option selection does not match its slot group.");
            if (mode == "single")
            {
                if (open == 1 || used.Length == 1) slots.Add((groupKey, kind, key, name));
                continue;
            }
            foreach (var occupied in used)
                slots.Add((groupKey, kind, occupied, name));
            for (var n = 1; open > 0 && n <= 64; n++)
            {
                var numbered = key + "." + n;
                if (saved.ContainsKey(numbered)) continue;
                slots.Add((groupKey, kind, numbered, name + " " + n));
                open--;
            }
        }
        if (saved.Keys.Any(key => !slots.Any(slot => slot.Key == key)))
            throw new ArgumentException("A saved or proposed option does not belong to a native class option group.");

        var outcomes = new Dictionary<(string Candidate, string? Replaced), NativeCharacterOptionSelections.Eligibility>();
        foreach (var group in slots.GroupBy(slot => saved.GetValueOrDefault(slot.Key)))
        {
            var ids = group.SelectMany(slot => candidates[slot.Group])
                .Select(option => option.Value).Distinct(StringComparer.Ordinal);
            // An apply does not need a catalog of hypothetical replacements.
            // Missing slots remain required and unlisted selections invalid.
            if (validateSelectedOnly)
                ids = ids.Where(id => id == group.Key);
            var result = await NativeCharacterOptionSelections.EvaluateBatchAsync(native,
                proposedInput, ids, group.Key, cancellationToken);
            foreach (var (candidate, outcome) in result)
                outcomes.Add((candidate, group.Key), outcome);
        }
        var provenance = new RulesCoreCharacterMechanicProvenanceView([], [], []);
        return slots.Select(slot =>
        {
            var selected = saved.GetValueOrDefault(slot.Key);
            var options = candidates[slot.Group].Select(option =>
            {
                if (!outcomes.TryGetValue((option.Value, selected), out var outcome))
                    return option;
                return option with { EligibilityStatus = outcome.Status, EligibilityRequirements = outcome.Requirements };
            }).ToArray();
            return new RulesCoreCharacterChoiceView(slot.Key, classId, slot.Label, slot.Kind,
                selected is null ? "required" :
                    options.Any(option => option.Value == selected && option.EligibilityStatus == "eligible")
                        ? "resolved" : "invalid",
                options, selected, classId, provenance);
        }).ToArray();
    }

    private async Task<RulesCoreCharacterChoiceView> LoadSubclassChoiceAsync(
        string classId, string slot, string? saved, string rulesetId, string fingerprint,
        JsonElement proposedInput, CancellationToken cancellationToken)
    {
        var options = new List<RulesCoreCharacterChoiceOptionView>();
        // Read bounded native pages; do not infer parentage from names or IDs.
        for (var offset = 0; offset < 5000; offset += 100)
        {
            var page = await native.SearchNativeOptionsAsync(fingerprint, "subclass", null, 100, offset, cancellationToken);
            if (Text(page, "rulesetId") != rulesetId || Text(page, "fingerprint") != fingerprint ||
                page["options"] is not JsonArray entries)
                throw new RulesCoreGatewayException("Native subclass catalog did not match the snapshot.");
            options.AddRange(entries.Where(e => Text(e, "kind") == "subclass" &&
                Text(e, "parentClass") == classId && Text(e, "id") is { Length: > 0 } &&
                Text(e, "name") is { Length: > 0 }).Select(e =>
                    new RulesCoreCharacterChoiceOptionView(Text(e, "id")!, Text(e, "name")!, Text(e, "id"))));
            if (entries.Count < 100) break;
        }
        var eligible = await NativeCharacterOptionSelections.EvaluateBatchAsync(native, proposedInput,
            options.Select(o => o.Value), saved, cancellationToken);
        var annotated = options.Select(o => o with
        {
            EligibilityStatus = eligible[o.Value].Status,
            EligibilityRequirements = eligible[o.Value].Requirements
        }).ToArray();
        return new(slot, classId, "Subclass", "subclass",
            saved is null ? "required" : annotated.Any(o => o.Value == saved && o.EligibilityStatus == "eligible")
                ? "resolved" : "invalid",
            annotated, saved, classId, new RulesCoreCharacterMechanicProvenanceView([], [], []));
    }

    private async Task<IReadOnlyList<RulesCoreCharacterChoiceView>> LoadWarlockChoicesAsync(
        CharacterStateView? state, string rulesetId, string fingerprint,
        IReadOnlyList<string> required, JsonElement proposedInput, CancellationToken cancellationToken)
    {
        const string prefix = "native-option.class.warlock.";
        var saved = (state?.RulesInputs ?? [])
            .Where(input => input.Kind == CharacterRulesInputKinds.Choice &&
                input.Key.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(input => input.Key, input => input.TextValue, StringComparer.Ordinal);
        var slots = new List<(string Kind, string Key, string Label)>();
        if (required.Contains("advancement.class.warlock.patron", StringComparer.Ordinal) ||
            saved.ContainsKey(prefix + "patron"))
            slots.Add(("patron", prefix + "patron", "Patron"));
        if (required.Contains("advancement.class.warlock.pact", StringComparer.Ordinal) ||
            saved.ContainsKey(prefix + "pact"))
            slots.Add(("pact", prefix + "pact", "Pact"));

        const string invocationRequirement = "advancement.class.warlock.invocations:";
        var missing = 0;
        foreach (var key in required.Where(key =>
                     key.StartsWith(invocationRequirement, StringComparison.Ordinal)))
        {
            if (!int.TryParse(key[invocationRequirement.Length..], out var count) ||
                count is < 0 or > 32)
                throw new RulesCoreGatewayException("Invalid native Invocation requirement.");
            missing = Math.Max(missing, count);
        }
        var used = saved.Keys.Where(key =>
            key.StartsWith(prefix + "invocation.", StringComparison.Ordinal)).ToArray();
        foreach (var key in used.OrderBy(key => key, StringComparer.Ordinal))
            slots.Add(("invocation", key, "Invocation"));
        for (var number = 1; missing > 0 && number <= 64; number++)
        {
            var key = prefix + "invocation." + number;
            if (saved.ContainsKey(key)) continue;
            slots.Add(("invocation", key, "Invocation " + number));
            missing--;
        }
        if (slots.Count == 0) return [];

        var searches = slots.Select(slot => slot.Kind)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(kind => kind,
                kind => native.SearchNativeOptionsAsync(
                    fingerprint, kind, null, 100, 0, cancellationToken),
                StringComparer.Ordinal);
        await Task.WhenAll(searches.Values);
        var options = new Dictionary<string, IReadOnlyList<RulesCoreCharacterChoiceOptionView>>(
            StringComparer.Ordinal);
        foreach (var (kind, resultTask) in searches)
        {
            var result = await resultTask;
            if (Text(result, "rulesetId") != rulesetId ||
                Text(result, "fingerprint") != fingerprint ||
                result["options"] is not JsonArray entries)
                throw new RulesCoreGatewayException("Native option catalog did not match the snapshot.");
            options[kind] = entries
                .Where(e => Text(e, "kind") == kind &&
                    !string.IsNullOrWhiteSpace(Text(e, "id")) &&
                    !string.IsNullOrWhiteSpace(Text(e, "name")))
                .Select(e => new RulesCoreCharacterChoiceOptionView(
                    Text(e, "id")!, Text(e, "name")!, Text(e, "id")))
                .ToArray();
        }
        var unverifiedProvenance = new RulesCoreCharacterMechanicProvenanceView([], [], []);
        // Empty slots share the same prospective state. Cache within this exact
        // preview, never across character changes or ruleset revisions.
        var eligibility = new Dictionary<(string Candidate, string? Replaced), NativeCharacterOptionSelections.Eligibility>();
        // Empty slots use the same proposed state, including Patron, Pact and
        // Invocations. An occupied slot uses the same state minus its own
        // selection. Group by that exclusion and ask Core in bounded batches.
        // This preserves the exact candidate prerequisites without a network
        // round trip (and Server-Timing entry) for every displayed option.
        foreach (var group in slots.GroupBy(slot => saved.GetValueOrDefault(slot.Key)))
        {
            var candidateIds = group.SelectMany(slot => options[slot.Kind])
                .Select(option => option.Value).Distinct(StringComparer.Ordinal);
            var outcomes = await NativeCharacterOptionSelections.EvaluateBatchAsync(native,
                proposedInput, candidateIds, group.Key, cancellationToken);
            foreach (var (candidate, outcome) in outcomes)
                eligibility.Add((candidate, group.Key), outcome);
        }
        var choices = new List<RulesCoreCharacterChoiceView>();
        foreach (var slot in slots)
        {
            var selected = saved.GetValueOrDefault(slot.Key);
            var annotated = new List<RulesCoreCharacterChoiceOptionView>();
            foreach (var option in options[slot.Kind])
            {
                var result = eligibility[(option.Value, selected)];
                annotated.Add(option with { EligibilityStatus = result.Status,
                    EligibilityRequirements = result.Requirements });
            }
            var chosen = annotated.FirstOrDefault(option => option.Value == selected);
            choices.Add(new(slot.Key, "class.warlock", slot.Label, slot.Kind,
                selected is null ? "required" : chosen?.EligibilityStatus == "eligible" ? "resolved" : "invalid",
                annotated, selected, "class.warlock", unverifiedProvenance));
        }
        return choices;
    }

    private static bool IsWellFormedOptionSlot(string key, string? value) =>
        key.StartsWith("native-asi.", StringComparison.Ordinal)
            ? IsSupportedOptionSlot(key, value)
            : key.StartsWith("native-option.class.", StringComparison.Ordinal) && key.Length <= 160 &&
                key.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-' or '_');

    private static bool IsSupportedOptionSlot(string key, string? value)
    {
        if (key.StartsWith("native-asi.", StringComparison.Ordinal))
        {
            var parts = key["native-asi.".Length..].Split(':');
            return parts.Length == 2 && Guid.TryParseExact(parts[0], "D", out _) &&
                int.TryParse(parts[1], out var level) && level is >= 1 and <= 1000 &&
                !string.IsNullOrWhiteSpace(value) && value.Length <= 80;
        }
        if (key.StartsWith("native-option.class.", StringComparison.Ordinal) &&
            key.EndsWith(".subclass", StringComparison.Ordinal) && key.Length <= 160)
            return value?.StartsWith("subclass.", StringComparison.Ordinal) == true;
        const string prefix = "native-option.class.warlock.";
        if (!key.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var slot = key[prefix.Length..];
        if (slot is "patron" or "pact")
            return value?.StartsWith(slot + ".", StringComparison.Ordinal) == true;
        return value?.StartsWith("invocation.", StringComparison.Ordinal) == true &&
            slot.StartsWith("invocation.", StringComparison.Ordinal) &&
            int.TryParse(slot["invocation.".Length..], out var number) &&
            number is >= 1 and <= 64 && slot == "invocation." + number;
    }

    private static string? Text(JsonNode? value, string key)
    {
        try { return value?[key]?.GetValue<string>(); }
        catch (InvalidOperationException) { return null; }
    }
    private static int? ReadInt(JsonNode? value, string key)
    {
        try { return value?[key]?.GetValue<int>(); }
        catch (InvalidOperationException) { return null; }
    }

    private static CharacterAdvancementAccessStatus? MapBuildAccess(CharacterBuildAccessStatus status) =>
        status switch
        {
            CharacterBuildAccessStatus.Ready => null,
            CharacterBuildAccessStatus.NotFoundOrNotOwned => CharacterAdvancementAccessStatus.NotFoundOrNotOwned,
            CharacterBuildAccessStatus.ProjectionUnavailable => CharacterAdvancementAccessStatus.ProjectionUnavailable,
            CharacterBuildAccessStatus.Unauthenticated => CharacterAdvancementAccessStatus.Unauthenticated,
            CharacterBuildAccessStatus.SheetNotInitialized => CharacterAdvancementAccessStatus.SheetNotInitialized,
            CharacterBuildAccessStatus.ArchivedReadOnly => CharacterAdvancementAccessStatus.ArchivedReadOnly,
            _ => CharacterAdvancementAccessStatus.ProjectionUnavailable
        };
    private static CharacterAdvancementAccessStatus? MapStateAccess(CharacterStateAccessStatus status) =>
        status switch
        {
            CharacterStateAccessStatus.Ready => null,
            CharacterStateAccessStatus.NotFoundOrNotOwned => CharacterAdvancementAccessStatus.NotFoundOrNotOwned,
            CharacterStateAccessStatus.ProjectionUnavailable => CharacterAdvancementAccessStatus.ProjectionUnavailable,
            CharacterStateAccessStatus.Unauthenticated => CharacterAdvancementAccessStatus.Unauthenticated,
            CharacterStateAccessStatus.SheetNotInitialized => CharacterAdvancementAccessStatus.SheetNotInitialized,
            CharacterStateAccessStatus.ArchivedReadOnly => CharacterAdvancementAccessStatus.ArchivedReadOnly,
            _ => CharacterAdvancementAccessStatus.ProjectionUnavailable
        };
}
