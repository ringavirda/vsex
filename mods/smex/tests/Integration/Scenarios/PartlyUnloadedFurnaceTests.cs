using ExpandedLib.Testing;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>A furnace over a chunk border with the chunk of its back out of the loaded world.</summary>
public class PartlyUnloadedFurnaceTests {
  private static readonly BlockPos Back = new(0, 16, 32);

  // Fails when the furnace ticks on with a cell of its layout unloaded, and when it does not go on after.
  [Fact]
  public void It_stands_still_until_all_of_it_is_loaded() {
    var rig = new BlastFurnaceRig(at: new BlockPos(0, 16, 30), layout: true)
      .SetState(BlastFurnaceState.Melting)
      .SetTemp(SmexValues.BfBoostedMaxTemp);

    rig.World.UnloadChunkAt(Back);
    Drive(rig, (int)SmexValues.BfDisruptionGraceSeconds + 5);

    Assert.Equal(BlastFurnaceState.Melting, rig.State);
    Assert.Equal(0f, rig.ExtinguishSeconds);

    rig.World.LoadChunkAt(Back);
    Drive(rig, 1);

    Assert.Equal(1f, rig.ExtinguishSeconds);
  }

  private static void Drive(BlastFurnaceRig rig, int seconds) {
    for (int i = 0; i < seconds; i++)
      ReflectionHelpers.Invoke(rig.Furnace, "DriveProductionTick", 1f);
  }
}
