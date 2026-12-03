using System.Text.Json;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Fields of independently established, exact owner-side evidence.
/// Not client input. The trusted producer must establish actual saved
/// character/Origin, campaign policy, event, grants and complete history,
/// physical/action/time/target/roll facts, and the reviewed definition.
/// Unknown evidence returns null.</summary>
public sealed record NativeMagicEvidenceFields(JsonElement? Acquisition = null,
    JsonElement? AcquisitionCommand = null, JsonElement? Ordinary = null,
    JsonElement? OrdinaryCommand = null, JsonElement? Casting = null,
    JsonElement? Effect = null, JsonElement? Lifecycle = null, JsonElement? LifecycleCommand = null,
    JsonElement? ModifierBindings = null, JsonElement? ModifierCommand = null);
public sealed record NativeVerifiedMagicEvidence(string Operation, string EventId,
    NativeMagicEvidenceFields Fields, string? ApprovedEffectDefinitionId = null,
    string? ApprovedEffectSourceRelease = null, int? ApprovedEffectSourcePage = null,
    long? ExpectedOriginRevision = null, CharacterMagicRollRequirement? PriorRollRequirement = null);
public sealed record NativeMagicAdvancementEvidence(int Operation, NativeVerifiedMagicEvidence? Evidence = null);

/// <summary>The gameplay evidence source is independently trusted server code.
/// All methods receive owner-authenticated state, never raw browser authority.
/// Capability discovery must not claim that an unconfigured source can execute.
/// </summary>
public interface INativeMagicVerifiedEvidenceSource
{
    Task<CharacterVerifiedIntegerBatch?> PlanTablePaymentAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeTableSpellPaymentIntent intent,
        CancellationToken token) => Task.FromResult<CharacterVerifiedIntegerBatch?>(null);
    Task<NativeTableOrdinaryRestPlan?> PlanTableOrdinaryRestAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeTableOrdinaryRestIntent intent,
        CancellationToken token) => Task.FromResult<NativeTableOrdinaryRestPlan?>(null);
    bool AdvancementConfigured => true;
    bool AcquisitionUsesCurrentLevel => false;
    Task<NativeMagicOwnerCapabilities?> GetCapabilitiesAsync(Guid characterId, string ownerId,
        string fingerprint, CancellationToken token);
    Task<NativeMagicAccessView?> ReadAccessAsync(NativeMagicOwnerCapabilities authority, CharacterStateView saved,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> acceptedEvents,
        CancellationToken token) => Task.FromResult<NativeMagicAccessView?>(null);
    Task<NativeVerifiedMagicEvidence?> PrepareAcquisitionAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeSpellAcquisitionIntent intent,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> acceptedEvents,
        CancellationToken token);
    Task<NativeVerifiedMagicEvidence?> PrepareCastingAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, VerifiedCastingTransitionInput input, CancellationToken token);
    Task<IReadOnlyList<string>> ReadVoluntaryEndsAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState scope, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<string>>([]);
    Task<NativeVerifiedMagicEvidence?> PrepareVoluntaryEndAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState scope, NativeMagicVoluntaryEndIntent intent,
        CancellationToken token) => Task.FromResult<NativeVerifiedMagicEvidence?>(null);
    Task<NativeVerifiedMagicEvidence?> PrepareLifecycleAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState? persisted, string verifiedEventReference,
        CancellationToken token);
    Task<NativeVerifiedMagicEvidence?> PreparePersistentEffectAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicCastContext cast, NativeLocalEffectAuthorityResult effect,
        CharacterMagicLifecycleState? persisted, CancellationToken token);
    Task<NativeMagicAdvancementEvidence?> PrepareAdvancementAsync(NativeMagicOwnerCapabilities authority,
        CharacterBuildView build, CharacterStateView saved, CharacterAdvancementPlanView reviewed,
        CharacterClassAdvancementRequest request, Guid occurrenceId, string eventId, CancellationToken token);
}
