using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;

namespace CharacterSheet.UnitTests;

public sealed class VerifiedOriginDarkvisionReaderTests
{
    [Theory]
    [InlineData(60, false)]
    [InlineData(120, true)]
    public void KeepsNativeRangeAndAuthoredSensitivity(int range, bool sensitive)
    {
        var (view, profile) = Fixture(range, sensitive);
        var actual = Assert.IsType<VerifiedOriginDarkvision>(Read(view, profile));
        Assert.Equal(range, actual.RangeFeet);
        Assert.Equal(sensitive, actual.RequiresSunlightSensitivity);
    }

    [Fact]
    public void RejectsUnprovenRangeDuplicateGrantAndTemporaryForm()
    {
        var (view, profile) = Fixture(60, false);
        view["darkvision"]!["baseRangeFeet"] = 90;
        view["darkvision"]!["rangeFeet"] = 90;
        Assert.Null(Read(view, profile));
        (view, profile) = Fixture(60, false);
        var baseline = profile["underlying"]!["inherentGrants"]!.AsArray();
        baseline.Add(baseline[0]!.DeepClone());
        Assert.Null(Read(view, profile));
        profile["current"] = profile["underlying"]!.DeepClone();
        Assert.Null(Read(view, profile));
        (view, profile) = Fixture(120, false);
        Assert.Null(Read(view, profile));
    }

    private static VerifiedOriginDarkvision? Read(JsonNode view, JsonNode profile) =>
        VerifiedOriginDarkvisionReader.Read(JsonSerializer.SerializeToElement(view), profile.ToJsonString());

    private static (JsonNode View, JsonNode Profile) Fixture(int range, bool sensitive)
    {
        var grant = JsonNode.Parse("""{"id":"grant:vision","identity":{"kind":0,"intrinsicSlotId":"darkvisionFeet","occurrence":{"source":{"kind":0,"id":"species.fixture"},"occurrencePath":"/darkvisionFeet"}}}""")!;
        grant["effectiveValue"] = range;
        var config = new JsonObject { ["inherentGrants"] = new JsonArray(grant) };
        return (new JsonObject
        {
            ["status"] = "resolved", ["previewOnly"] = true, ["unresolvedReasons"] = new JsonArray(),
            ["innateSensitivityThresholdFeet"] = 60,
            ["darkvision"] = new JsonObject
            {
                ["rangeFeet"] = range, ["baseRangeFeet"] = range, ["extensions"] = new JsonArray(),
                ["grantId"] = "grant:vision", ["sourceId"] = "species.fixture", ["occurrencePath"] = "/darkvisionFeet"
            },
            ["requiredSunlightSensitivity"] = sensitive ? JsonNode.Parse("""
                {"traitDefinitionId":"trait.sunlight-sensitivity","conditionId":"condition.dazzled",
                "trigger":"direct-unprotected-sunlight","end":"remove-exposure-or-use-effective-protection"}
                """) : null
        }, new JsonObject { ["underlying"] = config, ["current"] = config.DeepClone() });
    }
}
