using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Tests.Setups;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A wrench stage on an alpha bench paying iron parts plays the anvil the workbench catalogue
/// names for them, not the wrench's latch.</summary>
[Collection(SetupsCollection.Name)]
public class FastenerBenchStageSoundTests {
  private sealed class StubBlockEntity : BlockEntity;

  private const string Anvil = "game:sounds/block/anvil";

  private static void ContributeWorkbenchCatalogue() {
    string file = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    foreach (
      CraftSequenceSet set in CraftSequenceLoader.Parse(
        [(file, File.ReadAllText(file))],
        out _
      )
    )
      CraftSequenceRegistry.Shared.Contribute(set);
  }

  // Fails when the catalogue drops the anvil for the bolt cutter's spur gears and pinion, or a stage
  // paying them with its shaft and bushes plays the wrench's default.
  [Fact]
  public void The_bolt_cutters_wrench_stage_paying_its_gears_plays_the_anvil() {
    ContributeWorkbenchCatalogue();
    ExBlockDef def = BlockFastenerBench
      .Definitions("iiex")
      .Single(d =>
        d.ToJson().ToString().Contains($"\"{BlockFastenerBench.BoltCutter}\"")
      );
    JToken properties = (
      (JArray)DefinitionLayouts.Resolved(def)["entityBehaviors"]!
    ).Single(b => (string?)b["name"] == "ExRightClickConstructable")[
      "properties"
    ]!;
    using var world = new TestWorld();
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "iiex:forming", 5202),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    behavior.Initialize(world.Api, new JsonObject(properties));
    TestPlayer payer = world.Player();
    payer.GameMode = EnumGameMode.Survival;
    payer.Hotbar[1].Itemstack = new ItemStack(
      world.RegisterItem("iiex:spurgear"),
      2
    );
    payer.Hotbar[2].Itemstack = new ItemStack(
      world.RegisterItem("iiex:pinion"),
      1
    );
    Block shaft = TestBlocks.Configure(
      new Block(),
      "iiex:mpenergy-shaft-main-ns",
      5203
    );
    world.Register(shaft);
    payer.Hotbar[3].Itemstack = new ItemStack(shaft, 1);
    payer.Hotbar[4].Itemstack = new ItemStack(
      world.RegisterItem("iiex:bush-brass"),
      7
    );
    Item wrench = world.RegisterItem("game:wrench-iron");
    wrench.Durability = 100;
    wrench.Tool = EnumTool.Wrench;
    payer.Hold(new ItemStack(wrench));
    world.World.ClearReceivedCalls();

    EnumHandling handling = EnumHandling.PassThrough;
    behavior.OnBlockInteractStart(
      world.World,
      payer.Player,
      new BlockSelection { Position = be.Pos },
      ref handling
    );

    Assert.Equal(1, behavior.CurrentCompletedStage);
    Assert.Equal(
      [Anvil],
      world
        .World.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "PlaySoundAt")
        .Select(c => ((AssetLocation)c.GetArguments()[0]!).ToString())
    );
  }
}
