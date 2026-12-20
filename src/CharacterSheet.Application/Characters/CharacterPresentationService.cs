using System.Text.Json;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Site;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Projects Character-owned development state through the current native Rules Core.
/// The retired concept-resolution and character-mechanics API is not a fallback.
/// </summary>
public sealed class CharacterPresentationService(
    CharacterBuildService buildService,
    CharacterStateService stateService,
    CharacterOriginStateService origins,
    CharacterOriginParentNativeReviewService nativeOriginReviews,
    INativeRulesCoreGateway nativeRulesCoreGateway,
    ICharacterMutationRevisionReader? mutationRevisions = null,
    CharacterLifeExperienceDraftService? lifeExperiences = null,
    INativeClassDecisionAuthority? classDecisionAuthority = null,
    ISiteCharacterAccessGateway? siteAccess = null,
    ICharacterBuildStore? savedBuilds = null,
    ICharacterStateStore? savedStates = null,
    ICharacterAuthorizedOriginStore? savedOrigins = null)
{
    public async Task<CharacterPresentationResult> GetAsync(
        Guid characterId,
        CancellationToken cancellationToken = default,
        string? taskTrainingKey = null,
        string? taskAbility = null,
        NativeBoundResourceAction? resourceAction = null)
    {
        var buildResult = await buildService.GetAsync(characterId, cancellationToken);
        if (buildResult.Status != CharacterBuildAccessStatus.Ready || buildResult.View is null)
            return new CharacterPresentationResult(MapStatus(buildResult.Status));

        var build = buildResult.View;
        var diagnostics = new List<string>();
        CharacterStateView? state = null;
        var stateResult = await stateService.GetAsync(characterId, cancellationToken);
        // Routine state may be unavailable while owned advancement history is
        // still readable; keep that distinction in the presentation result.
        if (stateResult.Status == CharacterStateAccessStatus.Ready)
            state = stateResult.View;
        else
            diagnostics.Add($"character-state:{stateResult.Status}");

        // The native character kernel does not yet accept or execute a
        // verified Origin profile. Read it through Site-authorized state,
        // rather than trusting legacy Species selections or a browser draft.
        // If Origin state is unavailable, fail closed instead of claiming
        // a mechanically complete character.
        var origin = await origins.GetAsync(characterId, cancellationToken);
        if (origin.Status != CharacterOriginReadStatus.Ready)
        {
            diagnostics.Add($"character-origin:{origin.Status}");
            return new CharacterPresentationResult(
                CharacterPresentationAccessStatus.Ready,
                new CharacterPresentationView(
                    ProjectAdvancement(build, null), null,
                    MechanicsStatus: "unavailable",
                    MechanicsMessage: "Authorized Origin state is unavailable; effective character mechanics cannot be verified."),
                diagnostics);
        }

        // A committed Origin can produce a few current native intrinsics,
        // but only after the server has re-evaluated the *immutable* draft,
        // matched the whole native profile, and verified its event revision.
        // No client-submitted profile or preview is used as an input here.
        VerifiedOriginProjectionContext? verifiedOrigin = null;
        IReadOnlyList<CharacterFeaturePresentationView>? establishedOriginFeatures = null;
        string? establishedOriginFingerprint = null;
        var establishedFromSavedConstruction = false;
        if (origin.SavedState is { } saved)
        {
            // DM-adjudicated mixed Origins cannot be revalidated as if they
            // were direct first-party constructions. The Core-authored scalar
            // projection was verified against the committed source occurrence
            // before the atomic commit. Use it only while the same native
            // snapshot is still active, and verify its grants again on read.
            if (saved.ConstructionEvidenceJson is { } constructionEvidence)
            {
                // An initial custom Origin was already evaluated by Core and
                // committed by the authorized Sheet service. Use its native
                // projection at the matching catalog, without another certificate.
                // Construct operating values are intentionally not inferred here.
                try
                {
                    using var evidence = JsonDocument.Parse(constructionEvidence);
                    var root = evidence.RootElement;
                    using var stored = JsonDocument.Parse(saved.ProfileJson);
                    if (EstablishedOriginFeatureReader.TryGetCommittedConstructionProfile(
                            root, stored.RootElement, saved.Revision, out var profile, out var methodId))
                    {
                        // These are the character's persisted established traits,
                        // not a calculation using the active catalog. A catalog
                        // update must not erase their configured descriptions.
                        establishedOriginFeatures = EstablishedOriginFeatureReader.ReadCommittedConstruction(
                            root, stored.RootElement, saved.Revision);
                        establishedFromSavedConstruction = true;

                        // Numerical coverage is a separate contract; do not
                        // treat historical cached calculations as current rules.
                        if (root.TryGetProperty("proposal", out var proposal))
                        {
                            if (methodId == "biological")
                                verifiedOrigin = await ReevaluateCommittedBiologicalAsync(
                                    nativeRulesCoreGateway, characterId, saved.RulesetId, saved.Revision,
                                    saved.ProfileJson, proposal, cancellationToken,
                                    root.TryGetProperty("replayProposal", out var frozen) ? frozen : null,
                                    root.TryGetProperty("directDonorRecipes", out var recipes) ? recipes : null);
                            else if (methodId == "construct-assembly")
                            {
                                verifiedOrigin = await ReevaluateCommittedConstructAsync(
                                    nativeRulesCoreGateway, saved.RulesetId, saved.Revision,
                                    saved.ProfileJson, proposal, cancellationToken);
                                if (verifiedOrigin is not null)
                                    diagnostics.Add("construct:operating-movement-unresolved");
                            }
                            if (verifiedOrigin is null)
                                diagnostics.Add("origin-native-intrinsics:custom-reconstruction-mismatch-or-unresolved");
                        }
                    }
                    if (verifiedOrigin is null)
                        diagnostics.Add("origin-native-intrinsics:custom-projection-unresolved");
                }
                catch (Exception error) when (error is JsonException or RulesCoreGatewayException or
                    InvalidOperationException or FormatException)
                {
                    diagnostics.Add("origin-native-intrinsics:custom-projection-unavailable");
                }
            }
            else if (saved.EvaluatedProjectionJson is not null)
            {
                try
                {
                    var active = await nativeRulesCoreGateway.GetNativeRulesetAsync(
                        cancellationToken);
                    verifiedOrigin = VerifiedCommittedMixedOriginReader.Read(
                        saved, origin.CompletedEvents, active);
                    if (verifiedOrigin is null)
                        diagnostics.Add("origin-native-intrinsics:unverified-mixed-projection");
                    else
                    {
                        using var stored = JsonDocument.Parse(saved.ProfileJson);
                        using var mixedProjectionDocument = JsonDocument.Parse(saved.EvaluatedProjectionJson);
                        var traitPresentation = mixedProjectionDocument.RootElement.TryGetProperty("traitPresentation", out var traitView) &&
                            traitView.ValueKind == JsonValueKind.Object ? traitView : (JsonElement?)null;
                        establishedOriginFeatures = EstablishedOriginFeatureReader.Read(stored.RootElement, traitPresentation);
                        establishedOriginFingerprint = verifiedOrigin.Fingerprint;
                    }
                }
                catch (Exception error) when (error is JsonException or
                    RulesCoreGatewayException or InvalidOperationException or
                    FormatException)
                {
                    diagnostics.Add("origin-native-intrinsics:projection-unavailable");
                }
            }
            else
            {
                // Legacy direct first-party path still requires its independent
                // live proposal/complete-profile and event cross-check.
                var reviewed = await nativeOriginReviews.ReviewOwnPresentationAsync(
                    characterId, cancellationToken);
                if (reviewed.Status == CharacterOriginParentNativeReviewStatus.Ready &&
                    reviewed.Review?.StoredRevision == saved.Revision &&
                    reviewed.Review.RulesetId == saved.RulesetId)
                {
                    if (reviewed.VerifiedInitialProfile is { } established)
                    {
                        establishedOriginFeatures = EstablishedOriginFeatureReader.Read(established, reviewed.EvaluatedTraitPresentation);
                        establishedOriginFingerprint = reviewed.Review.LatestNativeFingerprint;
                    }
                    var scalars = VerifiedOriginIntrinsicReader.Read(
                        reviewed.EvaluatedIntrinsics, saved.ProfileJson);
                    if (scalars is not null)
                    {
                        // Sense evidence is an independent exact-grant check on
                        // the same authenticated native profile reevaluation.
                        // If the supported trait is absent, no sense is invented.
                        var lowLight = VerifiedOriginVisionReader.Read(
                            reviewed.EvaluatedVision, saved.ProfileJson);
                        var hpContribution = VerifiedOriginHitPointContribution.Read(reviewed.EvaluatedHitPointContribution);
                        var numericCoverage = VerifiedOriginHitPointContribution.CheckCoverage(
                            VerifiedOriginNumericCoverage.Read(reviewed.EvaluatedPrimaryProjectionCoverage),
                            reviewed.EvaluatedHitPointContribution, hpContribution);
                        verifiedOrigin = new(reviewed.Review.RulesetId,
                            reviewed.Review.LatestNativeFingerprint, scalars, lowLight,
                            saved.Revision, numericCoverage,
                            VerifiedOriginSkillProficiency.Read(reviewed.EvaluatedSkillProficiencies),
                            VerifiedOriginSkillModifier.Read(reviewed.EvaluatedPassiveEntitlements), hpContribution,
                            VerifiedOriginTremorsenseReader.Read(reviewed.EvaluatedTremorsense, saved.ProfileJson),
                            VerifiedOriginDarkvisionReader.Read(reviewed.EvaluatedDarkvision, saved.ProfileJson));
                    }
                }
                if (verifiedOrigin is null)
                    diagnostics.Add($"origin-native-intrinsics:{reviewed.Status}");
            }
        }

        System.Text.Json.Nodes.JsonObject? savedLifeTraining = null;
        if (lifeExperiences is not null && build.MutationRevision is long sourceRevision &&
            state?.MutationRevision == sourceRevision)
        {
            try
            {
                savedLifeTraining = await lifeExperiences.ReadSavedTrainingAsync(characterId, sourceRevision,
                    origin.SavedState?.Revision ?? 0, cancellationToken);
            }
            catch (Exception error) when (error is RulesCoreGatewayException or JsonException or
                InvalidOperationException or FormatException)
            {
                diagnostics.Add("life-experiences:source-training-unavailable");
            }
        }

        NativeCharacterPresentationBridge.Outcome projection;
        try
        {
            NativeSavedTrainingSnapshot? savedTrainingSources = null;
            if (verifiedOrigin is not null && origin.SavedState is { } sourceOrigin &&
                build is { ReadOnly: false, MutationRevision: long trainingRevision } &&
                state is { ReadOnly: false } && state.MutationRevision == trainingRevision &&
                savedLifeTraining is not null && siteAccess is not null && savedBuilds is not null &&
                savedStates is not null && savedOrigins is not null)
                savedTrainingSources = await NativeVerifiedTrainingReader.LoadSavedSourcesAsync(characterId,
                    trainingRevision, sourceOrigin.Revision, siteAccess, savedBuilds, savedStates, savedOrigins,
                    cancellationToken);
            projection = await NativeCharacterPresentationBridge.ProjectAsync(
                nativeRulesCoreGateway, build, state, cancellationToken,
                hasCommittedOrigin: origin.SavedState is not null,
                originProjection: verifiedOrigin,
                committedOriginRevision: origin.SavedState?.Revision,
                routineStateUnavailable: state is null,
                savedLifeTraining: savedLifeTraining,
                taskTrainingKey: taskTrainingKey, taskAbility: taskAbility,
                classDecisionAuthority: classDecisionAuthority, resourceAction: resourceAction,
                savedTrainingSources: savedTrainingSources);
            diagnostics.AddRange(projection.Diagnostics ?? []);
        }
        catch (Exception exception) when (exception is RulesCoreGatewayException
            or JsonException or InvalidOperationException or FormatException)
        {
            var failure = exception switch
            {
                RulesCoreGatewayException { StatusCode: 409 or 412 } => "ruleset-fingerprint-mismatch",
                RulesCoreGatewayException { StatusCode: 401 or 403 } => "unverified-authority",
                RulesCoreGatewayException { StatusCode: 404 } => "missing-native-content",
                RulesCoreGatewayException { StatusCode: 422 } => "unsupported-mechanics",
                RulesCoreGatewayException { InnerException: HttpRequestException or TaskCanceledException } => "transport-failure",
                RulesCoreGatewayException { StatusCode: >= 500 } => "transport-failure",
                _ => "invalid-native-response"
            };
            diagnostics.Add("native-rules-projection:" + failure);
            projection = new NativeCharacterPresentationBridge.Outcome(
                "unavailable", null,
                "Native Rules Core is unavailable or returned an invalid response.");
        }

        // Only the verified native total level unlocks level-gated Origin effects.
        // Recheck the exact committed source and catalog at that level.
        if (projection.Mechanics is { } mechanics &&
            projection.VerifiedTotalLevel is > 0 and <= 1000 &&
            projection.NativeFingerprint is { } fingerprint &&
            origin.SavedState is { EvaluatedProjectionJson: null, ConstructionEvidenceJson: null } committed &&
            verifiedOrigin is not null)
        {
            var reviewedAtLevel = await nativeOriginReviews.ReviewOwnPresentationAsync(
                characterId, cancellationToken, projection.VerifiedTotalLevel);
            if (reviewedAtLevel.Status == CharacterOriginParentNativeReviewStatus.Ready &&
                reviewedAtLevel.Review is { } witness &&
                witness.StoredRevision == committed.Revision &&
                witness.RulesetId == committed.RulesetId &&
                witness.LatestNativeFingerprint == fingerprint)
            {
                var innate = NativeInnateSpellPresentation.Read(
                    reviewedAtLevel.EvaluatedInnateSpells, projection.VerifiedTotalLevel.Value);
                if (innate.Count > 0)
                {
                    innate = await NativeInnateSpellPresentation.ResolveReferencesAsync(
                        innate, witness.RulesetId, fingerprint,
                        (id, ct) => nativeRulesCoreGateway.SearchNativeOptionsAsync(
                            fingerprint, "spell", id, 100, 0, ct), cancellationToken);
                    mechanics = mechanics with
                    {
                        SpellcastingProfiles = (mechanics.SpellcastingProfiles ?? [])
                            .Concat(innate).ToArray()
                    };
                }

                var leveledDarkvision = VerifiedOriginDarkvisionReader.Read(
                    reviewedAtLevel.EvaluatedDarkvision, committed.ProfileJson, projection.VerifiedTotalLevel);
                if (leveledDarkvision is not null && leveledDarkvision != verifiedOrigin.Darkvision)
                    mechanics = mechanics with
                    {
                        Senses = (mechanics.Senses ?? []).Where(sense => sense.Key != "sense.darkvision")
                            .Append(leveledDarkvision.ToSense()).ToArray()
                    };
                projection = projection with { Mechanics = mechanics };
            }
            else diagnostics.Add("origin-innate-spells:source-unverified");
        }

        // Persisted custom descriptions are not live numeric effects. Other
        // reviewed descriptions still belong to their exact reviewed snapshot.
        if (establishedOriginFeatures is { Count: > 0 } &&
            (establishedFromSavedConstruction || projection.NativeFingerprint is null ||
                projection.NativeFingerprint == establishedOriginFingerprint))
        {
            var mechanicsWithFeatures = projection.Mechanics ?? new CharacterMechanicsPresentationView();
            projection = projection with { Mechanics = mechanicsWithFeatures with
            {
                Features = (mechanicsWithFeatures.Features ?? []).Concat(establishedOriginFeatures).ToArray()
            }};
        }

        // Build/state reads and native calls are not a database transaction.
        // Refuse to publish mixed snapshots when the aggregate or its separately
        // committed Origin changed during evaluation. Do not cache a stale total.
        if (mutationRevisions is not null && build.MutationRevision is long revision)
        {
            var latestRevision = await mutationRevisions.GetRevisionAsync(characterId, cancellationToken);
            var latestOrigin = await origins.GetAsync(characterId, cancellationToken);
            if (latestRevision != revision || state is not null && state.MutationRevision != revision ||
                latestOrigin.Status != CharacterOriginReadStatus.Ready ||
                latestOrigin.SavedState?.Revision != origin.SavedState?.Revision ||
                latestOrigin.SavedState?.ProfileJson != origin.SavedState?.ProfileJson ||
                latestOrigin.SavedState?.Fingerprint != origin.SavedState?.Fingerprint)
            {
                diagnostics.Add("unverified-authority:character-snapshot-changed");
                projection = new("unavailable", null, "Character state changed during calculation. Reload the character to recalculate.");
            }
        }

        // Advancement occurrences remain present even when native mechanics
        // are unavailable; only their optional resolved class names are lost.
        var advancement = ProjectAdvancement(build, projection.NativeClassNames);
        return new CharacterPresentationResult(
            CharacterPresentationAccessStatus.Ready,
            new CharacterPresentationView(
                advancement,
                projection.Mechanics,
                MechanicsStatus: projection.Status,
                MechanicsMessage: projection.Message),
            diagnostics,
            mutationRevisions is not null && build.MutationRevision is long restRevision &&
                state?.MutationRevision == restRevision && projection.RestProjection is { } restProjection &&
                projection.NativeFingerprint is { } restFingerprint
                ? new(characterId, restRevision, origin.SavedState?.Revision ?? 0,
                    restFingerprint, restProjection)
                : null,
            mutationRevisions is not null ? projection.DecisionPrimary : null,
            mutationRevisions is not null ? projection.ResourceChange : null);
    }

    /// <summary>Compose the same ordinary source inputs against an authorized
    /// but not yet committed starting Origin. Only the establishment verifier
    /// supplies this detached plan; it is not used for ordinary presentation.
    /// The resulting evidence remains bound to the actual precommit revision 0.</summary>
    internal async Task<NativeClassDecisionPrimarySnapshot?> PrepareInitialDecisionPrimaryAsync(
        Guid characterId, CharacterEstablishmentRequest request,
        VerifiedOriginPersistenceCommand command, VerifiedOriginProjectionContext planned,
        CancellationToken token)
    {
        if (command.CharacterId != characterId || command.ExpectedOriginRevision != 0 ||
            command.ExpectedCharacterRevision != request.ExpectedCharacterRevision ||
            command.ExpectedDraftRevision != request.ExpectedDraftRevision ||
            command.Fingerprint != request.Fingerprint || command.RulesetId != request.RulesetId ||
            planned.CommittedRevision != 1 || planned.Fingerprint != request.Fingerprint ||
            planned.RulesetId != request.RulesetId || planned.SkillProficiencies is null ||
            mutationRevisions is null) return null;
        var build = await buildService.GetAsync(characterId, token);
        var state = await stateService.GetAsync(characterId, token);
        if (build.View is not { ReadOnly: false } b || state.View is not { ReadOnly: false } s ||
            b.MutationRevision != request.ExpectedCharacterRevision || s.MutationRevision != b.MutationRevision)
            return null;
        var life = lifeExperiences is null ? null : await lifeExperiences.ReadSavedTrainingAsync(
            characterId, request.ExpectedCharacterRevision, 0, token);
        var projection = await NativeCharacterPresentationBridge.ProjectAsync(nativeRulesCoreGateway,
            b, s, token, hasCommittedOrigin: true, originProjection: planned,
            committedOriginRevision: 1, savedLifeTraining: life);
        if (projection.DecisionPrimary is not { TrainingSourcesComplete: true } primary ||
            primary.Fingerprint != request.Fingerprint || primary.RulesetId != request.RulesetId ||
            await mutationRevisions.GetRevisionAsync(characterId, token) != request.ExpectedCharacterRevision ||
            (await origins.GetAsync(characterId, token)).SavedState is not null) return null;
        return primary with { OriginRevision = 0 };
    }

    // A native-only Biological construction does not require a new creation
    // proof. The stored proposal is immutable and the complete reconstructed
    // profile must match the established profile, including configured grants.
    public static async Task<VerifiedOriginProjectionContext?> ReevaluateCommittedBiologicalAsync(
        INativeRulesCoreGateway gateway, Guid characterId, string rulesetId,
        long revision, string profileJson, JsonElement proposal, CancellationToken cancellationToken,
        JsonElement? replayProposal = null, JsonElement? directDonorRecipes = null)
    {
        var hasSavedParents = SameOwnerBiologicalDonorService.UsesSavedParents(proposal);
        if (hasSavedParents && (replayProposal is not { ValueKind: JsonValueKind.Object } ||
            directDonorRecipes is not { ValueKind: JsonValueKind.Array }))
            return null;
        var evaluationProposal = hasSavedParents ? replayProposal!.Value : proposal;
        var active = await gateway.GetNativeRulesetAsync(cancellationToken);
        if (active?["rulesetId"]?.GetValue<string>() != rulesetId ||
            active?["fingerprint"]?.GetValue<string>() is not { Length: > 0 } fingerprint)
            return null;
        var response = await gateway.PreviewVerifiedBiologicalOriginAsync(
            JsonSerializer.SerializeToElement(new { characterId, rulesetId, fingerprint,
                proposal = evaluationProposal, directDonorRecipes = hasSavedParents ? directDonorRecipes : null }),
            cancellationToken);
        using var document = JsonDocument.Parse(response.ToJsonString());
        using var stored = JsonDocument.Parse(profileJson);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("contractVersion", out var version) || version.GetInt32() != 1 ||
            !root.TryGetProperty("rulesetId", out var ruleset) || ruleset.GetString() != rulesetId ||
            !root.TryGetProperty("fingerprint", out var evaluatedFingerprint) || evaluatedFingerprint.GetString() != fingerprint ||
            !root.TryGetProperty("characterId", out var owner) || !owner.TryGetGuid(out var id) || id != characterId ||
            !root.TryGetProperty("previewOnly", out var preview) || preview.ValueKind != JsonValueKind.True ||
            !root.TryGetProperty("committed", out var committed) || committed.ValueKind != JsonValueKind.False ||
            !SameOwnerBiologicalDonorService.MatchesParentRevisions(root, evaluationProposal) ||
            !root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object ||
            !result.TryGetProperty("profile", out var profile) || !JsonElement.DeepEquals(profile, stored.RootElement) ||
            !root.TryGetProperty("intrinsics", out var intrinsics) ||
            VerifiedOriginIntrinsicReader.Read(intrinsics, profileJson) is not { } scalars)
            return null;
        JsonElement? rawHp = root.TryGetProperty("originHitPointContribution", out var hp) ? hp : null;
        var hitPointContribution = VerifiedOriginHitPointContribution.Read(rawHp);
        var numericCoverage = VerifiedOriginHitPointContribution.CheckCoverage(
            VerifiedOriginNumericCoverage.Read(root.TryGetProperty("primaryProjectionCoverage", out var coverage) ? coverage : null),
            rawHp, hitPointContribution);
        return new(rulesetId, fingerprint, scalars,
            VerifiedOriginVisionReader.Read(root.TryGetProperty("vision", out var vision) ? vision : null, profileJson),
            revision, numericCoverage,
            VerifiedOriginSkillProficiency.Read(
                root.TryGetProperty("skillProficiencies", out var skills) ? skills : null),
            VerifiedOriginSkillModifier.Read(
                root.TryGetProperty("passiveEntitlements", out var passives) ? passives : null),
            hitPointContribution,
            VerifiedOriginTremorsenseReader.Read(root.TryGetProperty("tremorsense", out var tremor) ? tremor : null, profileJson));
    }

    /// <summary>
    /// Reconstruct the saved installation without claiming that rated
    /// movement or other operational functions are currently available.
    /// </summary>
    public static async Task<VerifiedOriginProjectionContext?> ReevaluateCommittedConstructAsync(
        INativeRulesCoreGateway gateway, string rulesetId, long revision,
        string profileJson, JsonElement proposal, CancellationToken cancellationToken)
    {
        if (revision != 1 || proposal.ValueKind != JsonValueKind.Object ||
            !proposal.TryGetProperty("constructAssembly", out var assembly) ||
            !CharacterOriginDraftService.IsInitialConstruct(proposal, assembly))
            return null;
        var active = await gateway.GetNativeRulesetAsync(cancellationToken);
        if (active?["rulesetId"]?.GetValue<string>() != rulesetId ||
            active?["fingerprint"]?.GetValue<string>() is not { Length: > 0 } fingerprint)
            return null;
        var nativeProposal = System.Text.Json.Nodes.JsonNode.Parse(proposal.GetRawText())!.AsObject();
        nativeProposal.Remove("constructAssembly");
        nativeProposal["intent"] = 2;
        var response = await gateway.PreviewNativeConstructAsync(
            JsonSerializer.SerializeToElement(new { rulesetId, fingerprint, proposal = nativeProposal, assembly }),
            cancellationToken);
        using var document = JsonDocument.Parse(response.ToJsonString());
        using var stored = JsonDocument.Parse(profileJson);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("contractVersion", out var version) || version.GetInt32() != 1 ||
            !root.TryGetProperty("rulesetId", out var ruleset) || ruleset.GetString() != rulesetId ||
            !root.TryGetProperty("fingerprint", out var evaluatedFingerprint) || evaluatedFingerprint.GetString() != fingerprint ||
            !root.TryGetProperty("previewOnly", out var preview) || preview.ValueKind != JsonValueKind.True ||
            !root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object ||
            !result.TryGetProperty("isMechanicallyAuthorized", out var authorized) || authorized.ValueKind != JsonValueKind.True ||
            !result.TryGetProperty("origin", out var origin) || origin.ValueKind != JsonValueKind.Object ||
            !origin.TryGetProperty("profile", out var profile) || !JsonElement.DeepEquals(profile, stored.RootElement) ||
            !root.TryGetProperty("intrinsics", out var intrinsics) ||
            VerifiedOriginIntrinsicReader.Read(intrinsics, profileJson, constructStaticOnly: true) is not { } scalars)
            return null;
        return new(rulesetId, fingerprint, scalars, CommittedRevision: revision,
            NumericCoverage: VerifiedOriginNumericCoverage.Read(
                root.TryGetProperty("primaryProjectionCoverage", out var coverage) ? coverage : null));
    }

    private static CharacterAdvancementPresentationView ProjectAdvancement(
        CharacterBuildView build, IReadOnlyDictionary<string, string>? classNames)
    {
        var byId = build.ProgressionEntries.ToDictionary(entry => entry.Id);
        var occurrences = build.ProgressionEntries.Select(entry =>
        {
            int? level = entry.Kind switch
            {
                CharacterBuildAdvancementKinds.Class or CharacterBuildAdvancementKinds.PrestigeClass => entry.Level,
                CharacterBuildAdvancementKinds.Subclass
                    when entry.ParentAdvancementEntryId is Guid parentId
                        && byId.TryGetValue(parentId, out var parent) => parent.Level,
                _ => null
            };
            var label = classNames is not null &&
                classNames.TryGetValue(entry.RuleConceptKey, out var nativeName)
                ? nativeName : entry.RuleConceptKey;
            return new AdvancementOccurrencePresentationView(
                entry.Id,
                entry.RuleConceptKey,
                entry.Kind,
                label,
                Progression: level is > 0
                    ? new AdvancementProgressionPresentationView(
                        entry.Kind == CharacterBuildAdvancementKinds.Subclass ? "Parent Level" : "Level",
                        level.Value,
                        entry.Kind == CharacterBuildAdvancementKinds.Subclass
                            ? $"Parent Level {level.Value}" : $"Level {level.Value}")
                    : null,
                ParentOccurrenceId: entry.ParentAdvancementEntryId);
        }).ToArray();
        return new CharacterAdvancementPresentationView(occurrences);
    }

    private static CharacterPresentationAccessStatus MapStatus(CharacterBuildAccessStatus status) =>
        status switch
        {
            CharacterBuildAccessStatus.NotFoundOrNotOwned =>
                CharacterPresentationAccessStatus.NotFoundOrNotOwned,
            CharacterBuildAccessStatus.ProjectionUnavailable =>
                CharacterPresentationAccessStatus.ProjectionUnavailable,
            CharacterBuildAccessStatus.Unauthenticated =>
                CharacterPresentationAccessStatus.Unauthenticated,
            CharacterBuildAccessStatus.SheetNotInitialized =>
                CharacterPresentationAccessStatus.SheetNotInitialized,
            _ => CharacterPresentationAccessStatus.ProjectionUnavailable
        };
}
