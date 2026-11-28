using System.Security.Cryptography;
using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

/// <summary>
/// Only the owner service can attest persisted source selections. Site
/// delegation authenticates the actor but does not by itself establish
/// ownership, current choice state or grant eligibility. No public route
/// accepts or produces this proof.
/// </summary>
public sealed class SiteLifeExperiencePlanEvidenceIssuer(
    ISiteCharacterAccessGateway access, ICharacterLifeExperienceDraftStore drafts,
    ICharacterAuthorizedOriginStore origins, IHttpContextAccessor httpContextAccessor,
    IConfiguration configuration, TimeProvider clock) : ILifeExperiencePlanEvidenceIssuer
{
    private const string Purpose = "dorks-and-dice:life-experience-plan:v1";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<LifeExperienceSignedEvidence?> IssueAsync(Guid characterId,
        long expectedCharacterRevision, long expectedOriginRevision,
        string rulesetId, string fingerprint, LifeExperienceDraftProposal expectedProposal,
        CancellationToken cancellationToken)
    {
        var configured = configuration["CharacterAuthority:LifeExperiencesSigningKey"];
        if (string.IsNullOrWhiteSpace(configured)) return null;
        byte[] key;
        try { key = Convert.FromBase64String(configured); }
        catch (FormatException) { return null; }
        if (key.Length != 32) return null;

        var http = httpContextAccessor.HttpContext;
        var site = http is null ? null : HostedToolAuthenticationMiddleware.GetAuthenticationContext(http);
        if (site?.ToolSlug != "character-sheet" || site.SiteMode != "dorks-and-dice" ||
            !Guid.TryParse(site.User?.Id, out var actorId) || actorId == Guid.Empty)
            return null;
        var authorization = await access.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        if (authorization.Status != SiteCharacterAccessStatus.Authorized ||
            authorization.Character?.CharacterId != characterId ||
            !authorization.Character.AllowsOrdinaryEditingByLifecycle)
            return null;

        // Read actual saved source rows, not the caller's proposal or a
        // browser-asserted actor/source occurrence. Match the requested
        // revision and entire stored choice state before issuing evidence.
        var root = await drafts.GetAsync(characterId, cancellationToken);
        var origin = await origins.GetAsync(characterId, cancellationToken);
        if (root is null || root.CharacterId != characterId ||
            root.MutationRevision != expectedCharacterRevision ||
            expectedOriginRevision < 0 || (origin?.Revision ?? 0) != expectedOriginRevision ||
            (origin is not null && (origin.CharacterId != characterId ||
                origin.Revision < 1 || origin.RulesetId != rulesetId || origin.Fingerprint != fingerprint)))
            return null;
        var saved = CharacterLifeExperienceDraftService.View(root, false);
        if (saved.RulesetId != rulesetId || saved.Fingerprint != fingerprint ||
            !CharacterLifeExperienceDraftService.ValidProposal(saved.Proposal) ||
            !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(saved.Proposal, Wire),
                JsonSerializer.SerializeToElement(expectedProposal, Wire)))
            return null;
        var upbringing = root.FoundationalSelections.SingleOrDefault(
            value => value.Category == CharacterFoundationalSelectionCategory.Upbringing);
        var background = root.FoundationalSelections.SingleOrDefault(
            value => value.Category == CharacterFoundationalSelectionCategory.Background);
        if (upbringing is null || background is null || upbringing.Id == Guid.Empty ||
            background.Id == Guid.Empty || upbringing.Id == background.Id ||
            upbringing.RuleConceptKey != saved.Proposal.UpbringingId ||
            background.RuleConceptKey != saved.Proposal.BackgroundId)
            return null;

        var issuedAt = clock.GetUtcNow().ToUnixTimeSeconds();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            purpose = Purpose, actorId, characterId,
            characterRevision = expectedCharacterRevision,
            originRevision = expectedOriginRevision,
            rulesetId, fingerprint,
            upbringingSelectionId = upbringing.Id, backgroundSelectionId = background.Id,
            proposal = saved.Proposal, issuedAt, expiresAt = issuedAt + 120
        }, Wire);
        if (bytes.Length > CharacterOriginDraftState.MaxProposalBytes) return null;
        return new(Convert.ToBase64String(bytes),
            Convert.ToHexStringLower(HMACSHA256.HashData(key, bytes)));
    }
}
