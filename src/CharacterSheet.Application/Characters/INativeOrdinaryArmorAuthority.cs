using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Owner-only read of ordinary armor training. Primary comes from
/// server-built saved state and verified Origin, not a browser request.
/// The result does not certify general Skill or Competency composition.</summary>
public interface INativeOrdinaryArmorAuthority
{
    Task<JsonNode?> ResolveAsync(NativeClassDecisionPrimarySnapshot context, CancellationToken token);
}
