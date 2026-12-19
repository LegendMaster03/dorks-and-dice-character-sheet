using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using Xunit;

namespace CharacterSheet.UnitTests;

public sealed class CommittedOriginPresentationReplayTests
{
    private static JsonObject Profile()
    {
        var origin = JsonNode.Parse("""
        {"id":"origin:qa","proposalId":"qa","underlying":{"speciesId":"species.tiefling","inherentGrants":[
          {"id":"grant:resistance","sourceCandidateIds":["source:1"],
           "identity":{"kind":1,"mechanicalDefinitionId":"trait.damage-type-resistance",
             "occurrence":{"source":{"kind":0,"id":"ancestry.tiefling.infernal"},"occurrencePath":"/traits/0"}},
           "parameters":{"damageType":"fire"},"authorization":{"adjudication":0},
           "effectiveValue":{"id":"damage-type-resistance","description":"Fire resistance.",
             "damageResistance":{"percent":50,"damageTypeFrom":"selected-dragonborn-leaf"},
             "originBindings":{"damageType":{"lookup":"nearest","sourceField":"damageType"}}}},
          {"id":"grant:presence","sourceCandidateIds":["source:2"],
           "identity":{"kind":1,"mechanicalDefinitionId":"trait.otherworldly-presence",
             "occurrence":{"source":{"kind":0,"id":"species.tiefling"},"occurrencePath":"/traits/1"}},
           "parameters":{"spellcastingAbility":"charisma"},"authorization":{"adjudication":0},
           "effectiveValue":{"id":"otherworldly-presence","name":"Otherworldly Presence",
             "description":"Know Thaumaturgy at character level 1 and cast it at will.",
             "spell":"thaumaturgy","level":1,"atWill":true,
             "spellcastingAbilityFrom":"selected-tiefling-ancestry",
             "originBindings":{"spellcastingAbility":{"lookup":"manifested-intrinsic",
               "intrinsicSlot":"spellcastingAbility","scope":"descendant"}}}},
          {"id":"grant:walking-speed","identity":{"kind":0,"mechanicalDefinitionId":"species.tiefling#/walkingSpeedFeet"},
           "effectiveValue":30}]},"history":[{"id":"construction:qa","stage":2}],"independentGrants":[]}
        """)!.AsObject();
        CopyUnderlying(origin);
        return origin;
    }

    private static void CopyUnderlying(JsonObject profile) =>
        profile["current"] = profile["underlying"]!.DeepClone();

    private static JsonObject CurrentEncoding()
    {
        var fresh = Profile();
        var grants = fresh["underlying"]!["inherentGrants"]!;
        var resistance = grants[0]!["effectiveValue"]!;
        resistance["name"] = "Damage Type Resistance";
        resistance["description"] = "You have {damageResistance.percent}% resistance to {damageResistance.damageType} damage.";
        resistance["damageResistance"]!["damageTypeFrom"] = "damageType";
        var presence = grants[1]!["effectiveValue"]!;
        presence["description"] = "Know Thaumaturgy at character level {level} and cast it at will.";
        presence["spellcastingAbilityFrom"] = "spellcastingAbility";
        CopyUnderlying(fresh);
        return fresh;
    }

    private static bool Matches(JsonNode saved, JsonNode replay) =>
        CommittedOriginPresentationReplay.Matches(JsonSerializer.SerializeToElement(saved),
            JsonSerializer.SerializeToElement(replay));

    [Fact]
    public void AcceptsOnlyEquivalentPresentationAndBindingAliases()
    {
        var saved = Profile();
        var replay = CurrentEncoding();
        Assert.False(JsonNode.DeepEquals(saved, replay));
        Assert.True(Matches(saved, replay));
        Assert.Equal("selected-dragonborn-leaf",
            saved["underlying"]!["inherentGrants"]![0]!["effectiveValue"]!["damageResistance"]!["damageTypeFrom"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("damage")]
    [InlineData("binding")]
    [InlineData("type")]
    [InlineData("ability")]
    [InlineData("spell-level")]
    [InlineData("speed")]
    [InlineData("scope")]
    [InlineData("source")]
    [InlineData("receipt")]
    public void MechanicalChangesAndDifferentAuthorityRemainMismatches(string change)
    {
        var saved = Profile();
        var replay = CurrentEncoding();
        var grants = replay["underlying"]!["inherentGrants"]!;
        switch (change)
        {
            case "damage": grants[0]!["effectiveValue"]!["damageResistance"]!["percent"] = 100; break;
            case "binding": grants[0]!["effectiveValue"]!["damageResistance"]!["damageTypeFrom"] = "unexpected"; break;
            case "type": grants[0]!["parameters"]!["damageType"] = "cold"; break;
            case "ability": grants[1]!["parameters"]!["spellcastingAbility"] = "wisdom"; break;
            case "spell-level": grants[1]!["effectiveValue"]!["level"] = 2; break;
            case "speed": grants[2]!["effectiveValue"] = 35; break;
            case "scope": grants[1]!["effectiveValue"]!["originBindings"]!["spellcastingAbility"]!["scope"] = "source"; break;
            case "source": grants[0]!["identity"]!["occurrence"]!["source"]!["id"] = "another-source"; break;
            case "receipt": replay["history"]![0]!["id"] = "construction:different"; break;
        }
        CopyUnderlying(replay);
        Assert.False(Matches(saved, replay));
    }

    [Fact]
    public void DoesNotAcceptDifferentUnderlyingAndCurrentForm()
    {
        var replay = CurrentEncoding();
        replay["current"]!["inherentGrants"]![2]!["effectiveValue"] = 60;
        Assert.False(Matches(Profile(), replay));
    }
}
