using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Every block type that is not opaque on every side sets its light absorption, so the game's default of 99 never
/// stops light passing through a cell the block does not fill.
/// </summary>
public class LightAbsorptionGuards {
  private const string Domain = "iiex";
  private static readonly Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  private static readonly string[] FaceKeys =
  [
    "sideopaque",
    "sideSolidOpaqueAo",
  ];

  /// <summary>True when the block leaves a face non-opaque, in <c>sideopaque</c>, <c>sideSolidOpaqueAo</c> or any
  /// <c>ByType</c> entry of either, and sets neither <c>lightAbsorption</c> nor <c>lightAbsorptionByType</c>. A block
  /// with neither key is opaque.</summary>
  public static bool Missing(JObject block) =>
    FaceKeys.Any(key =>
      FaceOpen(block[key])
      || (
        block[key + "ByType"] is JObject byType
        && byType.Properties().Any(p => FaceOpen(p.Value))
      )
    )
    && block["lightAbsorption"] == null
    && block["lightAbsorptionByType"] == null;

  private static bool FaceOpen(JToken? faces) =>
    faces is JObject map && map.Properties().Any(p => (bool?)p.Value == false);

  // Fails when a golden-covered block type drops its LightAbsorption call while its sides stay non-opaque.
  [Fact]
  public void A_block_not_opaque_on_every_side_sets_its_light_absorption() {
    var findings = new List<string>();
    foreach (
      ExBlockDef def in Premise.NotEmpty(
        DefinitionGoldens.Collect(Domain, Mod).OfType<ExBlockDef>(),
        "iiex block defs"
      )
    )
      if (Missing(def.ToJson()))
        findings.Add(DefinitionGoldens.RelativePath(def));
    Assert.True(
      findings.Count == 0,
      "block types not opaque on every side without lightAbsorption: "
        + string.Join(", ", findings)
    );
  }

  // Fails when Missing ignores a single open face, either key, the per-type maps, or a set absorption.
  [Fact]
  [PlantedDefect(typeof(LightAbsorptionGuards), nameof(Missing))]
  public void A_block_with_an_open_face_and_no_absorption_is_found() {
    Assert.True(Missing(JObject.Parse("{\"sideopaque\":{\"all\":false}}")));
    Assert.True(
      Missing(JObject.Parse("{\"sideopaque\":{\"all\":true,\"up\":false}}"))
    );
    Assert.True(
      Missing(JObject.Parse("{\"sideopaqueByType\":{\"*-n\":{\"all\":false}}}"))
    );
    Assert.False(
      Missing(
        JObject.Parse("{\"sideopaque\":{\"all\":false},\"lightAbsorption\":0}")
      )
    );
    Assert.False(
      Missing(
        JObject.Parse(
          "{\"sideopaque\":{\"all\":false},\"lightAbsorptionByType\":{\"*\":0}}"
        )
      )
    );
    Assert.True(
      Missing(
        JObject.Parse(
          "{\"sideSolidOpaqueAoByType\":{\"*-n\":{\"all\":false,\"up\":true}}}"
        )
      )
    );
    Assert.False(Missing(JObject.Parse("{\"sideopaque\":{\"all\":true}}")));
    Assert.False(Missing(JObject.Parse("{}")));
  }
}
