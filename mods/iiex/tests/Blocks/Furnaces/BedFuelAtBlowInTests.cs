using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The fuel a first burden round with none takes off the top of the bed at the blow-in.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class BedFuelAtBlowInTests {
  private const string Charcoal = "game:charcoal";
  private const string Coke = "game:coke";
  private const string Burden = "iiex:burden";
  private const int Bed = BlockEntityShaftFurnace.CrucibleRound;

  // A shaft with `bed` units of fuel under `rounds` of (fuel, burden) units, laid column by column; never blown in.
  private static ColdBlastFurnaceRig Made(
    string fuel,
    int bed,
    params (int Fuel, int Burden)[] rounds
  ) {
    var rig = new ColdBlastFurnaceRig(charge: -1).PressuriseBlast(
      blowerLps: 475f
    );
    rig.World.RegisterItem(Charcoal);
    List<(int X, int Z)> keys = rig.ColumnKeys;
    void Lay(string code, int units, int round) {
      for (int i = 0; i < units / 2; i++)
        rig.Core.ChargeColumnAt(keys[i % 9].X, keys[i % 9].Z)!
          .Push(
            code,
            2,
            20f,
            code == Burden ? ColdBlastFurnaceScenes.Bed : default,
            round
          );
    }
    Lay(fuel, bed, Bed);
    for (int r = 0; r < rounds.Length; r++) {
      Lay(fuel, rounds[r].Fuel, r);
      Lay(Burden, rounds[r].Burden, r);
    }
    return rig;
  }

  private static IEnumerable<ChargeSegment> Segments(
    BlockEntityShaftFurnace core
  ) =>
    core
      .ShaftColumns.OrderBy(kv => kv.Key.X)
      .ThenBy(kv => kv.Key.Z)
      .SelectMany(kv => kv.Value.Segments);

  // Fuel and burden units in the shaft by round, lowest round first.
  private static (int Round, int Fuel, int Burden)[] Rounds(
    BlockEntityShaftFurnace core
  ) =>
    [
      .. Segments(core)
        .GroupBy(s => s.Round)
        .OrderBy(g => g.Key)
        .Select(g =>
          (
            g.Key,
            g.Where(s => s.Material != Burden).Sum(s => s.Units),
            g.Where(s => s.Material == Burden).Sum(s => s.Units)
          )
        ),
    ];

  // Takes `round`'s fuel out of the shaft, as burnt.
  private static void Burn(BlockEntityShaftFurnace core, int round) {
    foreach (ChargeColumn column in core.ShaftColumns.Values)
      foreach (
        ChargeSegment s in Enumerable.Reverse(column.TakeTop(column.TotalUnits))
      )
        if (s.Round != round || s.Material == Burden)
          column.Push(s.Material, s.Units, s.Temperature, s.Mix, s.Round, s.Ore);
  }

  // What lies where, unit by unit, whatever its round.
  private static List<string> Stock(BlockEntityShaftFurnace core) =>
    [
      .. core
        .ShaftColumns.OrderBy(kv => kv.Key.X)
        .ThenBy(kv => kv.Key.Z)
        .Select(kv =>
          string.Concat(
            kv.Value.Segments.SelectMany(s =>
              Enumerable.Repeat(s.Material + " ", s.Units)
            )
          )
        ),
    ];

  // Fails when the blow-in relabels nothing (mutant: the call out of TryLightFromTap), and the coke case when the share
  // is charcoal's whatever the fuel (mutant: boxes fixed at 3).
  [Theory]
  [InlineData(Charcoal, 72, 3)]
  [InlineData(Coke, 120, 5)]
  public void The_first_layer_melts_on_its_own_share_of_the_bed(
    string fuel,
    int burden,
    int perFuel
  ) {
    ColdBlastFurnaceRig rig = Made(
      fuel,
      240,
      (0, burden),
      (24, burden),
      (24, burden)
    );
    BlockEntityShaftFurnace core = rig.Core;
    List<string> before = Stock(core);

    rig.BlowIn();

    Assert.True(core.BlownIn);
    Assert.Equal(
      [(Bed, 216, 0), (0, 24, burden), (1, 24, burden), (2, 24, burden)],
      Rounds(core)
    );
    Assert.Equal(before, Stock(core));
    for (int i = 0; i < 600 && core.MeltingZoneRound == Bed; i++)
      rig.RunLive(1);
    Assert.Equal(0, core.MeltingZoneRound);
    Assert.All(
      Rounds(core).Where(r => r.Round <= core.MeltingZoneRound),
      r =>
        Assert.InRange(r.Burden / (double)r.Fuel, perFuel - 0.5, perFuel + 0.5)
    );
    float hottest = 0f;
    for (int i = 0; i < 900 && rig.MoltenIron <= 0f; i++) {
      rig.RunLive(1);
      hottest = System.Math.Max(hottest, Heat(core));
    }
    Assert.True(
      rig.MoltenIron > 0f,
      $"no iron, hottest {hottest} C, zone {core.MeltingZoneRound}"
    );
    Assert.True(hottest > IiexValues.BfIronMeltingPoint, $"{hottest} C");
  }

  private static float Heat(BlockEntityShaftFurnace core) =>
    (
      (HeatBalance)ReflectionHelpers.GetField(core, "_lastHeatBalance")!
    ).TProcess;

  // Fails when the share is a box whatever the burden (mutant: due fixed at 24).
  [Fact]
  public void The_share_is_in_proportion_to_the_burden_the_round_holds() {
    ColdBlastFurnaceRig rig = Made(Charcoal, 240, (0, 144)).BlowIn();

    Assert.Equal([(Bed, 192, 0), (0, 48, 144)], Rounds(rig.Core));
  }

  // Fails when a later round is given fuel too (mutant: the relabel run for every round without fuel).
  [Fact]
  public void A_skipped_first_box_comes_off_the_bed_for_the_first_round_only() {
    ColdBlastFurnaceRig rig = Made(Charcoal, 216, (0, 72), (0, 72)).BlowIn();

    Assert.Equal([(Bed, 192, 0), (0, 24, 72), (1, 0, 72)], Rounds(rig.Core));
  }

  // Fails when a first round under its share is topped up (mutant: the fuel test out of GiveFirstRoundItsFuel).
  [Fact]
  public void A_first_round_with_a_little_fuel_stays_as_laid() {
    ColdBlastFurnaceRig rig = Made(Charcoal, 240, (2, 72)).BlowIn();

    Assert.Equal([(Bed, 240, 0), (0, 2, 72)], Rounds(rig.Core));
  }

  // Fails when a load runs the rule again (mutant: GiveFirstRoundItsFuel called from FromTreeAttributes of a blown-in
  // furnace): the first round's fuel is burnt, so a second run takes more of the bed.
  [Fact]
  public void A_save_and_load_after_the_blow_in_changes_nothing() {
    ColdBlastFurnaceRig rig = Made(Charcoal, 240, (0, 72)).BlowIn();
    Burn(rig.Core, 0);
    var lit = Segments(rig.Core).ToList();
    var tree = new TreeAttribute();
    rig.Core.ToTreeAttributes(tree);
    var loaded = new BlockEntityBlastFurnaceCold {
      Pos = rig.Core.Pos.Copy(),
      Block = rig.Core.Block,
    };
    loaded.FromTreeAttributes(tree, rig.World.World);
    rig.World.Attach(loaded);

    Assert.True(loaded.BlownIn);
    Assert.Equal(lit, Segments(loaded));
  }

  // The raceway under a spent bed holds burden, so the flame is refused. Fails when the rule takes more than the bed
  // holds (mutant: the clamp to the bed's units out).
  [Fact]
  public void A_relight_over_a_spent_bed_takes_nothing() {
    ColdBlastFurnaceRig rig = Made(Charcoal, 240, (0, 72), (24, 72)).BlowIn();
    BlockEntityShaftFurnace core = rig.Core;
    Burn(core, Bed);
    Burn(core, 0);
    ReflectionHelpers.SetField(core, "<BlownIn>k__BackingField", false);
    var spent = Segments(core).ToList();

    rig.BlowIn();

    Assert.False(core.BlownIn);
    ReflectionHelpers.Invoke(core, "GiveFirstRoundItsFuel");
    Assert.Equal(spent, Segments(core));
  }

  // Fails when the cupola's bed is relabelled too (mutant: the ReadsMeltingZone guard out of TryLightFromTap).
  [Fact]
  public void A_cupola_blows_in_with_its_bed_as_laid() {
    var rig = new CupolaRig().ChargeWithoutCoke();
    ChargeColumn column = rig.Furnace.ShaftColumns.Values.First();
    foreach (ChargeColumn other in rig.Furnace.ShaftColumns.Values)
      other.Take(other.TotalUnits);
    // Iron enough for a whole fuel item's share of coke.
    int item = ChargeColumn.FuelUnitsPerItem(rig.Furnace.ChargeUnitsPerBlock);
    column.Push(Coke, 4 * item, 20f, default, Bed);
    column.Push("iiex:pig", 5 * item, 20f, default, 0);

    rig.BlowIn();

    Assert.True(rig.Furnace.BlownIn);
    Assert.Equal(
      [(Bed, 4 * item), (0, 5 * item)],
      column.Segments.Select(s => (s.Round, s.Units))
    );
  }
}
