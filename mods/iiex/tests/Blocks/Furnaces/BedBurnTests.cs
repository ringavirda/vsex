using System.Linq;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A blast furnace charged as the board calls it, the bed boxes then rounds of one fuel box and three burden boxes,
/// burns its whole bed as the crucible's fuel, so its first charging round is the first melting zone.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class BedBurnTests {
  private const int Box = ItemChargingBox.ItemMeasure;

  private static ColdBlastFurnaceRig ChargedByTheBoard(out int bedBoxes) {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    ).PressuriseBlast(blowerLps: 334f);
    bedBoxes = rig.LayBedFromDoor();
    for (int round = 0; round < 3; round++)
      Assert.True(rig.LayDoorRound(Box, 3 * Box));
    return rig;
  }

  /// <summary>Every unit of bed fuel the board called is laid at the crucible's round, though it is more than the crucible holds;
  /// the first iron comes within eighteen minutes and the round that melts first makes iron at its own laid ratio, 248.06 u
  /// of iron a coke item at the 10.24 burden units per fuel unit of the 25 / 128 round.
  /// Fails with the crucible's round given only to fuel on a column still short of its crucible's volume (mutant: the
  /// <c>if (bed)</c> return out of <c>RoundFor</c>).</summary>
  [Fact]
  public void The_bed_the_board_calls_burns_as_the_crucible_and_the_first_round_sets_the_make() {
    var rig = ChargedByTheBoard(out int boxes);
    int crucible = rig.Core.ShaftColumns.Keys.Sum(k =>
      rig.Core.CrucibleUnits(k.X, k.Z)
    );

    Assert.Equal(9, boxes);
    Assert.True(
      rig.UnitsOfRound(BlockEntityShaftFurnace.CrucibleRound).Fuel > crucible
    );
    Assert.Equal(
      0,
      rig.UnitsOfRound(BlockEntityShaftFurnace.CrucibleRound).Burden
    );
    int firstRound = rig.Rounds.First(r => r >= 0);
    Assert.Equal((2 * Box, 6 * Box), rig.UnitsOfRound(firstRound));

    rig.BlowIn();
    int iron = 0;
    int firstIron = -1;
    int ticks = 0;
    int seconds = rig.RunUntil(
      s => {
        ticks++;
        int drained = s.DrainPool();
        iron += drained;
        if (drained > 0 && firstIron < 0)
          firstIron = ticks;
        return s.Core.MeltingZoneRound > firstRound;
      },
      20000
    );

    Assert.True(seconds > 0);
    Assert.InRange(firstIron, 1, 18 * 60);
    float perCoke = 248.06f * (2f * 3 * Box / Box) / (2f * 128 / 25);
    Assert.InRange(iron, 0.95f * perCoke * Box, 1.05f * perCoke * Box);
  }
}
