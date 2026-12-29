using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The glow of a carried stack: from its temperature, asked of the game only when it has changed.</summary>
public class MotionHeatTests {
  private sealed class CountingItem : Item {
    internal int Asked;

    public override float GetTemperature(
      IWorldAccessor world,
      ItemStack itemstack
    ) {
      Asked++;
      return base.GetTemperature(world, itemstack);
    }
  }

  // Fails when the temperature is asked every time, when a change of it is not read, or when a cold or never heated
  // piece is given a glow.
  [Fact]
  public void A_piece_glows_by_its_temperature_and_is_asked_once_a_change() {
    using var world = new TestWorld();
    var item = new CountingItem {
      Code = new AssetLocation("game:ingot-iron"),
      ItemId = 9100,
    };
    var stack = new ItemStack(item);
    var heat = new MotionHeat();
    Assert.Null(heat.Of(world.World, null));
    Assert.Null(heat.Of(world.World, stack));

    item.SetTemperature(world.World, stack, 900f);
    int before = item.Asked;
    Assert.Equal(900f, heat.Of(world.World, stack)!.Value.WorkTempC);
    Assert.Equal(900f, heat.Of(world.World, stack)!.Value.WorkTempC);
    Assert.Equal(before + 1, item.Asked);

    item.SetTemperature(world.World, stack, 20f);
    Assert.Null(heat.Of(world.World, stack));
  }
}
