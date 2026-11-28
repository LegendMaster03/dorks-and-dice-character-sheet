using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Bridges the independently verified Life Experiences source plan to the
/// aggregate establishment boundary. A source plan is not a whole-character
/// training composition; the latter remains a mandatory unresolved dependency.
/// </summary>
public sealed class NativeLifeExperienceEstablishmentVerifier(CharacterLifeExperienceNativePlans plans)
    : IEstablishmentLifeExperienceVerifier
{
    public const string ParticipantId = "life-experiences";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<EstablishmentLifeExperiencePlan> VerifyAsync(Guid characterId,
        CharacterEstablishmentRequest request, CharacterAuthorizedOriginState? existingOrigin,
        VerifiedOriginPersistenceCommand? plannedOrigin, CancellationToken ct)
    {
        if ((existingOrigin?.Revision ?? 0) != request.ExpectedOriginRevision ||
            (existingOrigin is null) != (plannedOrigin is not null) ||
            (existingOrigin is not null && (existingOrigin.CharacterId != characterId ||
                existingOrigin.RulesetId != request.RulesetId || existingOrigin.Fingerprint != request.Fingerprint)) ||
            (plannedOrigin is not null && (plannedOrigin.CharacterId != characterId ||
                plannedOrigin.ExpectedOriginRevision != 0 ||
                plannedOrigin.ExpectedCharacterRevision != request.ExpectedCharacterRevision ||
                plannedOrigin.ExpectedDraftRevision != request.ExpectedDraftRevision ||
                plannedOrigin.RulesetId != request.RulesetId || plannedOrigin.Fingerprint != request.Fingerprint)))
            return new(["life-experiences-origin-binding-conflict"], [], []);

        var verified = await plans.VerifyPlanAsync(characterId, request.ExpectedCharacterRevision,
            request.ExpectedOriginRevision, ct);
        var grant = verified.GrantPlan;
        if (!verified.Ready || grant is null)
        {
            var issues = new List<string> { "life-experiences:" + verified.Status };
            // Preserve native requirement codes, not candidate grants or
            // browser-supplied evidence. A 422 is never a usable plan.
            if (verified.NativeResponse is JsonObject response &&
                response["result"] is JsonObject result && result["issues"] is JsonArray nativeIssues)
                foreach (var issue in nativeIssues.OfType<JsonObject>())
                    if (issue["code"] is JsonValue value && value.TryGetValue<string>(out var code) &&
                        !string.IsNullOrWhiteSpace(code))
                        issues.Add("life-experiences:" + code);
            return new(issues.Distinct(StringComparer.Ordinal).ToArray(), [], []);
        }

        if (!Matches(grant, characterId, request) || !grant.TryReadGrants(out _))
            return new(["life-experiences-grant-binding-conflict"], [], []);

        // Native verified-plan covers the two Life Experiences sources only.
        // Until prospective whole-character composition is independently
        // authorized, do not claim that all establishment requirements passed.
        return new(["whole-character-training-composition-unverified"], [CreateParticipant(grant)], []);
    }

    public static bool Matches(VerifiedLifeExperienceGrantPlan plan, Guid characterId,
        CharacterEstablishmentRequest request) =>
        plan.CharacterId == characterId && plan.CharacterRevision == request.ExpectedCharacterRevision &&
        plan.OriginRevision == request.ExpectedOriginRevision && plan.RulesetId == request.RulesetId &&
        plan.Fingerprint == request.Fingerprint;

    public static string SourceRevision(VerifiedLifeExperienceGrantPlan plan) =>
        FormattableString.Invariant($"{plan.CharacterRevision}:{plan.OriginRevision}");

    public static VerifiedEstablishmentParticipantPlan CreateParticipant(VerifiedLifeExperienceGrantPlan plan) =>
        new(ParticipantId, SourceRevision(plan), JsonSerializer.Serialize(plan, Wire));

    public static VerifiedLifeExperienceGrantPlan? ReadParticipant(VerifiedEstablishmentParticipantPlan participant)
    {
        if (participant.ParticipantId != ParticipantId) return null;
        try
        {
            var plan = JsonSerializer.Deserialize<VerifiedLifeExperienceGrantPlan>(participant.PayloadJson, Wire);
            return plan is not null && participant.SourceRevision == SourceRevision(plan) &&
                plan.TryReadGrants(out _) ? plan : null;
        }
        catch (JsonException) { return null; }
    }
}
