using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Initial custom Origin establishment. The same detached plan can be consumed
/// by the whole-character transaction. No Class, Life Experiences, inventory,
/// or operating resource is granted here.
/// </summary>
public sealed class CustomOriginEstablishmentService(
    ISiteCharacterAccessGateway site, ICharacterBuildStore builds,
    ICharacterOriginDraftStore drafts, ICharacterAuthorizedOriginStore origins,
    INativeRulesCoreGateway core, TimeProvider clock, SameOwnerBiologicalDonorService? donors = null)
{
    public sealed record Result(CharacterEstablishmentStatus Status,
        long? OriginRevision = null, IReadOnlyList<string>? Issues = null);
    public sealed record Verification(CharacterEstablishmentStatus Status,
        VerifiedOriginPersistenceCommand? Command = null, IReadOnlyList<string>? Issues = null,
        [property: System.Text.Json.Serialization.JsonIgnore] VerifiedOriginProjectionContext? PlannedProjection = null);

    /// <summary>
    /// Establish the exact reviewed draft without requiring the browser to
    /// obtain a whole-character receipt or know the aggregate revision. The
    /// existing verification and transactional store still enforce CAS.
    /// </summary>
    public async Task<Result> EstablishDraftAsync(Guid id, Guid requestId,
        long expectedDraftRevision, string rulesetId, string fingerprint, CancellationToken ct = default)
    {
        var access = await site.GetAuthorizedCharacterAsync(id, ct);
        if (access.Status == SiteCharacterAccessStatus.Unauthenticated)
            return new(CharacterEstablishmentStatus.Unauthenticated);
        if (access.Status == SiteCharacterAccessStatus.NotFoundOrNotOwned)
            return new(CharacterEstablishmentStatus.NotFoundOrNotOwned);
        if (access.Status != SiteCharacterAccessStatus.Authorized || access.Character?.CharacterId != id)
            return new(CharacterEstablishmentStatus.ProjectionUnavailable);
        if (!access.Character.AllowsOrdinaryEditingByLifecycle)
            return new(CharacterEstablishmentStatus.ArchivedReadOnly);

        var root = await builds.GetAsync(id, ct);
        if (root is null) return new(CharacterEstablishmentStatus.SheetNotInitialized);
        var request = new CharacterEstablishmentRequest(requestId, root.MutationRevision,
            0, expectedDraftRevision, rulesetId, fingerprint);
        if (!CharacterEstablishmentService.Valid(request))
            return new(CharacterEstablishmentStatus.InvalidRequest);
        var saved = await origins.GetAsync(id, ct);
        if (saved is not null)
        {
            // Repeated activation of the same initial draft cannot issue
            // another grant, even if the client lost the original response.
            if (saved.Revision == 1 && saved.ConstructionEvidenceJson is not null &&
                saved.SourceDraftRevision == expectedDraftRevision &&
                saved.RulesetId == rulesetId && saved.Fingerprint == fingerprint)
                return new(CharacterEstablishmentStatus.AlreadyApplied, saved.Revision);
            return new(CharacterEstablishmentStatus.AlreadyEstablished, saved.Revision);
        }
        return await EstablishAsync(id, request, ct);
    }

    public async Task<Result> EstablishAsync(Guid id, CharacterEstablishmentRequest request,
        CancellationToken ct = default)
    {
        var verification = await VerifyAsync(id, request, ct);
        if (verification.Command is not { } command)
        {
            if (verification.Status == CharacterEstablishmentStatus.AlreadyEstablished)
                return await ReplayAsync(id, request, ct);
            return new(verification.Status, Issues: verification.Issues);
        }
        var committed = await origins.CommitVerifiedAsync(command, ct);
        if (committed.Status == AuthorizedOriginStoreStatus.Applied)
            return new(CharacterEstablishmentStatus.Applied, committed.Revision);
        if (committed.Status is AuthorizedOriginStoreStatus.DuplicateEvent or
            AuthorizedOriginStoreStatus.OriginRevisionConflict)
            return await ReplayAsync(id, request, ct);
        return new(CharacterEstablishmentStatus.Conflict, Issues: [committed.Status.ToString()]);
    }

    private async Task<Result> ReplayAsync(Guid id, CharacterEstablishmentRequest request,
        CancellationToken ct)
    {
        var saved = await origins.GetAsync(id, ct);
        if (saved?.ConstructionEvidenceJson is not { } json)
            return new(CharacterEstablishmentStatus.AlreadyEstablished, saved?.Revision);
        using var doc = JsonDocument.Parse(json);
        var prior = Property(doc.RootElement, "request")
            .Deserialize<CharacterEstablishmentRequest>();
        if (prior?.RequestId != request.RequestId)
            return new(CharacterEstablishmentStatus.AlreadyEstablished, saved.Revision);
        return prior == request
            ? new(CharacterEstablishmentStatus.AlreadyApplied, saved.Revision)
            : new(CharacterEstablishmentStatus.Conflict);
    }

    public async Task<Verification> VerifyAsync(Guid id, CharacterEstablishmentRequest request,
        CancellationToken ct = default)
    {
        Verification Block(string issue) => new(CharacterEstablishmentStatus.Blocked, Issues: [issue]);
        var access = await site.GetAuthorizedCharacterAsync(id, ct);
        if (access.Status == SiteCharacterAccessStatus.Unauthenticated)
            return new(CharacterEstablishmentStatus.Unauthenticated);
        if (access.Status == SiteCharacterAccessStatus.NotFoundOrNotOwned)
            return new(CharacterEstablishmentStatus.NotFoundOrNotOwned);
        if (access.Status != SiteCharacterAccessStatus.Authorized || access.Character?.CharacterId != id)
            return new(CharacterEstablishmentStatus.ProjectionUnavailable);
        if (!access.Character.AllowsOrdinaryEditingByLifecycle)
            return new(CharacterEstablishmentStatus.ArchivedReadOnly);
        if (!CharacterEstablishmentService.Valid(request) || request.ExpectedOriginRevision != 0)
            return new(CharacterEstablishmentStatus.InvalidRequest);
        var root = await builds.GetAsync(id, ct);
        if (root is null) return new(CharacterEstablishmentStatus.SheetNotInitialized);
        if (await origins.GetAsync(id, ct) is not null)
            return new(CharacterEstablishmentStatus.AlreadyEstablished);
        if (!root.CreationCandidate) return Block("creation-eligibility-unclassified");
        if (root.MutationRevision != request.ExpectedCharacterRevision)
            return new(CharacterEstablishmentStatus.Conflict);
        if (root.FoundationalSelections.Any(x => x.Category is
            CharacterFoundationalSelectionCategory.Species or CharacterFoundationalSelectionCategory.Subspecies
            or CharacterFoundationalSelectionCategory.RaceSpecies))
            return Block("legacy-origin-reconciliation-required");

        var draft = await drafts.GetAsync(id, ct);
        if (draft is null || draft.Revision != request.ExpectedDraftRevision ||
            draft.RulesetId != request.RulesetId || draft.Fingerprint != request.Fingerprint)
            return new(CharacterEstablishmentStatus.Conflict);
        using var saved = JsonDocument.Parse(draft.ProposalJson);
        var proposal = saved.RootElement;
        var proposalId = Text(proposal, "id");
        var method = Property(proposal, "method");
        var methodId = Text(method, "methodId");
        if (string.IsNullOrWhiteSpace(proposalId) || proposalId.Length > 200 ||
            Text(method, "ruleId") != "rule.creature-origination")
            return Block("unsupported-custom-origin");
        JsonNode response;
        SameOwnerBiologicalPlan? donorPlan = null;
        var construct = methodId == "construct-assembly";
        try
        {
            if (construct)
            {
                var assembly = Property(proposal, "constructAssembly");
                if (!CharacterOriginDraftService.IsInitialConstruct(proposal, assembly))
                    return Block("invalid-initial-assembly");
                var nativeProposal = JsonNode.Parse(draft.ProposalJson)!.AsObject();
                nativeProposal.Remove("constructAssembly");
                nativeProposal["intent"] = 2;
                // The native evaluator checks the authored initial allowance,
                // exact assembly, and all selected characteristic occurrences.
                response = await core.PreviewNativeConstructAsync(JsonSerializer.SerializeToElement(new
                {
                    rulesetId = draft.RulesetId, fingerprint = draft.Fingerprint,
                    proposal = nativeProposal, assembly
                }), ct);
            }
            else if (methodId == "biological")
            {
                var contributors = Property(proposal, "contributors");
                if (!EnumIs(Property(proposal, "intent"), "Mixed", 1) ||
                    contributors.ValueKind != JsonValueKind.Array)
                    return Block("invalid-biological-proposal");
                if (contributors.EnumerateArray().Any(c =>
                    !EnumIs(Property(Property(c, "source"), "kind"), "Native", 0)))
                {
                    if (donors is null || !SameOwnerBiologicalDonorService.UsesSavedParents(proposal) ||
                        (donorPlan = await donors.ResolveAsync(id, request.RulesetId,
                            request.Fingerprint, proposal, ct)) is null)
                        return Block("verified-parent-authority-required");
                }
                response = await core.PreviewVerifiedBiologicalOriginAsync(donorPlan?.Request(
                    id, request.RulesetId, request.Fingerprint) ?? JsonSerializer.SerializeToElement(new
                {
                    characterId = id, rulesetId = draft.RulesetId, fingerprint = draft.Fingerprint,
                    proposal
                }), ct);
            }
            else return Block("unsupported-custom-origin");
        }
        catch (RulesCoreGatewayException e)
        {
            return new(e.StatusCode == 409 ? CharacterEstablishmentStatus.Conflict :
                e.StatusCode is 400 or 422 ? CharacterEstablishmentStatus.Blocked :
                CharacterEstablishmentStatus.VerificationUnavailable,
                Issues: ["native-custom-origin-verification-rejected"]);
        }

        using var parsed = JsonDocument.Parse(response.ToJsonString());
        var envelope = parsed.RootElement;
        if (Text(envelope, "rulesetId") != request.RulesetId ||
            Text(envelope, "fingerprint") != request.Fingerprint ||
            Property(envelope, "previewOnly").ValueKind != JsonValueKind.True ||
            !EnumIs(Property(envelope, "contractVersion"), "1", 1))
            return new(CharacterEstablishmentStatus.Conflict);
        var result = Property(envelope, "result");
        var origin = construct ? Property(result, "origin") : result;
        if (construct)
        {
            var assembly = Property(result, "assembly");
            var cost = Number(assembly, "knownConstructionCost");
            var allowance = Number(Property(proposal, "constructAssembly"), "initialAllowance");
            if (Property(result, "isMechanicallyAuthorized").ValueKind != JsonValueKind.True ||
                Property(assembly, "isAuthorized").ValueKind != JsonValueKind.True ||
                !EnumIs(Property(assembly, "status"), "Authorized", 4) ||
                cost is null or < 0 || allowance is null || cost > allowance)
                return Block("construct-assembly-not-authorized");
            // Compare installed native occurrence identities against the exact
            // saved component list. A quote alone is not an installation.
            var submitted = Property(Property(proposal, "constructAssembly"), "components");
            var evaluated = Property(assembly, "components");
            if (evaluated.ValueKind != JsonValueKind.Array ||
                submitted.GetArrayLength() != evaluated.GetArrayLength() ||
                submitted.EnumerateArray().Any(c => evaluated.EnumerateArray().Count(e =>
                    Text(e, "instanceId") == Text(c, "instanceId") &&
                    Text(e, "definitionId") == Text(c, "definitionId") &&
                    Property(e, "installed").ValueKind == JsonValueKind.True) != 1))
                return Block("construct-installation-identity-mismatch");
        }
        else
        {
            var allocation = Property(origin, "creationAllocation");
            var load = Number(allocation, "committedLoad");
            var allowed = Number(allocation, "allowance");
            if (!Guid.TryParse(Text(envelope, "characterId"), out var target) || target != id ||
                Property(envelope, "committed").ValueKind != JsonValueKind.False ||
                !SameOwnerBiologicalDonorService.MatchesParentRevisions(envelope, donorPlan?.NativeProposal ?? proposal) ||
                Text(allocation, "status") != "within-allowance" ||
                load is null or < 0 || allowed is null || load > allowed)
                return Block("biological-allocation-or-authority-unresolved");
        }

        var profile = Property(origin, "profile");
        var evaluatedProposal = Property(origin, "evaluatedProposal");
        var history = Property(profile, "history");
        var underlying = Property(profile, "underlying");
        var current = Property(profile, "current");
        if (!EnumIs(Property(origin, "status"), "Authorized", 4) ||
            Property(origin, "isMechanicallyAuthorized").ValueKind != JsonValueKind.True ||
            !Empty(Property(origin, "issues")) ||
            Text(evaluatedProposal, "id") != proposalId ||
            Text(profile, "id") != "origin:" + proposalId ||
            Text(profile, "proposalId") != proposalId ||
            !EnumIs(Property(Property(profile, "adjudication"), "adjudication"), "Supported", 0) ||
            Text(Property(profile, "adjudication"), "nativeRuleReference") != "rule.creature-origination" ||
            !Empty(Property(profile, "independentGrants")) ||
            history.ValueKind != JsonValueKind.Array || history.GetArrayLength() != 1 ||
            Text(history[0], "id") != "construction:" + proposalId ||
            !EnumIs(Property(history[0], "stage"), "Completed", 2) ||
            Text(Property(history[0], "method"), "methodId") != methodId ||
            Text(Property(history[0], "method"), "ruleId") != "rule.creature-origination" ||
            Property(history[0], "replacesConfiguration").ValueKind != JsonValueKind.False ||
            underlying.ValueKind != JsonValueKind.Object || current.ValueKind != JsonValueKind.Object ||
            !JsonElement.DeepEquals(underlying, current))
            return Block("custom-origin-not-authorized");

        // Persist the complete native input/output, not optional transport
        // evidence. Assembly evaluation is explicitly not live power.
        var constructionEvidence = JsonSerializer.Serialize(new
        {
            version = 1, methodId, sourceDraftRevision = draft.Revision,
            request, proposal, nativeResult = result,
            replayProposal = donorPlan?.NativeProposal,
            directDonorRecipes = donorPlan?.Recipes,
            donorSources = donorPlan?.Witnesses.Select(w => new { w.ParentId, w.OriginRevision }).ToArray(),
            // These are calculated by Core at establishment, not supplied by the player.
            intrinsics = OptionalProperty(envelope, "intrinsics"),
            vision = OptionalProperty(envelope, "vision"),
            traitPresentation = OptionalProperty(envelope, "traitPresentation"),
            primaryProjectionCoverage = OptionalProperty(envelope, "primaryProjectionCoverage"),
            installationAuthorized = construct,
            operatingState = construct ? "unverified" : null
        });
        try
        {
            CharacterAuthorizedOriginState.ValidateProfileJson(constructionEvidence);
            CharacterAuthorizedOriginState.ValidateProfileJson(profile.GetRawText());
        }
        catch (ArgumentException) { return Block("custom-origin-evidence-too-large"); }

        var fresh = await site.GetAuthorizedCharacterAsync(id, ct);
        if (fresh.Status != SiteCharacterAccessStatus.Authorized ||
            fresh.Character?.CharacterId != id || !fresh.Character.AllowsOrdinaryEditingByLifecycle)
            return new(CharacterEstablishmentStatus.Conflict);
        if (donorPlan is not null && !await donors!.ParentsStillOwnedAsync(donorPlan, ct))
            return new(CharacterEstablishmentStatus.Conflict);
        return new(CharacterEstablishmentStatus.Applied, new VerifiedOriginPersistenceCommand(
            id, request.RulesetId, request.Fingerprint, profile.GetRawText(), 0, draft.Revision,
            "construction:" + proposalId, "rule.creature-origination", methodId!,
            "first-party", "native-creation:" + request.RequestId.ToString("D") + ":" + request.Fingerprint,
            clock.GetUtcNow(), ExpectedCharacterRevision: request.ExpectedCharacterRevision,
            ConstructionEvidenceJson: constructionEvidence, RequireCreationCandidate: true,
            ParentWitnesses: donorPlan?.Witnesses, ExpectedDraftProposalJson: donorPlan is null ? null : draft.ProposalJson),
            PlannedProjection: VerifiedOriginProjectionContext.ReadPlanned(envelope, request.RulesetId,
                request.Fingerprint, profile.GetRawText(), construct));
    }

    private static JsonElement? OptionalProperty(JsonElement source, string name) =>
        source.ValueKind == JsonValueKind.Object && source.TryGetProperty(name, out var value) ? value : null;

    private static JsonElement Property(JsonElement source, string name) =>
        source.ValueKind == JsonValueKind.Object && source.TryGetProperty(name, out var value) ? value : default;
    private static string? Text(JsonElement source, string name) =>
        Property(source, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    private static long? Number(JsonElement source, string name) =>
        Property(source, name) is { ValueKind: JsonValueKind.Number } value &&
        value.TryGetInt64(out var number) ? number : null;
    private static bool EnumIs(JsonElement value, string name, int ordinal) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number == ordinal ||
        value.ValueKind == JsonValueKind.String && value.GetString() == name;
    private static bool Empty(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0;
}
