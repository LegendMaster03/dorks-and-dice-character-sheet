using System.Security.Cryptography;
using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

/// <summary>
/// Signs independently established completed-rest evidence only on behalf of
/// the authenticated owner. Re-read persisted state before signing; the
/// consumer compares the same exact values and root revision again at commit.
/// No public route exposes this issuer. The event producer, not the signer,
/// establishes actual completion, roll/effect eligibility and physiology.
/// </summary>
public sealed class SiteCompletedRestEvidenceIssuer(ISiteCharacterAccessGateway access,
    ICharacterStateStore store, IHttpContextAccessor httpContextAccessor,
    IConfiguration configuration, TimeProvider clock) : ICompletedRestEvidenceIssuer
{
    private const string Purpose = "dorks-and-dice:completed-rest:v1";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<CompletedRestSignedEvidence?> IssueAsync(Guid characterId,
        VerifiedCompletedRestSnapshot completed, CancellationToken cancellationToken)
    {
        var configured = configuration["CharacterAuthority:RestSigningKey"];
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

        var root = await store.GetAsync(characterId, cancellationToken);
        if (root is null || !MatchesSavedState(root, completed)) return null;
        var issuedAt = clock.GetUtcNow().ToUnixTimeSeconds();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            purpose = Purpose, actorId, characterId,
            characterRevision = completed.CharacterRevision,
            rulesetId = completed.RulesetId, fingerprint = completed.Fingerprint,
            restEventId = completed.RestEventId, context = completed.Context,
            command = completed.Command, issuedAt, expiresAt = issuedAt + 120
        }, Wire);
        if (bytes.Length is 0 or > 262144) return null;
        return new(Convert.ToBase64String(bytes),
            Convert.ToHexStringLower(HMACSHA256.HashData(key, bytes)));
    }

    // Compare the signed before-state, not a new mechanical projection.
    // Core independently resolves the transition. The supported commit slice
    // is living, positive HP with fully initialized class occurrence pools.
    public static bool MatchesSavedState(CharacterSheetRoot root, VerifiedCompletedRestSnapshot completed)
    {
        if (root is null || completed is null || root.CharacterId == Guid.Empty ||
            root.MutationRevision != completed.CharacterRevision ||
            completed.CharacterRevision is < 0 or long.MaxValue ||
            completed.RulesetId != "first-party-001" ||
            completed.Fingerprint is not { Length: 64 } fingerprint || !fingerprint.All(char.IsAsciiHexDigitLower) ||
            !Id(completed.RestEventId) || root.CurrentHitPoints is not > 0 ||
            root.DeathSaveSuccesses != 0 || root.DeathSaveFailures != 0 ||
            root.RulesInputs.Any(i => CharacterNativeHealthKeys.IsLegacyDice(i.Key) ||
                CharacterNativeHealthKeys.IsLegacyTemporary(i.Key)))
            return false;
        var context = completed.Context;
        var command = completed.Command;
        if (Text(context, "restEventId") != completed.RestEventId ||
            Long(command, "expectedRevision") != completed.CharacterRevision ||
            !Object(context, "health", out var health) ||
            Text(health, "ownerId") != root.CharacterId.ToString("D") ||
            Long(health, "revision") != root.MutationRevision ||
            Int(health, "currentHitPoints") != root.CurrentHitPoints ||
            Flag(health, "dead") != false || Flag(health, "stableAtZero") != false ||
            !Object(context, "character", out var projection) ||
            Text(projection, "rulesetId") != completed.RulesetId ||
            Text(projection, "fingerprint") != fingerprint ||
            Int(projection, "contractVersion") != 1 ||
            Text(projection, "status") is not ("partial" or "resolved") ||
            !Array(health, "hitDice", out var dice) || dice.GetArrayLength() is < 1 or > 100 ||
            !Array(projection, "resources", out var ordinary) || ordinary.GetArrayLength() > 200)
            return false;
        var balances = root.RulesInputs.Where(i => i.Kind == CharacterRulesInputKind.Resource)
            .ToDictionary(i => i.Key, i => i.IntegerValue, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pool in dice.EnumerateArray())
        {
            if (!Object(pool, "entitlement", out var entitlement) ||
                !Guid.TryParseExact(Text(entitlement, "occurrenceId"), "D", out var id) || id == Guid.Empty ||
                !seen.Add(CharacterNativeHealthKeys.HitDie(id)) ||
                !balances.TryGetValue(CharacterNativeHealthKeys.HitDie(id), out var remaining) ||
                remaining is not >= 0 || Int(pool, "remaining") != remaining)
                return false;
        }
        if (seen.Count != balances.Keys.Count(k => k.StartsWith(CharacterNativeHealthKeys.HitDiePrefix,
            StringComparison.Ordinal))) return false;
        var grant = root.RulesInputs.SingleOrDefault(i => i.Kind == CharacterRulesInputKind.StringFact &&
            i.Key == CharacterNativeHealthKeys.TemporaryGrant)?.TextValue;
        var temp = balances.GetValueOrDefault(CharacterNativeHealthKeys.TemporaryHitPoints);
        if (Object(health, "temporaryHitPoints", out var temporary))
        {
            if (!Id(grant) || Text(temporary, "grantId") != grant || temp is not > 0 ||
                Int(temporary, "remaining") != temp) return false;
        }
        else if (grant is not null || temp is not (null or 0) ||
            health.TryGetProperty("temporaryHitPoints", out var rawTemp) && rawTemp.ValueKind != JsonValueKind.Null)
            return false;
        // The signer independently rechecks the actual managed envelope,
        // including unchanged usage history, before attesting to the rest.
        var magic = root.RulesInputs.Where(i => CharacterNativeMagicKeys.IsManaged(i.Key)).ToArray();
        bool hasOrdinary = Object(context, "ordinaryCasting", out var casting);
        if (magic.Length > 0)
        {
            if (magic.Length != 1 || magic[0].Key != CharacterOrdinaryCastingState.Key ||
                magic[0].Kind != CharacterRulesInputKind.StringFact ||
                magic[0].TextValue is not string encoded || !hasOrdinary ||
                root.RulesInputs.Any(i => CharacterOrdinaryCastingState.IsLegacyOrdinary(i.Key)))
                return false;
            try
            {
                if (!NativeOrdinaryCastingPlanTranslator.MatchesProjection(
                    CharacterOrdinaryCastingState.Decode(encoded),
                    System.Text.Json.Nodes.JsonNode.Parse(casting.GetRawText())))
                    return false;
            }
            catch (Exception e) when (e is ArgumentException or JsonException or InvalidOperationException)
            { return false; }
        }
        else if (context.TryGetProperty("ordinaryCasting", out var unexpected) &&
            unexpected.ValueKind != JsonValueKind.Null)
            return false;

        foreach (var resource in ordinary.EnumerateArray())
        {
            var id = Text(resource, "id");
            if (hasOrdinary && CharacterOrdinaryCastingState.IsLegacyOrdinary(id))
                continue;
            if (!Id(id) || !id!.StartsWith("resource.", StringComparison.Ordinal) ||
                CharacterNativeHealthKeys.IsManaged(id) || !seen.Add(id) ||
                !balances.TryGetValue(id, out var current) || current is not >= 0 ||
                Int(resource, "current") != current)
                return false;
        }
        // Do not sign an omitted independent saved balance.
        return balances.Keys.All(key => CharacterNativeHealthKeys.IsManaged(key) || seen.Contains(key));
    }

    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160 &&
        id == id.Trim() && !id.Any(char.IsControl);
    private static bool Property(JsonElement value, string key, out JsonElement member)
    {
        member = default;
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out member);
    }
    private static bool Object(JsonElement value, string key, out JsonElement member) =>
        Property(value, key, out member) && member.ValueKind == JsonValueKind.Object;
    private static bool Array(JsonElement value, string key, out JsonElement member) =>
        Property(value, key, out member) && member.ValueKind == JsonValueKind.Array;
    private static string? Text(JsonElement value, string key) =>
        Property(value, key, out var member) && member.ValueKind == JsonValueKind.String ? member.GetString() : null;
    private static long? Long(JsonElement value, string key) =>
        Property(value, key, out var member) && member.ValueKind == JsonValueKind.Number && member.TryGetInt64(out var n) ? n : null;
    private static int? Int(JsonElement value, string key) =>
        Property(value, key, out var member) && member.ValueKind == JsonValueKind.Number && member.TryGetInt32(out var n) ? n : null;
    private static bool? Flag(JsonElement value, string key) =>
        Property(value, key, out var member) && member.ValueKind is JsonValueKind.True or JsonValueKind.False ? member.GetBoolean() : null;
}
