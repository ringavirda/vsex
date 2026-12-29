using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace MinThermometer.Tests;

/// <summary>The shipped blocktype after one game load.</summary>
public class ThermometerLoadTests {
  [Fact]
  // Fails when a side is missing, or a variant loses its entity class or a behavior.
  public void Each_wall_has_a_thermometer_that_hangs_and_takes_a_click() {
    using var world = new TestWorld();
    world.LoadAsGame([RepoPaths.Mod("minthermometer")]);

    Block[] blocks =
    [
      .. world
        .Api.World.Blocks.Where(b => b?.Code?.Domain == "minthermometer")
        .OrderBy(b => b.Code.Path),
    ];

    Assert.Equal(
      ["east", "north", "south", "west"],
      blocks.Select(b => b.Code.EndVariant())
    );
    Assert.All(
      blocks,
      b => {
        Assert.Equal("minthermometer.BlockEntityMinThermometer", b.EntityClass);
        Assert.True(b.HasBehavior<BlockBehaviorHorizontalAttachable>());
        Assert.True(b.HasBehavior<BlockBehaviorBlockEntityInteract>());
      }
    );
  }
}
