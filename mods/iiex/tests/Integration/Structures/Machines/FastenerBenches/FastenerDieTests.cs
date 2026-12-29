using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bolt die and the rivet die as shipped, run at the riveter.</summary>
public class FastenerDieTests {
  private const string SmallSquare = "iiex:smallsquare";
  private const string StockSmallSquare = "iiex:stock-smallsquare";

  // Shaft speed (rad/s) at which one 4 pi stroke takes 3 s, a thousandth over to clear the last tick.
  private const float StrokeSpeed = 4f * MathF.PI / 3f * 1.001f;

  private const string BoltBlank = "iiex:boltblank";
  private const string HeadingRod = "iiex:headingrod";
  private const string Rivet = "iiex:rivet";

  private const float VanillaBundleUnits = 25f;

  private static ItemStack ShippedDie(TestWorld world, string variant) =>
    new(world.RegisterItem($"iiex:die-{variant}"));

  private static (TestWorld World, BlockEntityFastenerBench Bench) Riveter(
    string variant
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    foreach (
      string code in new[]
      {
        SmallSquare,
        StockSmallSquare,
        BoltBlank,
        HeadingRod,
        Rivet,
      }
    )
      world.RegisterItem(code);
    Block block = TestBlocks.Configure(
      new BlockFastenerBench {
        Attributes = ShippedAttributes.Bench(BlockFastenerBench.Riveter),
      },
      "iiex:forming-riveter-w",
      1,
      ("type", BlockFastenerBench.Riveter),
      ("orientation", "w")
    );
    var pos = new BlockPos(0, 1, 0);
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(pos, block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    MpRunSeed.TurnBench(world, pos, StrokeSpeed, 100_000f);
    Assert.True(bench.TryFitDie(ShippedDie(world, variant), out _));
    return (world, bench);
  }

  private static ItemStack Stack(TestWorld world, string code) =>
    new(world.GetItem(new AssetLocation(code))!);

  private static void Advance(BlockEntityFastenerBench bench, float seconds) {
    for (float t = 0; t < seconds; t += 0.25f)
      bench.AdvanceStroke(0.25f);
  }

  // Fails when the bolt die's strokes move off four: with twelve the blanks are still under the press after the fourth.
  [Fact]
  public void Bolt_die_heads_a_small_square_into_a_blank_bundle_in_four_strokes() {
    var (world, bench) = Riveter("bolt");
    Assert.True(bench.TryPress(Stack(world, SmallSquare)).Accepted);

    Advance(bench, 3 * 3f);
    Assert.True(bench.IsStroking);
    Assert.Null(bench.Bin);

    Advance(bench, 3f);
    Assert.False(bench.IsStroking);
    Assert.Equal(BoltBlank, bench.Bin!.Collectible.Code.ToString());
    Assert.Equal(1, bench.Bin.StackSize);
  }

  // Fails when the bolt die has no job for the small square the hollow fire hands back as stock, or draws it as the
  // rivet blank (mutants: the bolt die's second input dropped; ShownGroups testing the first code part).
  [Fact]
  public void Bolt_die_heads_a_small_square_taken_from_the_fire_and_draws_a_square() {
    var (world, bench) = Riveter("bolt");

    Assert.True(bench.TryPress(Stack(world, StockSmallSquare)).Accepted);

    Assert.Contains("PieceSquare/Square", bench.ShownGroups);
    Assert.DoesNotContain("PieceInWork/*", bench.ShownGroups);
    Advance(bench, 4 * 3f);
    Assert.Equal(BoltBlank, bench.Bin!.Collectible.Code.ToString());
  }

  // Fails when the rivet die takes more than one heading rod: the rod is then waited on and no stroke starts.
  [Fact]
  public void Rivet_die_heads_one_heading_rod_in_four_strokes() {
    var (world, bench) = Riveter("rivet");

    Assert.True(bench.TryPress(Stack(world, HeadingRod)).Accepted);

    Assert.True(bench.IsStroking);
    Advance(bench, 3 * 3f);
    Assert.True(bench.IsStroking);
    Assert.Equal(3, bench.BinPieces);
    Advance(bench, 3f);
    Assert.False(bench.IsStroking);
    Assert.Equal(0, bench.BinPieces);
    Assert.Equal(Rivet, bench.Bin!.Collectible.Code.ToString());
    Assert.Equal(1, bench.Bin.StackSize);
  }

  private static void PressRod(TestWorld world, BlockEntityFastenerBench bench) {
    Assert.True(bench.TryPress(Stack(world, HeadingRod)).Accepted);
    Advance(bench, 4 * 3f);
  }

  // Fails when a die change keeps the count of the die before it (mutant: TryFitDie does not drop the remainder).
  [Fact]
  public void A_die_change_drops_the_remainder_and_a_rod_then_gives_one_pile() {
    var (world, bench) = Riveter("rivet");
    var tree = new TreeAttribute();
    bench.ToTreeAttributes(tree);
    tree.SetInt("binPieces", 2);
    tree.SetString("binProduct", Rivet);
    bench.FromTreeAttributes(tree, world.World);
    Assert.Equal(2, bench.BinPieces);

    Assert.True(bench.TryFitDie(ShippedDie(world, "bolt"), out _));
    Assert.Equal(0, bench.BinPieces);
    Assert.Equal(2, bench.BinDropped);

    Assert.True(bench.TryFitDie(ShippedDie(world, "rivet"), out _));
    PressRod(world, bench);

    Assert.Equal(1, bench.Bin!.StackSize);
    Assert.Equal(Rivet, bench.Bin.Collectible.Code.ToString());
    Assert.Equal(0, bench.BinPieces);
    Assert.Equal(0, bench.BinDropped);
  }

  // Fails when a stroke of another product counts onto the remainder it finds (mutant: CompleteStroke does not
  // compare the product).
  [Fact]
  public void A_stroke_of_another_product_starts_its_own_count() {
    var (world, bench) = Riveter("rivet");
    var tree = new TreeAttribute();
    bench.ToTreeAttributes(tree);
    tree.SetInt("binPieces", 3);
    tree.SetString("binProduct", BoltBlank);
    bench.FromTreeAttributes(tree, world.World);

    Assert.True(bench.TryPress(Stack(world, HeadingRod)).Accepted);
    Advance(bench, 3f);

    Assert.Equal(1, bench.BinPieces);
    Assert.Equal(3, bench.BinDropped);
  }

  // Fails when the bolt die's grid pattern equals a sibling's or a sibling's mirror image, which the game would read as the same recipe.
  [Fact]
  public void Bolt_die_pattern_differs_from_its_siblings_and_their_mirrors() {
    JArray recipes = (JArray)
      FormingRecipeDefinitions
        .Definitions("iiex")
        .Single(d => d.Location.ToString() == "iiex:recipes/grid/die.json")
        .ToJson();
    string Pattern(string name) =>
      (string)
        recipes.Single(r => (string)r["name"]! == name)["ingredientPattern"]!;
    string Mirror(string pattern) =>
      string.Join(
        ",",
        pattern.Split(',').Select(row => new string(row.Reverse().ToArray()))
      );

    string bolt = Pattern("Bolt Die");
    string[] siblings = [Pattern("Nail Cutters"), Pattern("Rivet Die")];

    Assert.DoesNotContain(bolt, siblings);
    Assert.DoesNotContain(bolt, siblings.Select(Mirror));
    Assert.DoesNotContain(Mirror(bolt), siblings);
  }

  public static IEnumerable<object[]> ShippedJobs() =>
    BenchDieItemDefinitions
      .BenchJobs(BenchJobs.Shipped())
      .Select(job => new object[] { job.Job.Id });

  // Fails when a bench's job drops out of the mass check.
  [Fact]
  public void Nail_cutters_job_is_among_the_checked_jobs() =>
    Assert.Contains(
      ShippedJobs(),
      row => (string)row[0] == "iiex:nailcutter/nailplate-nails"
    );

  private static float Units(string code) {
    string shortCode = code.Substring(code.IndexOf(':') + 1);
    if (shortCode.StartsWith("stock-"))
      shortCode = shortCode["stock-".Length..];
    if (shortCode.StartsWith("metalnailsandstrips"))
      return VanillaBundleUnits;
    double rolled = RolledItemDefinitions.UnitsOf(shortCode);
    if (rolled > 0)
      return (float)rolled;
    JObject item = FastenerItemDefinitions
      .Definitions("iiex")
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == shortCode);
    return (float)item["attributes"]!["materialUnits"]!;
  }

  // Fails when a die job pays more or less metal than the pieces it takes: the rivet job paying two piles for four rods.
  [Theory]
  [MemberData(nameof(ShippedJobs))]
  public void Every_die_job_is_mass_neutral(string id) {
    StrokeJob job = StrokeJob.Of(BenchJobs.Shipped().Find(id)!);

    Assert.Equal(
      Units(job.Input) * job.InputCount * job.StocksPerPile,
      Units(job.Output) * job.Count,
      3
    );
  }

  // Fails when a click feeds the whole held stack to the press (mutant: TakeOut(1) in Feed replaced by the stack's size).
  [Fact]
  public void A_click_feeds_one_stock_piece_from_a_stack() {
    var (world, bench) = Riveter("bolt");
    var block = (BlockFastenerBench)bench.Block;
    TestPlayer player = world.Player();
    ItemStack stack = Stack(world, StockSmallSquare);
    stack.StackSize = 3;
    player.Hold(stack);

    Assert.True(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = bench.Pos.Copy() },
        block.FaceCell(bench.Pos)
      )
    );

    Assert.Equal(1, bench.PieceInWork!.StackSize);
    Assert.Equal(2, player.ActiveSlot.Itemstack!.StackSize);
  }

  // Fails when a bench stops taking its shipped die or its stock by a click, with the game's reinforcement system
  // loaded or missing (mutant: the FitDie branch dropped from HandleInteract).
  [Theory]
  [InlineData(
    "nailcutter",
    "iiex:nailcutters",
    "iiex:nailplate",
    "game:metalnailsandstrips-iron",
    true
  )]
  [InlineData(
    "nailcutter",
    "iiex:nailcutters",
    "iiex:nailplate",
    "game:metalnailsandstrips-iron",
    false
  )]
  [InlineData(
    "boltcutter",
    "iiex:threaddie-steel",
    BoltBlank,
    "iiex:bolt",
    true
  )]
  [InlineData(
    "boltcutter",
    "iiex:threaddie-steel",
    BoltBlank,
    "iiex:bolt",
    false
  )]
  [InlineData("riveter", "iiex:die-rivet", HeadingRod, Rivet, true)]
  [InlineData("riveter", "iiex:die-rivet", HeadingRod, Rivet, false)]
  public void A_click_puts_the_die_and_the_stock_in(
    string type,
    string die,
    string stock,
    string made,
    bool reinforcement
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    world.RegisterItem(die);
    world.RegisterItem(stock);
    world.RegisterItem(made);
    if (reinforcement)
      world.StartModSystem<ModSystemBlockReinforcement>();
    string side = type == BlockFastenerBench.Riveter ? "w" : "s";
    var block = (BlockFastenerBench)
      TestBlocks.Configure(
        new BlockFastenerBench { Attributes = ShippedAttributes.Bench(type) },
        $"iiex:forming-{type}-{side}",
        1,
        ("type", type),
        ("orientation", side)
      );
    var pos = new BlockPos(0, 1, 0);
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(pos, block, bench);
    world.Initialize(bench);
    TestPlayer player = world.Player();

    Assert.True(player.Interact(pos, Stack(world, die)));
    Assert.Equal(
      die,
      bench
        .Inventory[BlockEntityFastenerBench.DieSlot]
        .Itemstack?.Collectible.Code.ToString()
    );
    Assert.Null(player.ActiveSlot.Itemstack);

    player.Hold(Stack(world, stock));
    string? feed = type == BlockFastenerBench.BoltCutter ? "operator" : null;
    Assert.True(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos.Copy(), SelectionBoxId = feed },
        block.FaceCell(pos)
      )
    );
    Assert.Equal(stock, bench.PieceInWork?.Collectible.Code.ToString());
    Assert.Null(player.ActiveSlot.Itemstack);
  }
}
