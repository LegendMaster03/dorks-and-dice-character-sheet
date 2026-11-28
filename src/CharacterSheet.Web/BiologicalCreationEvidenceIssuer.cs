using System.Security.Cryptography;
using System.Text.Json;
using CharacterSheet.Application.Characters;

namespace CharacterSheet.Web;

/// <summary>
/// Server-only short-lived evidence for native-only creation. The application
/// caller verified creation eligibility and persisted revisions; Core verifies
/// the independent Site actor and the exact signed proposal.
/// </summary>
public sealed class BiologicalCreationEvidenceIssuer(
    IHttpContextAccessor context, IConfiguration configuration, TimeProvider clock)
    : IBiologicalCreationEvidenceIssuer
{
    public string? Issue(Guid characterId, long characterRevision, long draftRevision,
        string rulesetId, string fingerprint, JsonElement proposal)
    {
        if (context.HttpContext is not { } http ||
            HostedToolAuthenticationMiddleware.GetAuthenticationContext(http) is not { } actor ||
            !Guid.TryParse(actor.User.Id, out var actorId) || actorId == Guid.Empty ||
            actor.Characters?.Count(c => c.Id == characterId && c.Status == "Active" && c.ArchivedAt is null) != 1 ||
            configuration["OriginCreationAuthority:SharedKey"] is not { Length: > 0 } encoded)
            return null;
        byte[] key;
        try { key = Convert.FromBase64String(encoded); }
        catch (FormatException) { return null; }
        if (key.Length < 32) return null;
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            purpose = "native-biological-creation-v1", actorId, characterId,
            characterRevision, draftRevision, rulesetId, fingerprint,
            issuedAt = now, expiresAt = now + 45, proposal
        });
        return Convert.ToBase64String(payload) + "." +
            Convert.ToBase64String(HMACSHA256.HashData(key, payload));
    }
}
