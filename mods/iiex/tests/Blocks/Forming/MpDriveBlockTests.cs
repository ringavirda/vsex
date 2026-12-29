using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shaper;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the forming shop's blocks answer for the connectors an mpshaft drive draws.</summary>
public class MpDriveBlockTests {
  // Fails when a tool's block names a connector of its own, which its drive would then draw in place of its own answer.
  [Theory]
  [InlineData(typeof(BlockLathe))]
  [InlineData(typeof(BlockDrillingPress))]
  [InlineData(typeof(BlockShaper))]
  public void A_tool_block_names_no_network_connector(System.Type block) {
    Assert.False(typeof(INetworkMember).IsAssignableFrom(block));
  }

  // Fails when the mill block draws a port its membership's own connector answer does not.
  [Theory]
  [InlineData("n")]
  [InlineData("w")]
  [InlineData("s")]
  [InlineData("e")]
  public void The_mill_block_draws_the_connectors_its_membership_has(
    string orientation
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    BlockRollingMill block = TestBlocks.Configure(
      new BlockRollingMill(),
      $"iiex:forming-rollingmill-{orientation}",
      1,
      ("type", "rollingmill"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest(orientation);
    var pos = new BlockPos(0, 1, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Initialize(mill);
    BEBehaviorNetworkMember member =
      mill.GetBehavior<BEBehaviorNetworkMember>()!;

    int drawn = 0;
    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      bool own =
        member.HasConnectorAt(world.Accessor, pos, face)
        && !member.IsConnectionBroken(world.Accessor, pos);
      Assert.Equal(
        own,
        ((INetworkMember)block).DrawnConnectorAt(world.Accessor, pos, face)
      );
      drawn += own ? 1 : 0;
    }

    Assert.Equal(2, drawn);
  }
}
