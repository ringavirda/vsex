using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The part-melted fractions a shaft furnace holds per column survive a save and load.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class MeltCarrySaveTests {
  private static Dictionary<(int X, int Z), float> BurdenCarry(
    ColdBlastFurnaceRig rig
  ) =>
    new(
      (Dictionary<(int X, int Z), float>)
        ReflectionHelpers.GetField(rig.Core, "_burdenCarry")!
    );

  private static ColdBlastFurnaceRig PartMelted() {
    var rig = ColdBlastFurnaceScenes
      .Complete(charge: -1)
      .ChargeWithFuel(ColdBlastFurnaceRig.CokeCode);
    Assert.True(
      rig.RunUntil(s => BurdenCarry(s).Values.Any(v => v > 0.3f), 6000) > 0
    );
    return rig;
  }

  private static int RunDraining(ColdBlastFurnaceRig rig, int seconds) {
    int iron = 0;
    rig.RunLive(seconds, s => iron += s.DrainPool());
    return iron;
  }

  // Fails when the carries are not written: the loaded columns restart every unit at zero.
  [Fact]
  public void A_column_part_through_a_unit_keeps_its_fraction_over_a_save_and_load() {
    var rig = PartMelted();
    var before = BurdenCarry(rig);
    var tree = new TreeAttribute();
    rig.Core.ToTreeAttributes(tree);

    rig.Core.FromTreeAttributes(tree, rig.World.World);

    var after = BurdenCarry(rig);
    Assert.Equal(before.Count, after.Count);
    Assert.All(before, kv => Assert.Equal(kv.Value, after[kv.Key], 4));
  }

  // Fails when the carries are not written: the loaded run finishes its units later than the unsaved run.
  [Fact]
  public void A_loaded_furnace_melts_what_the_unsaved_run_melts() {
    var rig = PartMelted();
    var tree = new TreeAttribute();
    rig.Core.ToTreeAttributes(tree);

    int iron = 0;
    int seconds = rig.RunUntil(s => (iron += s.DrainPool()) > 0, 3000);
    Assert.True(seconds > 0);
    rig.Core.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(iron, RunDraining(rig, seconds));
  }
}
