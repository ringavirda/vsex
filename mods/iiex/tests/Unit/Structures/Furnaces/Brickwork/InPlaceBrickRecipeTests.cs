using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hooped and banded bricks are made in place with a hoop or a band on a built stack; the bench crafts only the banded door corners, the cupola hat and the puddling furnace's hearth, firebox, roof and damper.</summary>
public class InPlaceBrickRecipeTests {
  private static IEnumerable<string> Outputs(
    IEnumerable<ExRecipeDef> definitions
  ) =>
    definitions
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Select(r => (string)r["output"]!["code"]!);

  private static string[] AllOutputs() =>
    [
      .. Outputs(HoopedBrickRecipeDefinitions.Definitions("iiex")),
      .. Outputs(BandedBrickRecipeDefinitions.Definitions("iiex")),
      .. Outputs(FurnaceRecipeDefinitions.Definitions("iiex")),
    ];

  [Fact]
  // Fails when a grid recipe outputs a hooped brick or a banded face, corner, end or plain brick.
  public void No_grid_recipe_outputs_a_hooped_brick_or_a_banded_face() =>
    Assert.DoesNotContain(
      AllOutputs(),
      code =>
        code.StartsWith("iiex:hoopedbrick-")
        || code.StartsWith("iiex:bandedbrick-face-")
        || code.StartsWith("iiex:bandedbrick-corner-")
        || code.StartsWith("iiex:bandedbrick-end-")
        || code.StartsWith("iiex:bandedbrick-plain-")
    );

  [Theory]
  [InlineData("iiex:bandedbrick-cornerleft-tier1-n")]
  [InlineData("iiex:bandedbrick-cornerright-tier3-n")]
  [InlineData("iiex:cupolahat")]
  [InlineData("iiex:furnace-puddlingfirebox-n")]
  [InlineData("iiex:furnace-puddlingroof-n")]
  [InlineData("iiex:furnace-puddlingtop-n")]
  [InlineData("iiex:furnace-puddlinghearth-n")]
  // Fails when the door corners, the cupola hat or a puddling furnace part lose their bench recipe.
  public void The_bench_keeps_what_no_pick_gives(string code) =>
    Assert.Contains(code, AllOutputs());
}
