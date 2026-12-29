using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The canal tap and the clay heat gate read a tool mould's <c>moldFit</c> attribute and
/// iiex's shipped <c>config/moldfits</c> list.</summary>
public class MoldFitUseTests {
  private static BlockToolMold Mold(
    string toolType,
    int id,
    string? moldFit = null
  ) {
    BlockToolMold block = TestBlocks.Configure(
      new BlockToolMold(),
      $"game:toolmold-{toolType}",
      id,
      ("tooltype", toolType)
    );
    if (moldFit != null)
      block.Attributes = new JsonObject(
        new JObject { [MoldFits.AttributeKey] = moldFit }
      );
    return block;
  }

  private static (BlockMoltenCanalTap, BlockEntity) Placed(
    TestWorld world,
    BlockMoltenCanalTap block,
    BlockEntity be,
    string type
  ) {
    TestBlocks.Configure(
      CanalShapes.Shaped(block),
      $"iiex:molten-canal-{type}-red-n",
      4,
      ("type", type),
      ("orientation", "n")
    );
    world.Place(be.Pos, block, be);
    world.Attach(be);
    var ground = TestBlocks.Configure(new Block(), "game:rock-granite", 90);
    ground.SideSolid = new SmallBoolArray(0x3F);
    world.Place(be.Pos.DownCopy(), ground);
    return (block, be);
  }

  private static bool Sets(
    System.Func<TestWorld, (BlockMoltenCanalTap, BlockEntity)> place,
    BlockToolMold mold
  ) {
    var world = new TestWorld();
    var (block, be) = place(world);
    world.Register(mold);
    var player = world.Player();
    player.Hold(new ItemStack(mold));
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = be.Pos }
    );
    return be is BlockEntityMoltenCanalTap { HasContent: true };
  }

  private static (BlockMoltenCanalTap, BlockEntity) Tap(TestWorld world) =>
    Placed(
      world,
      new BlockMoltenCanalTap(),
      new BlockEntityMoltenCanalTap { Pos = new BlockPos(0, 0, 0) },
      "tap"
    );

  // Fails when the tap stops reading moldFit.
  [Fact]
  public void The_tap_takes_what_moldFit_says_over_the_list() {
    Assert.True(Sets(Tap, Mold("ingot", 70, "oversize")));
    Assert.False(Sets(Tap, Mold("anvil", 71, "small")));
  }

  // Fails when the heat gate stops reading moldFit.
  [Fact]
  public void The_heat_gate_takes_what_moldFit_says_over_the_list() {
    Assert.False(
      ClayHeatGate.WouldShatter(Mold("ingot", 70, "oversize"), 1500f)
    );
    Assert.True(ClayHeatGate.WouldShatter(Mold("anvil", 71, "small"), 1500f));
  }

  // Fails when a type leaves iiex's shipped list.
  [Theory]
  [InlineData("anvil")]
  [InlineData("helvehammer")]
  public void The_shipped_list_sends_a_mould_to_the_tap(string toolType) {
    Assert.True(Sets(Tap, Mold(toolType, 70)));
  }

  // Fails when the help lists are built as the blocks load, before the mould fit list is read.
  [Fact]
  public void The_help_lists_read_fits_that_load_after_the_blocks() {
    var world = new TestWorld();
    var (tap, tapBe) = Tap(world);
    BlockToolMold mold = Mold("ingot", 70);
    world.Register(mold);
    MoldFitRegistry.Shared.Clear();
    try {
      tap.OnLoaded(world.Api);
      MoldFitRegistry.Shared.Contribute(
        new MoldFitSet(MoldFitSet.CurrentSchema, ["ingot"])
      );

      Assert.Contains(mold, Listed(world, tap, tapBe.Pos));
    } finally {
      MoldFitSeeds.SeedIiexMoldFits();
    }
  }

  private static IEnumerable<Block> Listed(
    TestWorld world,
    Block block,
    BlockPos pos
  ) {
    var ground = TestBlocks.Configure(new Block(), "game:rock-basalt", 91);
    ground.SideSolid = new SmallBoolArray(0x3F);
    world.Place(pos.DownCopy(), ground);
    return block
      .GetPlacedBlockInteractionHelp(
        world.World,
        new BlockSelection { Position = pos },
        world.Player().Player
      )
      .SelectMany(h => h.Itemstacks ?? [])
      .Select(s => s.Block);
  }
}
