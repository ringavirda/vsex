using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire lit by hand, through the client's click order.</summary>
public class HollowFireLightingTests {
  // Fails when the filler's placement swallow takes the torch's plain click again.
  [Theory]
  [InlineData(true, false)]
  [InlineData(true, true)]
  [InlineData(false, false)]
  [InlineData(false, true)]
  public void A_held_flame_lights_the_coke_bed(bool torch, bool sneak) {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.TryAddFuel(new DummySlot(HollowFireFireTests.Coke(rig, 1)));
    ItemStack flame = torch
      ? BlowInRig.LitTorch(rig.World)
      : BlowInRig.Firestarter(rig.World);
    rig.Player.ActiveSlot.Itemstack = flame;
    BlockPos cell = HollowFireBlockTests.Origin.AddCopy(0, 1, 1);

    rig.Player.Click(
      ControlAim.Selection(rig.World.Accessor, cell, "fuel", null),
      sneak,
      ctrl: false,
      sprint: false,
      seconds: 5f,
      slices: null
    );

    Assert.True(rig.Fire.Lit);
    Assert.Same(flame, rig.Player.ActiveSlot.Itemstack);
    Assert.Equal(1, flame.StackSize);
  }
}
