using System.Text.Json;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Initial class choice is provisional until the whole-character
/// establishment transaction commits. The participant is staged with the
/// other grants, never as a later balance repair.</summary>
public sealed record NativeMagicEstablishmentPlan(Guid CharacterId, Guid EstablishmentRequestId,
    CharacterEarnedClassLevelReceipt EarnedLevel, CharacterOrdinaryCastingState? InitialOrdinary)
{
    public const string ParticipantId = "native-magic-initial-entitlement";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    public bool Matches(Guid characterId, CharacterEstablishmentRequest request) =>
        CharacterId == characterId && EstablishmentRequestId == request.RequestId &&
        EarnedLevel is { ClassLevel: 1 } && EarnedLevel.EventId == EventId(request.RequestId) &&
        EarnedLevel.ExpectedRevision == request.ExpectedCharacterRevision && EarnedLevel.Fingerprint == request.Fingerprint &&
        (EarnedLevel.Decisions is null || EarnedLevel.Decisions.RulesetId == request.RulesetId &&
            EarnedLevel.Decisions.ExpectedOriginRevision == request.ExpectedOriginRevision);
    public static string EventId(Guid requestId) => "native-initial-class:" + requestId.ToString("D");
    public VerifiedEstablishmentParticipantPlan Participant() => new(ParticipantId,
        EarnedLevel.ExpectedRevision.ToString(System.Globalization.CultureInfo.InvariantCulture),
        JsonSerializer.Serialize(this, Wire));
    public static NativeMagicEstablishmentPlan? Read(VerifiedEstablishmentParticipantPlan participant,
        Guid characterId, CharacterEstablishmentRequest request)
    {
        try
        {
            if (participant.ParticipantId != ParticipantId) return null;
            var value = JsonSerializer.Deserialize<NativeMagicEstablishmentPlan>(participant.PayloadJson, Wire);
            if (value is null || !value.Matches(characterId, request) ||
                value.Participant().SourceRevision != participant.SourceRevision) return null;
            value.EarnedLevel.Encode();
            value.InitialOrdinary?.Encode();
            return value;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException) { return null; }
    }
}

public interface INativeMagicEstablishmentVerifier
{
    bool IsConfigured { get; }
    Task<NativeMagicEstablishmentPlan?> PlanInitialAsync(Guid characterId, CharacterEstablishmentRequest request,
        CharacterStateView saved, CancellationToken token);

    Task<NativeMagicEstablishmentPlan?> PlanInitialWithDecisionsAsync(Guid characterId,
        CharacterEstablishmentRequest request, CharacterStateView saved,
        CharacterEarnedClassDecisions? decisions, CancellationToken token) =>
        decisions is null ? PlanInitialAsync(characterId, request, saved, token)
            : Task.FromResult<NativeMagicEstablishmentPlan?>(null);
}
