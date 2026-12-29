using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using NSubstitute;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The vent readout (<c>_lastVentVolume</c>) survives a tree round trip for the client-side <c>GetBlockInfo</c> read.</summary>
public class PressureValveReadoutTests {
  private static BlockPressureValve ValveBlock() {
    var block = TestBlocks.Configure(
      new BlockPressureValve(),
      "iiex:pipe-cast-pressurevalve-ns-e",
      40,
      ("tier", "cast"),
      ("type", "pressurevalve"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("pressurevalve");
    block.ApplyOrientationForTest("ns");
    return block;
  }

  private static BlockEntityPressureValve NewValve(TestWorld world) {
    var be = new BlockEntityPressureValve {
      Pos = new BlockPos(0, 0, 0),
      Block = ValveBlock(),
    };
    world.Attach(be);
    return be;
  }

  private static float LastVentVolumeOf(BlockEntityPressureValve be) =>
    (float)ReflectionHelpers.GetField(be, "_lastVentVolume")!;

  [Fact]
  public void The_vent_volume_survives_a_tree_round_trip() {
    var world = new TestWorld();
    var src = NewValve(world);
    ReflectionHelpers.SetField(src, "_lastVentVolume", 12.5f);

    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    var restored = NewValve(world);
    restored.FromTreeAttributes(tree, world.World);

    Assert.Equal(12.5f, LastVentVolumeOf(restored), 3);
  }

  // Fails when the venting line carries the vent volume again, or prints while the valve is not venting.
  [Theory]
  [InlineData(12.5f, true)]
  [InlineData(0f, false)]
  public void The_venting_line_prints_without_a_volume(
    float vented,
    bool printed
  ) {
    var world = new TestWorld();
    var be = NewValve(world);
    ReflectionHelpers.SetField(be, "_lastVentVolume", vented);
    TestLang.Service.ClearReceivedCalls();

    be.GetBlockInfo(null!, new StringBuilder());

    TestLang
      .Service.Received(printed ? 1 : 0)
      .Get(
        "iiex:gaspressurevalve-info-overflow",
        Arg.Is<object[]>(a => a.Length == 0)
      );
  }
}
