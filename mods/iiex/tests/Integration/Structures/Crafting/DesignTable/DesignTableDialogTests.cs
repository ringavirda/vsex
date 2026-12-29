using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the design table's dialog teardown against a headless client API.</summary>
public class DesignTableDialogTests {
  private sealed class SpyDesignTable : BlockEntityDesignTable {
    public int CloseDialogCalls { get; private set; }

    // The window teardown lives on exlib's BlockEntityMachineStation, guarding every machine station.
    protected override void CloseWindow() {
      CloseDialogCalls++;
      base.CloseWindow();
    }
  }

  private static T Table<T>(TestWorld world, BlockPos pos)
    where T : BlockEntityDesignTable, new() {
    var be = new T {
      Pos = pos,
      Block = TestBlocks.Configure(new Block(), "iiex:designtable", 100),
    };
    world.Place(pos, be.Block, be);
    world.Initialize(be);
    RccFake.Complete(be);
    return be;
  }

  private static BlockEntityDesignTable Table(TestWorld world, BlockPos pos) =>
    Table<BlockEntityDesignTable>(world, pos);

  [Fact]
  public void OnBlockRemoved_and_OnBlockUnloaded_both_call_CloseDialog() {
    var world = new TestWorld();
    var be = Table<SpyDesignTable>(world, new BlockPos(0, 1, 0));

    // Observing the call itself is the only way to catch a dead override.
    be.OnBlockRemoved();
    Assert.Equal(1, be.CloseDialogCalls);

    be.OnBlockUnloaded();
    Assert.Equal(2, be.CloseDialogCalls);
  }

  [Fact]
  public void Removal_and_unload_leave_the_dialog_field_cleared_when_none_was_open() {
    var world = new TestWorld();
    var table = Table(world, new BlockPos(0, 1, 0));

    // CloseDialog reads the dialog field through null-conditional operators.
    table.OnBlockRemoved();
    Assert.Null(ReflectionHelpers.GetField(table, "_dialog"));

    table.OnBlockUnloaded();
    Assert.Null(ReflectionHelpers.GetField(table, "_dialog"));
  }
}
