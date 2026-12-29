using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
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
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The thread die as shipped, run at the bolt cutter.</summary>
public class ThreadDieTests {
  // Shaft speed (rad/s) at which one 4 pi stroke takes 2.25 s, a thousandth over to clear the last tick.
  private const float StrokeSpeed = 4f * MathF.PI / 2.25f * 1.001f;

  private const string BoltBlank = "iiex:boltblank";
  private const string Bolt = "iiex:bolt";
  private const string NailPlate = "iiex:nailplate";

  private static ExItemDef ThreadDefinition() =>
    BenchDieItemDefinitions
      .Definitions("iiex")
      .Single(d => d.ToJson()["code"]!.ToString() == "threaddie");

  private static ItemStack ShippedDie(
    TestWorld world,
    ExItemDef def,
    string wildcard,
    string code
  ) {
    JObject json = (JObject)def.ToJson();
    Item item = world.RegisterItem(code);
    item.Attributes = new JsonObject(json["attributesByType"]![wildcard]!);
    JToken? durability = json["durabilityByType"]?[wildcard];
    item.Durability = durability == null ? 0 : (int)durability;
    return new ItemStack(item);
  }

  private static (
    TestWorld World,
    BlockEntityFastenerBench Bench,
    BlockPos Pos
  ) CutterBench() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    foreach (string code in new[] { BoltBlank, Bolt, NailPlate })
      world.RegisterItem(code);
    Block block = TestBlocks.Configure(
      new BlockFastenerBench {
        Attributes = ShippedAttributes.Bench(BlockFastenerBench.BoltCutter),
      },
      "iiex:forming-boltcutter-s",
      1,
      ("type", BlockFastenerBench.BoltCutter),
      ("orientation", "s")
    );
    var pos = new BlockPos(0, 1, 0);
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(pos, block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    MpRunSeed.TurnBench(world, pos, StrokeSpeed, 100_000f);
    return (world, bench, pos);
  }

  private static ItemStack Stack(TestWorld world, string code) =>
    new(world.GetItem(new AssetLocation(code))!);

  private static void Advance(BlockEntityFastenerBench bench, float seconds) {
    for (float t = 0; t < seconds; t += 0.25f)
      bench.AdvanceStroke(0.25f);
  }

  // Fails when the die's strokes move off four: with one, the bundle is out before the fourth stroke ends.
  [Fact]
  public void Thread_die_threads_a_bundle_in_four_strokes() {
    var (world, bench, _) = CutterBench();
    ItemStack die = ShippedDie(
      world,
      ThreadDefinition(),
      "*-iron",
      "iiex:threaddie-iron"
    );
    Assert.True(bench.TryFitDie(die, out _));
    bench.TryPress(Stack(world, BoltBlank));

    Advance(bench, 3 * 2.25f);
    Assert.True(bench.IsStroking);
    Assert.Null(bench.Bin);

    Advance(bench, 2.25f);
    Assert.False(bench.IsStroking);
    Assert.Equal(Bolt, bench.Bin!.Collectible.Code.ToString());
  }

  // Fails when a metal's durability moves off 100, 120 and 250.
  [Fact]
  public void Thread_die_life_follows_its_metal() {
    var byType = (JObject)ThreadDefinition().ToJson()["durabilityByType"]!;

    Assert.Equal(100, (int)byType["*-iron"]!);
    Assert.Equal(120, (int)byType["*-meteoriciron"]!);
    Assert.Equal(250, (int)byType["*-steel"]!);
    Assert.Equal(3, byType.Count);
  }

  // Fails when a bundle threaded yields more or fewer bundles than the blank, or the two item units differ.
  [Fact]
  public void Threading_is_mass_neutral() {
    var (world, bench, _) = CutterBench();
    bench.TryFitDie(
      ShippedDie(world, ThreadDefinition(), "*-steel", "iiex:threaddie-steel"),
      out _
    );
    bench.TryPress(Stack(world, BoltBlank));
    Advance(bench, 4 * 2.25f);

    Assert.Equal(1, bench.Bin!.StackSize);
    List<JObject> items =
    [
      .. FastenerItemDefinitions
        .Definitions("iiex")
        .Select(d => (JObject)d.ToJson()),
    ];
    float Units(string code) =>
      (float)
        items.Single(j => (string?)j["code"] == code)["attributes"]![
          "materialUnits"
        ]!;
    Assert.Equal(Units("boltblank"), Units("bolt"));
  }

  // Fails when the bolt cutter takes a nail plate with the nail cutters fitted: the tool's machine must match the bench's.
  [Fact]
  public void Nail_cutters_have_no_job_at_the_bolt_cutter() {
    var (world, bench, _) = CutterBench();
    JObject nail = (JObject)
      BenchDieItemDefinitions
        .Definitions("iiex")
        .Single(d =>
          d.ToJson()["code"]!.ToString()
          == BenchDieItemDefinitions.NailCuttersCode
        )
        .ToJson();
    Item item = world.RegisterItem("iiex:nailcutters");
    item.Attributes = new JsonObject(nail["attributes"]!);
    // A save can hold a tool that fitting now refuses.
    bench.Inventory[BlockEntityFastenerBench.DieSlot].Itemstack = new ItemStack(
      item
    );

    Assert.Equal(
      BenchVerdict.NoJob,
      bench.TryPress(Stack(world, NailPlate)).Verdict
    );
    Assert.Null(bench.PieceInWork);
  }
}
