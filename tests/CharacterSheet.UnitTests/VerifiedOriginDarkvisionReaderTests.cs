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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RequiresVerifiedLevelAndRetainsBothSourcesWhenExtending(bool hasBase)
    {
        var (view, profile) = CavernousFixture(hasBase);
        Assert.Null(Read(view, profile));
        Assert.Null(Read(view, profile, 3));
        var vision = Assert.IsType<VerifiedOriginDarkvision>(Read(view, profile, 4));
        Assert.Equal(hasBase ? 120 : 60, vision.RangeFeet);
        Assert.Equal(hasBase, vision.RequiresSunlightSensitivity);
        Assert.Equal(hasBase, vision.ExtensionSource is not null);
    }

    [Theory]
    [InlineData("range")]
    [InlineData("level")]
    [InlineData("occurrence")]
    [InlineData("effect")]
    [InlineData("duplicate")]
    public void RejectsMismatchedOrDuplicatedLevelGatedGrant(string mismatch)
    {
        var (view, profile) = CavernousFixture(false);
        var vision = view["darkvision"]!;
        var extension = vision["extensions"]![0]!;
        var grants = profile["underlying"]!["inherentGrants"]!.AsArray();
        switch (mismatch)
        {
            case "range": vision["rangeFeet"] = 120; break;
            case "level": extension["requiredCharacterLevel"] = 3; break;
            case "occurrence": extension["occurrencePath"] = "/wrong"; break;
            case "effect":
                extension["standaloneRangeFeet"] = 40;
                extension["completeEffect"]!["rangeFeet"] = 40;
                vision["rangeFeet"] = 40;
                break;
            case "duplicate": grants.Add(grants[0]!.DeepClone()); break;
        }
        profile["current"] = profile["underlying"]!.DeepClone();
        Assert.Null(Read(view, profile, 4));
    }

    private static (JsonNode View, JsonNode Profile) CavernousFixture(bool hasBase)
    {
        var (view, profile) = Fixture(hasBase ? 120 : 60, hasBase);
        var grants = profile["underlying"]!["inherentGrants"]!.AsArray();
        var vision = view["darkvision"]!;
        var effect = JsonNode.Parse("""
            {"sense":"darkvision","rangeFeet":60,"addToExistingDarkvisionFeet":60,
             "requiredCharacterLevel":4,"stacking":"once-per-feature"}
            """)!;
        var trait = JsonNode.Parse("""
            {"id":"grant:cavernous","identity":{"kind":1,"mechanicalDefinitionId":"trait.cavernous-sight",
             "occurrence":{"source":{"kind":0,"id":"ancestry.goliath.stone"},"occurrencePath":"/traits/0"}}}
            """)!;
        trait["effectiveValue"] = effect.DeepClone();
        if (hasBase) grants[0]!["effectiveValue"] = 60;
        else
        {
            grants.Clear();
            vision["grantId"] = "grant:cavernous";
            vision["sourceId"] = "ancestry.goliath.stone";
            vision["occurrencePath"] = "/traits/0";
        }
        grants.Add(trait);
        profile["current"] = profile["underlying"]!.DeepClone();
        vision["baseRangeFeet"] = hasBase ? 60 : 0;
        vision["extensions"] = new JsonArray(new JsonObject
        {
            ["addedRangeFeet"] = 60, ["standaloneRangeFeet"] = 60, ["requiredCharacterLevel"] = 4,
            ["grantId"] = "grant:cavernous", ["sourceId"] = "ancestry.goliath.stone",
            ["occurrencePath"] = "/traits/0", ["completeEffect"] = effect
        });
        return (view, profile);
    }

    private static VerifiedOriginDarkvision? Read(JsonNode view, JsonNode profile, int? level = null) =>
        VerifiedOriginDarkvisionReader.Read(JsonSerializer.SerializeToElement(view), profile.ToJsonString(), level);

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
