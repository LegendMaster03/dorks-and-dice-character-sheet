using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;

namespace CharacterSheet.UnitTests;

public sealed class VerifiedOriginTremorsenseReaderTests
{
    [Theory]
    [InlineData("passive")]
    [InlineData("bonus-action")]
    public void ReadsOnlyMatchedAuthoredSense(string activation)
    {
        var (projection, profile) = Fixture(activation);
        var actual = Assert.Single(Read(projection, profile)!);
        Assert.Equal(60, actual.RangeFeet);
        Assert.Equal("stone", Assert.Single(actual.ContactMaterials));
        Assert.Equal(activation, actual.Activation);
        Assert.Equal(activation == "passive" ? null : (int?)10, actual.DurationMinutes);
    }

    [Theory]
    [InlineData("grantId", "different")]
    [InlineData("sourceId", "species.human")]
    [InlineData("occurrencePath", "/traits/other")]
    [InlineData("rangeFeet", "61")]
    public void RejectsMismatchedGrantEvidence(string field, string value)
    {
        var (projection, profile) = Fixture("bonus-action");
        projection["senses"]![0]![field] = field == "rangeFeet"
            ? JsonValue.Create(int.Parse(value)) : JsonValue.Create(value);
        Assert.Null(Read(projection, profile));
    }

    [Fact]
    public void RejectsTemporaryProfileAndUnresolvedProjection()
    {
        var (projection, profile) = Fixture("passive");
        var changed = profile.DeepClone();
        changed["current"]!["inherentGrants"] = new JsonArray();
        Assert.Null(Read(projection, changed));
        projection["status"] = "unresolved";
        Assert.Null(Read(projection, profile));
    }

    private static IReadOnlyList<VerifiedOriginTremorsense>? Read(JsonNode view, JsonNode profile) =>
        VerifiedOriginTremorsenseReader.Read(JsonSerializer.SerializeToElement(view), profile.ToJsonString());

    private static (JsonNode Projection, JsonNode Profile) Fixture(string activation)
    {
        var passive = activation == "passive";
        var effect = new JsonObject
        {
            ["sense"] = "tremorsense", ["activation"] = activation,
            ["rangeFeet"] = passive ? JsonValue.Create(60) : null,
            ["requiresSharedContact"] = passive ? new JsonArray("stone") : null,
            ["durationMinutes"] = passive ? null : JsonValue.Create(10)
        };
        var grant = new JsonObject
        {
            ["id"] = "grant:tremor",
            ["identity"] = JsonNode.Parse("""{"kind":1,"mechanicalDefinitionId":"trait.stonebound-tremorsense","occurrence":{"source":{"kind":0,"id":"species.dwarf"},"occurrencePath":"/traits/0"}}"""),
            ["effectiveValue"] = effect.DeepClone(),
            ["parameters"] = passive ? null : JsonNode.Parse("""{"subTrait":{"rangeFeet":60,"contactMaterials":["stone"]}}""")
        };
        var configuration = new JsonObject { ["inherentGrants"] = new JsonArray(grant) };
        return (new JsonObject
        {
            ["status"] = "resolved", ["previewOnly"] = true, ["unresolvedReasons"] = new JsonArray(),
            ["senses"] = new JsonArray(new JsonObject
            {
                ["grantId"] = "grant:tremor", ["definitionId"] = "trait.stonebound-tremorsense",
                ["sourceId"] = "species.dwarf", ["occurrencePath"] = "/traits/0",
                ["rangeFeet"] = 60, ["activation"] = activation,
                ["completeEffect"] = effect, ["requiresSharedContact"] = passive ? new JsonArray("stone") : null,
                ["contactMaterials"] = passive ? null : new JsonArray("stone"),
                ["durationMinutes"] = passive ? null : JsonValue.Create(10),
                ["usesFormula"] = passive ? null : JsonValue.Create("proficiency-bonus"),
                ["recharge"] = passive ? null : JsonValue.Create("long-rest"),
                ["resourcePoolOwnerGrantId"] = passive ? null : JsonValue.Create("grant:tremor")
            })
        }, new JsonObject { ["underlying"] = configuration, ["current"] = configuration.DeepClone() });
    }
}
