using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the cheap recipe level does to every stage-built block and to the grid bills: construction stock halves
/// rounding half up, a drawn part, casting, machined part or assembly keeps its count.</summary>
[Collection(SharedIiex.Name)]
public class CheapLevelBillTests(SharedIiex shared) {
  private TestWorld World => shared.World;

  private static IEnumerable<Block> StageBuilt(TestWorld world) =>
    world.World.Blocks.Where(b =>
      b?.Code?.Domain == "iiex"
      && b.BlockEntityBehaviors?.Any(x => x.Name == "ExRightClickConstructable")
        == true
    );

  private static JArray Stages(Block block) =>
    (JArray)
      block
        .BlockEntityBehaviors.First(b => b.Name == "ExRightClickConstructable")
        .properties.Token["stages"]!;

  private static string Key(JToken requirement) =>
    (string?)requirement["name"] ?? (string)requirement["code"]!;

  // Every stage requirement of every stage-built block: block code, stage, key and quantity.
  private static List<(
    string Block,
    int Stage,
    string Key,
    int Quantity
  )> Requirements(TestWorld world) {
    var all = new List<(string, int, string, int)>();
    foreach (Block block in StageBuilt(world)) {
      JArray stages = Stages(block);
      for (int i = 0; i < stages.Count; i++)
        foreach (
          JToken req in (stages[i]["requireStacks"] as JArray) ?? new JArray()
        )
          all.Add((block.Code.ToString(), i, Key(req), (int)req["quantity"]!));
    }
    return all;
  }

  private static int Expected(string key, int normal) =>
    IiexRecipeConfig.ScalesAtDerivedLevel(key)
      ? Math.Max(1, (normal + 1) / 2)
      : normal;

  // Fails when a block raised by construction stages has no RCC row in the cost catalogue, so the cheap level leaves its
  // stock whole; a new stage-built block must be given a row.
  [Fact]
  public void Every_stage_built_block_has_a_cheap_row() {
    List<AssetLocation> rows =
    [
      .. IiexRecipeConfig
        .DefaultCatalogue()
        .Values.Where(e => e.Type == "rcc")
        .Select(e => new AssetLocation(e.Match)),
    ];
    List<Block> blocks = [.. StageBuilt(World)];
    Assert.NotEmpty(blocks);

    Assert.Empty(
      blocks
        .Where(b => !rows.Any(r => WildcardUtil.Match(r, b.Code)))
        .Select(b => b.Code.ToString())
    );
  }

  // Fails when a stage requirement of any stage-built block is not at its cheap count: construction stock the page's rule halves,
  // a part its normal count, in every variant of a block a row matches.
  [Fact]
  public void Cheap_scales_the_stock_of_every_stage_and_keeps_its_parts() {
    var normal = Requirements(World);
    List<(string Block, int Stage, string Key, int Quantity)> cheap;
    using (new CheapLevel(World))
      cheap = Requirements(World);

    Assert.Equal(normal.Count, cheap.Count);
    List<string> wrong =
    [
      .. normal
        .Zip(cheap, (n, c) => (n, c))
        .Where(p => p.c.Quantity != Expected(p.n.Key, p.n.Quantity))
        .Select(p =>
          $"{p.n.Block} stage {p.n.Stage} {p.n.Key}: {p.n.Quantity} -> {p.c.Quantity}, expected {Expected(p.n.Key, p.n.Quantity)}"
        ),
    ];
    Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(20)));
    Assert.Contains(normal, r => IiexRecipeConfig.ScalesAtDerivedLevel(r.Key));
    Assert.Contains(normal, r => !IiexRecipeConfig.ScalesAtDerivedLevel(r.Key));
  }

  private static JToken Lathe(Block block, int stage, string key) =>
    ((JArray)Stages(block)[stage]["requireStacks"]!).Single(r => Key(r) == key);

  // Fails when the cheap level rounds a half to even: the lathe's saddle stage takes nine rods, which cheap makes five, and
  // its spindle stage seven, which cheap makes four.
  [Fact]
  public void Cheap_rounds_a_half_up() {
    Block lathe = World.World.GetBlock(
      new AssetLocation("iiex:forming-lathe-n")
    );
    Assert.Equal(
      9,
      (int)Lathe(lathe, 4, "iiex:rcc-ingredient-rod")["quantity"]!
    );
    Assert.Equal(
      7,
      (int)Lathe(lathe, 1, "iiex:rcc-ingredient-rod")["quantity"]!
    );

    using (new CheapLevel(World)) {
      Assert.Equal(
        5,
        (int)Lathe(lathe, 4, "iiex:rcc-ingredient-rod")["quantity"]!
      );
      Assert.Equal(
        4,
        (int)Lathe(lathe, 1, "iiex:rcc-ingredient-rod")["quantity"]!
      );
    }
  }

  // Fails when a costed recipe hands back a part (or anything off the stock list): a returned stack count always scales
  // at the cheap level, so it would return half of a part the join took whole.
  [Fact]
  public void Every_returned_stack_of_a_costed_recipe_is_stock() {
    List<AssetLocation> outputs =
    [
      .. IiexRecipeConfig
        .DefaultCatalogue()
        .Values.Where(e => e.Type == "grid")
        .Select(e => new AssetLocation(e.Match)),
    ];

    List<string> returned =
    [
      .. World
        .World.GridRecipes.Where(r =>
          r.Output?.Code is { } code
          && outputs.Any(o => WildcardUtil.Match(o, code))
        )
        .SelectMany(r => r.ResolvedIngredients ?? [])
        .Where(i => i?.ReturnedStack?.Code != null)
        .Select(i => i.ReturnedStack.Code.ToString())
        .Where(code => !IiexRecipeConfig.ScalesAtDerivedLevel(code))
        .Distinct(),
    ];

    Assert.Empty(returned);
  }

  private int Bill(string output, string ingredient) =>
    World
      .World.GridRecipes.Where(r =>
        r.Output?.Code?.ToString().StartsWith(output) == true
      )
      .SelectMany(r => r.ResolvedIngredients ?? [])
      .Where(i => i?.Code?.ToString() == ingredient)
      .Select(i => i.Quantity)
      .Distinct()
      .Single();

  // Fails when a casting or machined part in a grid bill is scaled at cheap: the lathe's five bed sections stay five and the
  // flywheel's two standards stay two, while the bolts beside them halve.
  [Fact]
  public void Cheap_keeps_a_drawn_part_at_its_normal_count_in_a_bill() {
    Assert.Equal(5, Bill("iiex:forming-lathe-", "iiex:lathe-bedsection"));
    Assert.Equal(
      2,
      Bill("iiex:mpenergy-flywheel-normal-", "iiex:cast-flywheel-standardsole")
    );
    int bolts = Bill("iiex:forming-lathe-", "iiex:bolt");

    using var cheap = new CheapLevel(World);

    Assert.Equal(5, Bill("iiex:forming-lathe-", "iiex:lathe-bedsection"));
    Assert.Equal(
      2,
      Bill("iiex:mpenergy-flywheel-normal-", "iiex:cast-flywheel-standardsole")
    );
    Assert.Equal(
      Math.Max(1, (bolts + 1) / 2),
      Bill("iiex:forming-lathe-", "iiex:bolt")
    );
  }
}

/// <summary>Which ingredient codes and stage requirement names the cheap level scales.</summary>
public class CheapStockListTests {
  // Fails when the stock list loses construction stock or gains a part: a plate, rod, nail, plank, brick, bolt and an RCC
  // stock name scale, a casting, a machined part, a chain and a riveted pipe segment do not.
  [Theory]
  [InlineData("iiex:bolt", true)]
  [InlineData("game:rod-iron", true)]
  [InlineData("game:metalnailsandstrips-iron", true)]
  [InlineData("game:plank-oak", true)]
  [InlineData("game:burnedbrick-red", true)]
  [InlineData("iiex:bolt", true)]
  [InlineData("iiex:rcc-ingredient-rod", true)]
  [InlineData("iiex:lathe-bedsection", false)]
  [InlineData("iiex:cast-flywheel-standardsole", false)]
  [InlineData("iiex:castplate-casing", false)]
  [InlineData("iiex:turnedrod-iron", false)]
  [InlineData("iiex:chain-iron", false)]
  [InlineData("iiex:pipe-riveted-straight-ns", false)]
  [InlineData("iiex:rcc-ingredient-lathesaddle", false)]
  public void The_stock_list_names_stock_and_no_part(string key, bool scales) =>
    Assert.Equal(scales, IiexRecipeConfig.ScalesAtDerivedLevel(key));
}
