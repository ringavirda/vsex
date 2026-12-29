using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Recipes.Grid.Items;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A worn-out thread die, machine cutter or machine drill: the spent item it leaves, that no machine takes, and the chisel
/// recipe that turns it into bits.</summary>
public class SpentToolTests {
  private static JObject Def(IEnumerable<ExItemDef> defs, string code) =>
    (JObject)defs.Single(d => d.ToJson()["code"]!.ToString() == code).ToJson();

  private static JObject Recipe(string spentCode, string metal) =>
    (JObject)
      (
        (JArray)
          SpentToolRecipeDefinitions
            .Definitions("iiex")
            .Single(d =>
              d.Location.ToString()
              == $"iiex:recipes/grid/{spentCode}bits-{metal}.json"
            )
            .ToJson()
      )[0];

  // Fails when a spent tool's description sends the player anywhere but the hand grid, where its recipe is.
  [Theory]
  [InlineData(SpentToolItemDefinitions.ThreadDieCode)]
  [InlineData(SpentToolItemDefinitions.CutterCode)]
  [InlineData(SpentToolItemDefinitions.DrillCode)]
  public void A_spent_tool_names_the_hand_grid(string code) {
    Assert.NotNull(Recipe(code, "iron"));
    foreach (
      var (locale, place) in new[]
      {
        ("en", "in the hand grid"),
        ("ru", "в сетке крафта"),
        ("uk", "у сітці крафту"),
      }
    )
      Assert.Contains(
        place,
        (string)
          JObject.Parse(
            File.ReadAllText(
              Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
            )
          )[$"itemdesc-{code}-*"]!
      );
  }

  // Fails when a die worn to 0 leaves the bench without dropping its spent die: the slot empties and the swap is lost.
  [Fact]
  public void A_thread_die_at_zero_durability_leaves_a_spent_die() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    world.RegisterItem("iiex:boltblank");
    world.RegisterItem("iiex:bolt");
    world.RegisterItem("iiex:spentthreaddie-iron");
    JObject json = Def(
      BenchDieItemDefinitions.Definitions("iiex"),
      "threaddie"
    );

    BlockEntityFastenerBench bench = WearOutADie(
      world,
      (JObject)json["attributesByType"]!["*-iron"]!
    );

    Assert.False(bench.HasDie);
    Assert.Contains(
      world.Spawns,
      s => s.Stack.Collectible.Code.ToString() == "iiex:spentthreaddie-iron"
    );
  }

  // A turning bolt cutter whose iron die has one point left, worked for one bundle.
  private static BlockEntityFastenerBench WearOutADie(
    TestWorld world,
    JObject dieAttributes
  ) {
    var block = TestBlocks.Configure(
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
    MpRunSeed.TurnBench(world, pos, 4f * MathF.PI / 2.25f * 1.001f, 100_000f);

    Item item = world.RegisterItem("iiex:threaddie-iron");
    item.Attributes = new JsonObject(dieAttributes);
    item.Durability = 100;
    var die = new ItemStack(item);
    die.Attributes.SetInt("durability", 1);
    Assert.True(bench.TryFitDie(die, out _));
    bench.TryPress(
      new ItemStack(world.GetItem(new AssetLocation("iiex:boltblank"))!)
    );
    for (float t = 0; t < 4 * 2.25f; t += 0.25f)
      bench.AdvanceStroke(0.25f);
    return bench;
  }

  // Fails when the cutter's own attribute stops naming its spent cutter, so MachineToolWear drops nothing.
  [Fact]
  public void A_machine_cutter_names_its_spent_cutter_per_metal() {
    JObject by = (JObject)
      Def(MachineCutterItemDefinitions.Definitions("iiex"), "machinecutter")[
        "attributesByType"
      ]!;

    foreach (string metal in MachineCutterItemDefinitions.Durability.Keys) {
      JToken wear = by[$"*-{metal}"]!["wear"]!;
      Assert.Equal($"iiex:spentmachinecutter-{metal}", (string?)wear["spent"]);
      Assert.Equal(1, (int)wear["count"]!);
      Assert.Null(by[$"*-{metal}"]!["machinetool"]!["spent"]);
    }
  }

  // Fails when the drill's own attribute stops naming its spent bit (mutant: the drill's wear attribute is left out), so
  // a worn bit vanishes.
  [Fact]
  public void A_machine_drill_names_its_spent_bit_per_metal() {
    JObject by = (JObject)
      Def(MachineDrillItemDefinitions.Definitions("iiex"), "machinedrill")[
        "attributesByType"
      ]!;

    foreach (string metal in MachineDrillItemDefinitions.Durability.Keys) {
      JToken wear = by[$"*-{metal}"]!["wear"]!;
      Assert.Equal($"iiex:spentmachinedrill-{metal}", (string?)wear["spent"]);
      Assert.Equal(1, (int)wear["count"]!);
      Assert.Null(by[$"*-{metal}"]!["machinetool"]!["spent"]);
    }
  }

  // Fails when the bench names the spent die from the die's own code instead of its wear attribute.
  [Fact]
  public void A_spent_die_is_the_one_its_wear_attribute_names() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    world.RegisterItem("iiex:boltblank");
    world.RegisterItem("iiex:bolt");
    world.RegisterItem("iiex:spentthreaddie-iron");
    world.RegisterItem("iiex:spentthreaddie-steel");
    BlockEntityFastenerBench bench = WearOutADie(
      world,
      new JObject {
        ["wear"] = new JObject { ["spent"] = "iiex:spentthreaddie-steel" },
      }
    );

    Assert.False(bench.HasDie);
    Assert.Equal(
      ["iiex:spentthreaddie-steel"],
      world
        .Spawns.Select(s => s.Stack.Collectible.Code.ToString())
        .Where(c => c.Contains("spent"))
    );
  }

  // Fails when a roll set or blade set gains a wear attribute or durability: they are permanent.
  [Fact]
  public void Roll_sets_and_blade_sets_carry_no_wear() {
    ExItemDef[] rolls = [.. RollSetItemDefinitions.Definitions("iiex")];
    ExItemDef[] blades = [.. ShearBladeItemDefinitions.Definitions("iiex")];

    Assert.NotEmpty(rolls);
    Assert.NotEmpty(blades);
    foreach (ExItemDef def in rolls.Concat(blades)) {
      string json = def.ToJson().ToString();
      Assert.DoesNotContain("\"wear\"", json);
      Assert.DoesNotContain("durability", json);
    }
  }

  // Fails when a spent item carries a machine tool attribute, which is what lets a machine take it.
  [Fact]
  public void No_machine_takes_a_spent_tool() {
    foreach (ExItemDef def in SpentToolItemDefinitions.Definitions("iiex")) {
      JObject json = (JObject)def.ToJson();
      Assert.Null(json["attributes"]?["machinetool"]);
      var byType = json["attributesByType"] as JObject ?? new JObject();
      foreach (JProperty type in byType.Properties())
        Assert.Equal(
          "handbook",
          Assert.Single(((JObject)type.Value).Properties()).Name
        );
    }
  }

  // Fails when a spent die is fitted to the bolt cutter: the bench takes only what carries a die job.
  [Fact]
  public void The_bolt_cutter_refuses_a_spent_die() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    var block = TestBlocks.Configure(
      new BlockFastenerBench {
        Attributes = ShippedAttributes.Bench(BlockFastenerBench.BoltCutter),
      },
      "iiex:forming-boltcutter-s",
      1,
      ("type", BlockFastenerBench.BoltCutter),
      ("orientation", "s")
    );
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(new BlockPos(0, 1, 0), block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    Item spent = world.RegisterItem("iiex:spentthreaddie-iron");

    Assert.False(bench.TryFitDie(new ItemStack(spent), out _));
  }

  // Fails when the chisel recipe's bits move off what the tool's voxels hold, the spent tool returns a stack, or the
  // chisel stops being a tool the recipe wears.
  [Fact]
  public void A_chisel_gives_the_tools_voxels_as_bits_and_nothing_else() {
    Assert.Equal(
      40,
      (int)
        Def(SpentToolItemDefinitions.Definitions("iiex"), "spentthreaddie")[
          "attributes"
        ]!["materialUnits"]!
    );

    foreach (
      (string spent, string metal, int bits) in new[]
      {
        (SpentToolItemDefinitions.ThreadDieCode, "iron", 8),
        (SpentToolItemDefinitions.ThreadDieCode, "meteoriciron", 8),
        (SpentToolItemDefinitions.ThreadDieCode, "steel", 8),
        (SpentToolItemDefinitions.CutterCode, "iron", 10),
        (SpentToolItemDefinitions.CutterCode, "steel", 10),
        (SpentToolItemDefinitions.DrillCode, "iron", 4),
        (SpentToolItemDefinitions.DrillCode, "steel", 4),
      }
    ) {
      JObject recipe = Recipe(spent, metal);
      JToken output = recipe["output"]!;
      Assert.Equal($"game:metalbit-{metal}", (string)output["code"]!);
      Assert.Equal(bits, (int)output["quantity"]!);
      Assert.Null(recipe["ingredients"]!["I"]!["returnedStack"]);
      Assert.True((bool)recipe["ingredients"]!["C"]!["isTool"]!);
    }
  }
}
