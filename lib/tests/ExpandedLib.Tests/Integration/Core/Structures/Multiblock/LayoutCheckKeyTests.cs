using ExpandedLib.FastForwarding;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The saved key of the layout check, and what a loaded structure does on initialize.</summary>
public class LayoutCheckKeyTests {
  private static TreeAttribute Saved() {
    var tree = new TreeAttribute();
    tree.SetBool("structureComplete", true);
    return tree;
  }

  private static void Load(BlockEntityMultiblockStructure be, TestWorld world) {
    be.Block ??= TestBlocks.Configure(new Block(), "exlib:testmega-n", 1);
    be.FromTreeAttributes(Saved(), world.World);
  }

  [Fact]
  public void A_bare_structure_loads_complete_from_the_literal_key() {
    var be = new BlockEntityMultiblock();
    Load(be, new TestWorld());
    var written = new TreeAttribute();
    be.ToTreeAttributes(written);

    Assert.True(be.StructureComplete);
    Assert.True(written.GetBool("structureComplete"));
  }

  [Fact]
  public void A_machine_loads_complete_from_the_literal_key() {
    var be = new TestMegablock();
    Load(be, new TestWorld());
    var written = new TreeAttribute();
    be.ToTreeAttributes(written);

    Assert.True(be.StructureComplete);
    Assert.True(written.GetBool("structureComplete"));
  }

  [Fact]
  public void A_machine_loaded_complete_starts_production_on_initialize() {
    var world = new TestWorld();
    var be = new TestMegablock { Mode = FastForwardMode.Off };
    be.Pos = new BlockPos(0, 10, 0);
    Load(be, world);
    world.Place(be.Pos, be.Block, be);

    be.Initialize(world.Api);
    world.FireBlockEntityTicks();

    Assert.Equal(1, be.ProductionTicks);
  }

  // Fails when the monitor tick listener is registered ahead of the production listener.
  [Fact]
  public void A_machine_broken_while_saved_complete_produces_once_before_the_check() {
    var world = new TestWorld();
    var be = new TestMegablock { Mode = FastForwardMode.Off };
    be.Pos = new BlockPos(0, 10, 0);
    Block block = TestBlocks.Configure(new Block(), "exlib:testmega-n", 1);
    block.Attributes = new JsonObject(
      JToken.Parse(
        """
        { "multiblockStructure": {
          "blockNumbers": { "exlib:testmega*": 1, "exlib:testbrick*": 2 },
          "offsets": [ { "x": 0, "y": 0, "z": 0, "w": 1 }, { "x": 1, "y": 0, "z": 0, "w": 2 } ] } }
        """
      )
    );
    be.Block = block;
    Load(be, world);
    world.Place(be.Pos, block, be);

    be.Initialize(world.Api);
    world.FireBlockEntityTicks();

    Assert.False(be.StructureComplete);
    Assert.Equal(1, be.ProductionTicks);
  }
}
