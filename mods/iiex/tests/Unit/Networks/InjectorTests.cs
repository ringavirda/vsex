using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The Giffard injector: a single fitting-scale cell and connector, never a network node.</summary>
public class InjectorTests {
  private static BlockInjector InjectorBlock(string side) =>
    TestBlocks.Configure(
      new BlockInjector(),
      $"iiex:injector-{side}",
      1,
      ("side", side)
    );

  [Fact]
  public void The_north_facing_injector_couples_up_north_and_south() {
    var injector = InjectorBlock("north");

    Assert.True(injector.HasConnectorAt(BlockFacing.UP));
    Assert.True(injector.HasConnectorAt(BlockFacing.NORTH));
    Assert.True(injector.HasConnectorAt(BlockFacing.SOUTH));
    // The overflow (down) carries no connector - it is a status display, not a network face.
    Assert.False(injector.HasConnectorAt(BlockFacing.DOWN));
    Assert.False(injector.HasConnectorAt(BlockFacing.WEST));
    Assert.False(injector.HasConnectorAt(BlockFacing.EAST));
  }

  [Fact]
  public void Rotating_the_injector_turns_the_water_and_delivery_faces_with_it() {
    var injector = InjectorBlock("east");

    Assert.True(injector.HasConnectorAt(BlockFacing.UP));
    Assert.True(injector.HasConnectorAt(BlockFacing.WEST));
    Assert.True(injector.HasConnectorAt(BlockFacing.EAST));
    Assert.False(injector.HasConnectorAt(BlockFacing.NORTH));
    Assert.False(injector.HasConnectorAt(BlockFacing.SOUTH));
  }
}
