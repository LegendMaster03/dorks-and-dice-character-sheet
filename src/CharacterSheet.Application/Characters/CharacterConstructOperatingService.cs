using System.Text.Json;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed record ConstructOperatingRequest(Guid EventId, long ExpectedCharacterRevision,
    long OriginRevision, long OperatingRevision, string RulesetId, string Fingerprint, JsonElement Target);

public sealed record ConstructOperatingResult(CharacterEstablishmentStatus Status,
    long? OperatingRevision = null, IReadOnlyList<string>? Issues = null);

/// <summary>
/// Independently verifies the current installed, healthy source state and
/// actual source event at the request revision. D supplies the resource/event
/// verifier; its absence must never be inferred as sufficient fuel.
/// The Core host separately reloads verified installation and operating state
/// through INativeConstructHostOperatingAuthorityProvider.
/// </summary>
public interface IConstructOperatingSourceAuthority
{
    Task<string?> VerifySourceEventAsync(Guid characterId, ConstructOperatingRequest request,
        CharacterConstructOperatingEvent current, CancellationToken ct);
}

public sealed class CharacterConstructOperatingService(
    ISiteCharacterAccessGateway site, ICharacterAuthorizedOriginStore origins,
    IConstructOperatingStore store, INativeRulesCoreGateway core,
    IEnumerable<IConstructOperatingSourceAuthority> sourceAuthorities, TimeProvider clock)
{
    public async Task<ConstructOperatingResult> ApplyAsync(Guid id, ConstructOperatingRequest request,
        CancellationToken ct = default)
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
        if (request is null || request.EventId == Guid.Empty || request.OriginRevision < 1 ||
            request.OperatingRevision is < 0 or long.MaxValue || request.ExpectedCharacterRevision < 0 ||
            request.Target.ValueKind != JsonValueKind.Object)
            return new(CharacterEstablishmentStatus.InvalidRequest);

        var origin = await origins.GetAsync(id, ct);
        if (origin?.Revision != request.OriginRevision || origin.RulesetId != request.RulesetId ||
            origin.Fingerprint != request.Fingerprint || !ConstructInstallationEvidence.Matches(origin, request.Target))
            return new(CharacterEstablishmentStatus.Conflict);
        var prior = await store.GetEventAsync(id, request.EventId, ct);
        if (prior is not null) return ConstructOperatingPersistence.Replay(prior, request);
        var current = await store.GetCurrentAsync(id, ct);
        if (current is null)
            return new(CharacterEstablishmentStatus.Blocked, Issues: ["verified-operating-baseline-required"]);
        if (current.OperatingRevision != request.OperatingRevision || current.OriginRevision != request.OriginRevision)
            return new(CharacterEstablishmentStatus.Conflict);
        var authorities = sourceAuthorities.Take(2).ToArray();
        if (authorities.Length != 1)
            return new(CharacterEstablishmentStatus.VerificationUnavailable, Issues: ["construct-source-authority-unavailable"]);
        var source = await authorities[0].VerifySourceEventAsync(id, request, current, ct);
        if (string.IsNullOrWhiteSpace(source))
            return new(CharacterEstablishmentStatus.Blocked, Issues: ["construct-source-event-unverified"]);

        try
        {
            var native = await core.PlanVerifiedConstructOperatingAsync(JsonSerializer.SerializeToElement(new
            {
                characterId = id, originRevision = request.OriginRevision,
                operatingRevision = request.OperatingRevision, rulesetId = request.RulesetId,
                fingerprint = request.Fingerprint, target = request.Target
            }), ct);
            using var doc = JsonDocument.Parse(native.ToJsonString());
            var envelope = doc.RootElement;
            var transition = ConstructInstallationEvidence.Property(envelope, "transition");
            var before = ConstructInstallationEvidence.Property(transition, "before");
            var after = ConstructInstallationEvidence.Property(transition, "after");
            // Restrict this first application path to preference-only native
            // transitions with no new shutdown consequences or source debits.
            if (!Guid.TryParse(ConstructInstallationEvidence.Text(envelope, "characterId"), out var target) ||
                target != id || ConstructInstallationEvidence.Text(envelope, "rulesetId") != request.RulesetId ||
                ConstructInstallationEvidence.Text(envelope, "fingerprint") != request.Fingerprint ||
                ConstructInstallationEvidence.Number(envelope, "contractVersion") != 1 ||
                ConstructInstallationEvidence.Number(envelope, "originRevision") != request.OriginRevision ||
                ConstructInstallationEvidence.Number(envelope, "operatingRevision") != request.OperatingRevision ||
                !ConstructInstallationEvidence.True(envelope, "previewOnly") ||
                ConstructInstallationEvidence.Property(envelope, "committed").ValueKind != JsonValueKind.False ||
                !ConstructInstallationEvidence.True(before, "isOperatingConfigurationValid") ||
                !ConstructInstallationEvidence.True(after, "isOperatingConfigurationValid") ||
                !ConstructInstallationEvidence.True(transition, "isTargetValid") ||
                !ConstructInstallationEvidence.Empty(transition, "newlyTriggeredShutdownConsequences") ||
                !ConstructInstallationEvidence.Empty(transition, "interruptedContinuousPowerInstanceIds"))
                return new(CharacterEstablishmentStatus.Blocked, Issues: ["construct-operating-transition-unresolved"]);

            var fresh = await site.GetAuthorizedCharacterAsync(id, ct);
            if (fresh.Status != SiteCharacterAccessStatus.Authorized ||
                fresh.Character?.CharacterId != id || !fresh.Character.AllowsOrdinaryEditingByLifecycle)
                return new(CharacterEstablishmentStatus.Conflict);
            return await store.CommitVerifiedAsync(id, request, source,
                envelope.GetRawText(), clock.GetUtcNow(), ct);
        }
        catch (RulesCoreGatewayException error)
        {
            return new(error.StatusCode == 409 ? CharacterEstablishmentStatus.Conflict :
                error.StatusCode is 400 or 422 ? CharacterEstablishmentStatus.Blocked :
                CharacterEstablishmentStatus.VerificationUnavailable,
                Issues: ["construct-native-operating-plan-rejected"]);
        }
    }
}

/// <summary>Structural check against immutable authorized installation, never live power.</summary>
public static class ConstructInstallationEvidence
{
    public static bool Matches(CharacterAuthorizedOriginState origin, JsonElement preset)
    {
        if (preset.ValueKind != JsonValueKind.Object || origin.ConstructionEvidenceJson is not { } evidence) return false;
        using var doc = JsonDocument.Parse(evidence);
        var installed = doc.RootElement;
        if (Text(installed, "methodId") != "construct-assembly" || !True(installed, "installationAuthorized"))
            return false;
        var input = Property(Property(Property(installed, "proposal"), "constructAssembly"), "components");
        var entries = Property(preset, "components");
        var name = Text(preset, "name");
        if (name is null || string.IsNullOrWhiteSpace(name) || name.Length > 96 ||
            name.Any(char.IsControl) || input.ValueKind != JsonValueKind.Array ||
            entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() != input.GetArrayLength() ||
            entries.GetArrayLength() is < 1 or > 256 ||
            preset.EnumerateObject().Any(x => x.Name is not ("name" or "components")))
            return false;
        var unique = new HashSet<string>(StringComparer.Ordinal);
        return entries.EnumerateArray().All(part =>
            part.ValueKind == JsonValueKind.Object &&
            part.EnumerateObject().All(x => x.Name is "instanceId" or "definitionId" or "enabled" or "modeId") &&
            Text(part, "instanceId") is { } id && unique.Add(id) &&
            (Property(part, "enabled").ValueKind is JsonValueKind.True or JsonValueKind.False) &&
            (Property(part, "modeId").ValueKind is JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.String) &&
            input.EnumerateArray().Count(c => Text(c, "instanceId") == id &&
                Text(c, "definitionId") == Text(part, "definitionId")) == 1);
    }

    public static JsonElement Property(JsonElement source, string name) =>
        source.ValueKind == JsonValueKind.Object && source.TryGetProperty(name, out var value) ? value : default;
    public static string? Text(JsonElement source, string name) =>
        Property(source, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    public static long? Number(JsonElement source, string name) =>
        Property(source, name) is { ValueKind: JsonValueKind.Number } value &&
        value.TryGetInt64(out var number) ? number : null;
    public static bool True(JsonElement source, string name) =>
        Property(source, name).ValueKind == JsonValueKind.True;
    public static bool Empty(JsonElement source, string name) =>
        Property(source, name) is { ValueKind: JsonValueKind.Array } array && array.GetArrayLength() == 0;
}

public static class ConstructOperatingPersistence
{
    public static ConstructOperatingResult Replay(CharacterConstructOperatingEvent prior, ConstructOperatingRequest request)
    {
        using var preset = JsonDocument.Parse(prior.PresetJson);
        return prior.OriginRevision == request.OriginRevision &&
            prior.OperatingRevision == request.OperatingRevision + 1 &&
            prior.ReviewedCharacterRevision == request.ExpectedCharacterRevision &&
            prior.RulesetId == request.RulesetId && prior.Fingerprint == request.Fingerprint &&
            JsonElement.DeepEquals(preset.RootElement, request.Target)
            ? new(CharacterEstablishmentStatus.AlreadyApplied, prior.OperatingRevision)
            : new(CharacterEstablishmentStatus.Conflict);
    }
}
