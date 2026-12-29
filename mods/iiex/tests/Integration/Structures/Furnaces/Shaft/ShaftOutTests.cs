using System;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Both shaft furnaces going out: what a flood leaves, and what the text and a flame at the tap say
/// next.</summary>
[Collection(LangCollection.Name)]
public class ShaftOutTests {
  private const string Ready = "Charged: hold a flame at an open tap";
  private const string DoorReady = "Charged: light it at an open tap";

  public sealed record Stood(
    BlockEntityShaftFurnace Furnace,
    TestWorld World,
    BlockEntityTunnelDoor Door
  );

  internal static Stood Stand(bool cupola) {
    if (cupola) {
      var rig = new CupolaRig(charge: -1).WithTunnelDoor();
      return new Stood(rig.Furnace, rig.World, rig.Door!);
    }
    var cold = ColdBlastFurnaceScenes.CompleteUnlit(-1);
    return new Stood(cold.Core, cold.World, cold.Hopper);
  }

  internal static void Lay(Stood stood, string code, int units) {
    foreach (ChargeColumn column in stood.Furnace.ShaftColumns.Values)
      column.Push(code, units, 20f, default, 0);
  }

  internal static void Pool(Stood stood, double band) {
    HearthPool pool = stood.Furnace.Pool;
    int units = (int)(
      (band - pool.FloorBand)
      * stood.Furnace.PoolCells.Count
      * pool.UnitsPerBand
    );
    pool.AddLiquid(PoolMaterial.Iron, units, 1600f);
  }

  // Rock under the spout and open ground about it, wide enough for the spill to spread on.
  internal static void Floor(TestWorld world, BlockPos spout) {
    Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 953);
    for (int x = -12; x <= 12; x++)
      for (int z = -12; z <= 12; z++)
        if (world.GetBlock(spout.AddCopy(x, -1, z)).Id == 0)
          world.Place(spout.AddCopy(x, -1, z), rock);
  }

  internal static void Burn(Stood stood) {
    ReflectionHelpers.SetField(stood.Furnace, "<BlownIn>k__BackingField", true);
    ReflectionHelpers.SetField(stood.Furnace, "_state", FurnaceState.Melting);
    ReflectionHelpers.SetProperty(stood.Furnace, "_internalTemp", 1500f);
  }

  internal static void Drain(Stood stood) =>
    ReflectionHelpers.Invoke(stood.Furnace, "DrainProducts", false);

  internal static string Info(Stood stood, BlockEntity looked) {
    ReflectionHelpers.SetField(stood.Furnace, "_cachedInfoText", null);
    var sb = new StringBuilder();
    looked.GetBlockInfo(stood.World.Player().Player, sb);
    return sb.ToString();
  }

  // Fails when the unblown fall runs at twice the rate or over twice the span, passes its target (250 C for 300 C) or
  // rises to it. The hearth stands under BankOutTemp, where a shaft with no blast leaves the bank curve.
  [Theory]
  [InlineData(100f, 250f)]
  [InlineData(300f, 300f)]
  [InlineData(450f, 400f)]
  public void An_unblown_shaft_falls_150_C_a_game_hour_toward_a_lower_heat(
    float target,
    float after
  ) {
    Stood stood = Stand(cupola: true);
    Burn(stood);
    ReflectionHelpers.SetProperty(stood.Furnace, "_internalTemp", 400f);

    ReflectionHelpers.Invoke(
      stood.Furnace,
      "ApplyProcessTemperature",
      target,
      (float)GameTime.MachineSecondsPerHour
    );

    Assert.Equal(after, stood.Furnace.InternalTemperature, 1);
  }

  // Fails when a band's time constant or the span is scaled, or the constant stops shortening with height: 20 + 1000 / e
  // at the tuyeres after one tuyere constant, 300.1 C two of the seven levels up.
  [Theory]
  [InlineData(true, 1, 0)]
  [InlineData(false, 3, 6)]
  public void A_band_cools_on_the_time_constant_of_its_height(
    bool cupola,
    int atTuyeres,
    int raised
  ) {
    Stood stood = Stand(cupola);
    foreach (ChargeColumn column in stood.Furnace.ShaftColumns.Values)
      column.Push("game:coke", 20, 1020f, default, 0);
    Burn(stood);
    ReflectionHelpers.SetProperty(stood.Furnace, "_ambientTemp", 20f);

    ReflectionHelpers.Invoke(
      stood.Furnace,
      "CoolBands",
      IiexValues.ShaftBankTauHours
    );

    Assert.Equal(
      Enumerable
        .Repeat(387.9f, atTuyeres)
        .Concat(Enumerable.Repeat(300.1f, raised)),
      stood
        .Furnace.ShaftColumns.Values.Select(column =>
          MathF.Round(column.Segments[0].Temperature, 1)
        )
        .OrderDescending()
    );
  }

  // Fails when a flood burns the bed out (mutant: ExtinguishResidue always burning), when a flame takes over a flooded
  // hearth (mutant: CanBlowIn without IsFlooded), or when the cause goes with the pool or outlives the light.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_flood_leaves_the_bed_and_the_drained_furnace_lights(bool cupola) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    Stood stood = Stand(cupola);
    BlockEntityShaftFurnace furnace = stood.Furnace;
    Lay(stood, "game:coke", 640);
    float bed = furnace.ShaftCarbonUnits;
    Burn(stood);
    Pool(stood, 17);

    Drain(stood);

    Assert.Equal(FurnaceState.Idle, furnace.State);
    Assert.Equal(OutCause.Flooded, furnace.LastOut);
    Assert.Equal(bed, furnace.ShaftCarbonUnits);
    Assert.False(furnace.TryLightFromTap(furnace.Pos));
    Assert.Contains("reached the tuyeres", Info(stood, furnace));
    Assert.DoesNotContain(Ready, Info(stood, furnace));

    furnace.Pool.DrainIronFromBottom(int.MaxValue);
    string drained = Info(stood, furnace);
    Assert.DoesNotContain("reached the tuyeres", drained);
    Assert.Contains(Ready, drained);
    Assert.True(furnace.TryLightFromTap(furnace.Pos));
    Assert.Equal(OutCause.None, furnace.LastOut);
  }

  // Fails when a fire that ran out of coke keeps its charge (mutant: ExtinguishResidue never burning) or names no cause.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_fire_out_of_coke_burns_its_bed_out_and_says_so(bool cupola) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    Stood stood = Stand(cupola);
    Lay(stood, "game:coke", 20);
    float bed = stood.Furnace.ShaftCarbonUnits;
    Burn(stood);

    ReflectionHelpers.Invoke(stood.Furnace, "Extinguish");

    Assert.Equal(OutCause.CokeGone, stood.Furnace.LastOut);
    Assert.True(stood.Furnace.ShaftCarbonUnits < bed);
    Assert.Contains("Out: the coke burned away", Info(stood, stood.Furnace));
  }

  // Fails when the hearth or the door offers a light a flame is refused (mutants: AppendOutInfo printing readyKey
  // always; the door printing the light line on !BlownIn alone) or the blocked raceway is named as lacking coke.
  [Theory]
  [InlineData(true, "empty", "No coke at the tuyeres")]
  [InlineData(true, "coke", null)]
  [InlineData(true, "metal", "Metal at the tuyeres: dig it out from the top")]
  [InlineData(true, "flooded", "reached the tuyeres")]
  [InlineData(true, "banked", null)]
  [InlineData(false, "empty", "No coke at the tuyeres")]
  [InlineData(false, "coke", null)]
  [InlineData(false, "metal", "Burden at the tuyeres: dig it out from the top")]
  [InlineData(false, "flooded", "reached the tuyeres")]
  [InlineData(false, "banked", null)]
  public void The_light_line_and_the_flame_agree(
    bool cupola,
    string state,
    string? says
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    Stood stood = Stand(cupola);
    ReflectionHelpers.SetField(stood.Furnace, "_blastPassing", true);
    if (state == "metal")
      Lay(stood, cupola ? "iiex:pig" : "iiex:burden", 640);
    if (state != "empty")
      Lay(stood, "game:coke", 640);
    if (state == "flooded")
      Pool(stood, 17);
    if (state == "banked")
      Burn(stood);

    string hearth = Info(stood, stood.Furnace);
    string door = Info(stood, stood.Door);
    bool lights = stood.Furnace.TryLightFromTap(stood.Furnace.Pos);

    Assert.Equal(state == "coke", lights);
    Assert.Equal(lights, hearth.Contains(Ready));
    if (lights)
      Assert.Contains(Ready, hearth);
    else
      Assert.DoesNotContain(DoorReady, door);
    if (says != null)
      Assert.Contains(says, hearth);
  }

  // Fails when the hearth or the door offers a light that no blast would let catch (mutant: CanBlowIn without
  // LacksBlast), or names the coke lacking instead of the blast.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_charged_furnace_with_no_blast_offers_no_light_and_names_the_blast(
    bool cupola
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    Stood stood = Stand(cupola);
    Lay(stood, "game:coke", 640);

    string hearth = Info(stood, stood.Furnace);
    string door = Info(stood, stood.Door);

    Assert.DoesNotContain(Ready, hearth);
    Assert.DoesNotContain(DoorReady, door);
    Assert.Contains("start the blower first", hearth);
    Assert.DoesNotContain("No coke at the tuyeres", hearth);

    ReflectionHelpers.SetField(stood.Furnace, "_blastPassing", true);
    Assert.Contains(Ready, Info(stood, stood.Furnace));
  }

  // Fails when the notch line is read off the pool's level alone (mutant: AppendMoltenMetalInfo without the tap's
  // plug), and when the hearth line counts the liquid alone (mutant: iron = LiquidUnits).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_heel_set_over_the_notch_is_named_and_the_stopped_tap_is_not_called_open(
    bool cupola
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    Stood stood = Stand(cupola);
    Pool(stood, 11);
    int heel = stood.Furnace.Pool.TotalUnits;
    stood.Furnace.Pool.SetAll();
    Pool(stood, 3);
    Drain(stood);

    var sb = new StringBuilder();
    stood.Furnace.AppendMoltenMetalInfo(sb);

    if (!cupola)
      Assert.True(stood.Furnace.TapAt(stood.Furnace.SlagTapPos!)!.IsPlugged);
    int iron = stood.Furnace.Pool.TotalUnits;
    Assert.True(iron > heel);
    Assert.Contains(
      $"Iron: {iron} of {stood.Furnace.IronCapacityUnits} u, {heel} u of it set",
      sb.ToString()
    );
    Assert.DoesNotContain("forced the slag plug", sb.ToString());
  }

  // Fails when the slag each tick adds holds back the iron over the notch (mutant: IronPoursFirst returns false).
  [Fact]
  public void The_iron_over_the_notch_runs_out_faster_than_the_melt_adds() {
    Stood stood = Stand(cupola: false);
    SpillRig.Register(stood.World);
    IFurnaceTap tap = stood.Furnace.TapAt(stood.Furnace.SlagTapPos!)!;
    stood.World.Accessor.SetBlock(0, tap.SpoutPos()!);
    stood.World.Accessor.RemoveBlockEntity(tap.SpoutPos()!);
    Floor(stood.World, tap.SpoutPos()!);
    Burn(stood);
    Pool(stood, 10.5);
    double most = 0;

    for (int s = 0; s < 200; s++) {
      stood.Furnace.Pool.AddLiquid(PoolMaterial.Iron, 93, 1500f);
      stood.Furnace.Pool.AddLiquid(PoolMaterial.Slag, 3, 1500f);
      Drain(stood);
      most = Math.Max(
        most,
        stood.Furnace.Pool.TopBand(stood.Furnace.PoolCells.Count)
      );
    }

    Assert.True(most < 12, $"the pool reached band {most:F1}");
    Assert.True(stood.Furnace.BlownIn);
  }
}
