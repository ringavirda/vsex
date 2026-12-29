using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola's coke above the melting slice burns off at a multiple of the bed's rate while the blast is on.</summary>
public class CupolaBedBurnOffTests {
  private const string Coke = "game:coke";
  private const string Pig = "iiex:metalchunk-pigiron";

  private static ChargeColumn ColumnOf(CupolaRig rig) =>
    rig.Furnace.ShaftColumns.Values.Single();

  private static void BurnPast(CupolaRig rig, float burned) =>
    ReflectionHelpers.Invoke(
      rig.Furnace,
      "BurnPastZone",
      ColumnOf(rig),
      rig.Furnace.ChargeUnitsPerBlock,
      burned
    );

  private static int Units(ChargeColumn column, string material) =>
    column.Segments.Where(s => s.Material == material).Sum(s => s.Units);

  // The carbon of `units` of coke, to feed BurnPastZone a burn that is a whole number of units.
  private static float Carbon(int units) =>
    units * BlockEntityFurnaceCore.CarbonPerUnit(Coke);

  // Fails when the factor is 11 (mutant: BedBurnOffFactor = 11) or the burn starts at the floor (mutant: `offset - depth`
  // as `segment.Units` in BurnPastZone).
  [Fact]
  public void The_bed_above_the_slice_burns_at_twelve_times_the_slice() {
    var rig = new CupolaRig(charge: -1);
    ChargeColumn column = ColumnOf(rig);
    column.Push(Coke, 3000, 20f, default);
    column.Push(Coke, 2000, 500f, default);

    BurnPast(rig, Carbon(10));

    Assert.Equal(12, BlockEntityCupolaFurnace.BedBurnOffFactor);
    Assert.Equal(
      [(3000, 20f), (1880, 500f)],
      column.Segments.Select(s => (s.Units, s.Temperature)).ToArray()
    );
  }

  // Fails when the burn passes the bed's end (mutant: the `bed = false` line out of BurnPastZone).
  [Fact]
  public void Coke_standing_over_metal_is_not_part_of_the_bed() {
    var rig = new CupolaRig(charge: -1);
    ChargeColumn column = ColumnOf(rig);
    column.Push(Coke, 3500, 20f, default);
    column.Push(Pig, 1000, 20f, default);
    column.Push(Coke, 1000, 20f, default);

    BurnPast(rig, Carbon(50));

    Assert.Equal(3000, Units(column, Coke) - 1000);
    Assert.Equal(1000, Units(column, Pig));
    Assert.Equal(1000, column.Segments[^1].Units);
  }

  // Fails when the burn reaches the slice (mutant: BurnPastZone's `above` taken as segment.Units).
  [Fact]
  public void A_bed_no_deeper_than_the_slice_burns_nothing_extra() {
    var rig = new CupolaRig(charge: -1);
    ChargeColumn column = ColumnOf(rig);
    column.Push(Coke, 3000, 20f, default);

    BurnPast(rig, Carbon(100));

    Assert.Equal(3000, Units(column, Coke));
  }

  private static int CokeAfter(int bed, int ticks, bool blast) {
    var rig = new CupolaRig(charge: -1);
    ColumnOf(rig).Push(Coke, bed, 20f, default);
    if (blast)
      rig.FeedBlast();
    rig.BlowIn().Tick(ticks);
    return Units(ColumnOf(rig), Coke);
  }

  // Fails when the shaft never calls the hook (mutant: the BurnPastZone call out of CirculateGas) or burns without blast
  // (mutant: `(burned + 1f) * BedBurnOffFactor` in BurnPastZone).
  [Fact]
  public void A_blown_bed_burns_off_its_depth_and_one_without_blast_does_not() {
    int slice = 3000 - CokeAfter(3000, 20, blast: true);
    int deep = 6000 - CokeAfter(6000, 20, blast: true);
    Assert.True(slice > 0);
    Assert.InRange(deep, (13 * slice) - 13, (13 * slice) + 13);

    Assert.Equal(3000, CokeAfter(3000, 20, blast: false));
    Assert.Equal(6000, CokeAfter(6000, 20, blast: false));
  }

  private static string Info(CupolaRig rig) => FurnaceInfo.Read(rig.Furnace);

  // Fails when the line shows without the blast (mutant: `!BlownIn` test out of BedBurningOff) or at a bed of the slice over
  // the well (mutant: `> RacewayDepthUnits` as `>=`).
  [Fact]
  public void The_info_names_a_bed_too_deep_while_it_burns_off() {
    var rig = new CupolaRig(charge: -1);
    int well = rig.Furnace.CrucibleUnits(0, 0);
    ColumnOf(rig).Push(Coke, well + 3001, 20f, default);
    Assert.DoesNotContain(IiexLang.CupolaInfoBeddeep, Info(rig));

    rig.FeedBlast().BlowIn();
    ReflectionHelpers.SetField(rig.Furnace, "_state", FurnaceState.Firing);
    ReflectionHelpers.SetField(
      rig.Furnace,
      "<BlastFlowLps>k__BackingField",
      5f
    );
    Assert.Contains(IiexLang.CupolaInfoBeddeep, Info(rig));

    var level = new CupolaRig(charge: -1);
    ColumnOf(level).Push(Coke, well + 3000, 20f, default);
    level.FeedBlast().BlowIn();
    ReflectionHelpers.SetField(level.Furnace, "_state", FurnaceState.Firing);
    ReflectionHelpers.SetField(
      level.Furnace,
      "<BlastFlowLps>k__BackingField",
      5f
    );
    Assert.DoesNotContain(IiexLang.CupolaInfoBeddeep, Info(level));
  }
}
