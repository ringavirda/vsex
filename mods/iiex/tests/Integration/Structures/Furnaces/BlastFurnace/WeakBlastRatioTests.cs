using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A blast furnace whose blast wavers over and under what keeps the flame at the melt line melts the burden laid
/// with every carbon it burns, so its melting zone stays the round the player laid.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class WeakBlastRatioTests {
  private const int Box = ItemChargingBox.ItemMeasure;

  private static float ZoneRatio(ColdBlastFurnaceRig rig) =>
    rig.Core.ZoneBurdenUnits / rig.Core.ZoneCarbonUnits;

  /// <summary>Sixty drops of the blast to 150 L/s with the hearth at 1000 C, and back, leave the zone's burden to its carbon within 1 % of the round
  /// laid, 1 box of coke to 5 of burden. Fails with the state not read again after the tick's flame: each return burns a
  /// tick's carbon over burden that does not melt.</summary>
  [Fact]
  public void A_wavering_blast_leaves_the_melting_zone_at_the_round_laid() {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    ).PressuriseBlast(blowerLps: 398f);
    rig.LayBedFromDoor();
    rig.FillFromDoor(Box, 5 * Box);
    rig.BlowIn();
    Assert.True(rig.RunUntil(s => s.MoltenIron > 1000, 4000) > 0);
    float laid = ZoneRatio(rig);
    Assert.Equal(10f, laid, 1);

    int hung = 0;
    for (int i = 0; i < 60; i++) {
      // Set by hand: the hearth takes hours to fall under the melt line.
      ReflectionHelpers.SetProperty(rig.Core, "_internalTemp", 1000f);
      rig.PressuriseBlast(blowerLps: 150f).RunLive(2);
      if (rig.Core.HungColumnCount > 0)
        hung++;
      rig.PressuriseBlast(blowerLps: 398f).RunLive(4);
    }

    Assert.Equal(60, hung);
    Assert.InRange(ZoneRatio(rig), 0.99f * laid, 1.01f * laid);
  }
}
