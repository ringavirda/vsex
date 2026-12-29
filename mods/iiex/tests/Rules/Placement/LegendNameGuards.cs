using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The missing-blocks report has a name for every legend of an iiex structure: a block of
/// the loaded game it matches, or the legend's lang key.</summary>
[Collection(SharedIiex.Name)]
public class LegendNameGuards {
  [Fact]
  public void Every_structure_legend_names_a_block_or_a_lang_key() {
    string[] legends =
    [
      .. DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExBlockDef>()
        .Select(d => d.ToJson()["attributes"]?["multiblockStructure"])
        .OfType<JObject>()
        .SelectMany(layout => ((JObject)layout["blockNumbers"]!).Properties())
        .Select(p => p.Name)
        .Distinct()
        .Order(StringComparer.Ordinal),
    ];
    Assert.Contains(IiexCodes.PuddlingRing, legends);
    JObject lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Mod("iiex"), "assets", "iiex", "lang", "en.json")
      )
    );
    TestWorld world = SharedIiex.Get();

    // The game registers air as a block; a harness world answers it by id alone.
    Assert.Empty(
      Unnamed(
        Premise
          .NotEmpty(legends, "iiex structure legends")
          .Except([VanillaCodes.Air]),
        world.World,
        lang
      )
    );
  }

  // Fails when LegendBlock takes the filler as any block, where the pull's code also takes one.
  [Fact]
  public void The_pull_is_named_by_itself() {
    TestWorld world = SharedIiex.Get();
    Assert.Equal(
      "iiex:furnace-puddlingpull-n",
      BlockEntityMultiblockStructure
        .LegendBlock(world.World, new AssetLocation(IiexCodes.PuddlingPull))
        ?.Code.ToString()
    );
  }

  public static List<string> Unnamed(
    IEnumerable<string> legends,
    IWorldAccessor world,
    JObject lang
  ) =>
    [
      .. legends.Where(legend =>
      {
        var wanted = new AssetLocation(legend);
        return BlockEntityMultiblockStructure.LegendBlock(world, wanted) == null
          && !lang.ContainsKey(
            BlockEntityMultiblockStructure.LegendLangKey("iiex", wanted)[
              "iiex:".Length..
            ]
          );
      }),
    ];

  [Fact]
  [PlantedDefect(typeof(LegendNameGuards), nameof(Unnamed))]
  public void A_legend_with_neither_a_block_nor_a_lang_key_is_reported() {
    TestWorld world = SharedIiex.Get();

    Assert.Equal(
      ["*:@(nothing-a|nothing-b)"],
      Unnamed(
        ["*:@(nothing-a|nothing-b)", "game:keyed-*", IiexCodes.PuddlingRing],
        world.World,
        new JObject { ["structure-legend-keyed"] = "Keyed" }
      )
    );
  }

  // Fails when a broad legend (any brick of a group, any pipe passthrough) loses its lang entry in a language:
  // the missing-blocks list then names the first brick or colour its pattern lists.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void A_broad_legend_has_a_lang_entry_in_every_language(string language) {
    JObject lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "assets",
          "iiex",
          "lang",
          $"{language}.json"
        )
      )
    );

    Assert.Empty(
      new[]
      {
        IiexCodes.Lining,
        IiexCodes.Stack,
        IiexCodes.StackFill,
        IiexCodes.CupolaLining,
        IiexCodes.Hooped,
        IiexCodes.PipePassthroughAny,
      }.Where(code =>
        !lang.ContainsKey(
          BlockEntityMultiblockStructure.LegendLangKey(
            "iiex",
            new AssetLocation(code)
          )["iiex:".Length..]
        )
      )
    );
  }

  // Fails when a legend names a better brick than its minimum in the missing-blocks list: the pattern's
  // alternatives reordered, tier 3 or tier 1 first in StackFootBrick, StackFootWall or StackFootFloor.
  [Theory]
  [InlineData(IiexCodes.PuddlingRing, "iiex:hoopedbrick-thin-red-n")]
  [InlineData(IiexCodes.StackFootBrick, "game:claybricks-good-fire")]
  [InlineData(IiexCodes.StackFootWall, "game:claybricks-good-fire")]
  [InlineData(IiexCodes.StackFootFloor, "game:claybricks-good-fire")]
  public void A_puddling_legend_is_named_by_its_plain_brick(
    string legend,
    string block
  ) {
    TestWorld world = SharedIiex.Get();

    Assert.Equal(
      block,
      BlockEntityMultiblockStructure
        .LegendBlock(world.World, new AssetLocation(legend))
        ?.Code.ToString()
    );
  }
}
