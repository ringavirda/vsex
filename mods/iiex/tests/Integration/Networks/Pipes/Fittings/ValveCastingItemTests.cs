using System;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The riveted valve's two castings and the cast valve's body: their defs, patterns and computed views, the views dumped for extools'
/// <c>item-views</c> when <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class ValveCastingItemTests(SharedIiex shared) {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(CastPartItemDefinitions).Assembly;

  private readonly TestWorld _world = shared.World;

  private static ExItemDef Def(string code) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code);

  // Fails when a casting is worth other than its drawing measures, wears another shape, or its pattern casts another
  // item or amount.
  [Theory]
  [InlineData("cast-valve-frame", "castvalveframe", "smallflask", 373)]
  [InlineData("cast-valve-gate", "castvalvegate", "smallflask", 42)]
  [InlineData("castvalvebody-main", "castvalvebodymain", "pitflask", 1280)]
  public void Each_valve_casting_is_worth_what_its_pattern_pours(
    string code,
    string pattern,
    string flask,
    int units
  ) {
    JToken def = Def(code).ToJson();
    Assert.Equal(units, (int)def["attributes"]!["materialUnits"]!);
    Assert.Equal($"iiex:item/{code}", (string)def["shape"]!["base"]!);
    Assert.True(
      File.Exists(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "item", $"{code}.json")
      ),
      $"{code} has no shape file"
    );

    MoldSpec spec = CastingJobSeeds.For(pattern, flask);
    Assert.Equal($"iiex:{code}", spec.Output.Code.ToString());
    Assert.Equal(units, spec.Capacity);
  }

  // Fails when a stage of the cast valve body is worth other than its drawing measures, melts otherwise or wears another shape.
  [Theory]
  [InlineData("castvalvebody-main", 511.4, 1280)]
  [InlineData("castvalvebody-main-turned", 508.1, 1270)]
  public void Each_cast_valve_body_holds_its_drawn_units(
    string code,
    double voxels,
    int units
  ) {
    JToken def = Def(code).ToJson();

    Assert.Equal(units, (int)def["attributes"]!["materialUnits"]!);
    Assert.Equal(1150, (int)def["combustibleProps"]!["meltingPoint"]!);
    Assert.Equal($"iiex:item/{code}", (string)def["shape"]!["base"]!);
    Assert.InRange(units / (voxels * 2.5), 0.99, 1.01);
  }

  // Fails when a valve pattern is carved from another diagram than the fittings one.
  [Theory]
  [InlineData("castvalveframe")]
  [InlineData("castvalvegate")]
  [InlineData("castvalvebodymain")]
  public void Each_valve_pattern_carves_from_the_fittings_diagram(
    string pattern
  ) {
    JToken recipe = DefinitionGoldens
      .Collect("iiex", Iiex)
      .Single(d => d.Location.Path == "recipes/grid/pattern.json")
      .ToJson()
      .Single(r => (string)r["output"]!["code"]! == $"iiex:pattern-{pattern}");

    Assert.Equal(
      "iiex:diagram-pipe-fittings",
      (string)recipe["attributes"]!["diagram"]!
    );
  }

  // Fails when a casting or its pattern is undefined, computes no views, or is not written to the dump folder.
  [Theory]
  [InlineData("iiex:cast-valve-frame")]
  [InlineData("iiex:cast-valve-gate")]
  [InlineData("iiex:pattern-castvalveframe")]
  [InlineData("iiex:pattern-castvalvegate")]
  [InlineData("iiex:castvalvebody-main")]
  [InlineData("iiex:castvalvebody-main-turned")]
  [InlineData("iiex:pattern-castvalvebodymain")]
  public void Each_valve_casting_item_computes_its_views(string code) {
    CollectibleObject item = _world.World.GetItem(new AssetLocation(code));
    Assert.True(item.Id != 0, $"{code} is not defined");
    ItemViewSet? computed = ItemViews.Compute(_world.Api, item);
    Assert.True(computed != null, $"{code} computed no views");
    ItemViewSet views = computed! with {
      Gui = item.GuiTransform,
      TpHand = item.TpHandTransform,
      Ground = item.GroundTransform,
    };
    string? path = ViewDump.Write(_world, "", code, item, views);
    Assert.True(
      path != null
        || Environment.GetEnvironmentVariable(ViewDump.DefaultVariable)
          is not { Length: > 0 },
      $"{code} was not written"
    );
  }
}
