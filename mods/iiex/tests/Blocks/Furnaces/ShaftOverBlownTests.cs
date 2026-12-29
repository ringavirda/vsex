using System;
using System.Globalization;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The blast furnace blown past its air need, and the same furnace at and under it.</summary>
[Collection(FurnaceConfigCollection.Name)]
public sealed class ShaftOverBlownTests : IDisposable {
  private readonly RigScope _rigs = new();

  public void Dispose() => _rigs.Dispose();

  private const int GameHour = 120;

  private const int Box = ItemChargingBox.ItemMeasure;

  // Charge units the shaft is kept charged to.
  private const int Stock = 1100;

  private static float Need(string fuel) =>
    fuel == ColdBlastFurnaceRig.CharcoalCode
      ? IiexValues.BfBlastNeedCharcoal
      : IiexValues.BfBlastNeedCoke;

  /// <summary>A blown-in shaft on the working round of its fuel, a bed under it, charged through its door a box at
  /// a time: a fuel box, then burden.</summary>
  private sealed class Shaft {
    public readonly ColdBlastFurnaceRig Rig;
    private readonly string _fuel;
    private readonly int _burden;
    private int _box;

    public Shaft(RigScope rigs, string fuel, float lps) {
      _fuel = fuel;
      _burden = fuel == ColdBlastFurnaceRig.CharcoalCode ? 3 : 5;
      Rig = new ColdBlastFurnaceRig(
        charge: -1,
        burden: ColdBlastFurnaceScenes.Standard
      ).PressuriseBlast(blowerLps: lps);
      Rig.LayBedFromDoor(fuel);
      Rig.LayDoorRound(Box, _burden * Box, fuel);
      Rig.LayDoorRound(Box, _burden * Box, fuel);
      Rig.BlowIn();
    }

    public void Run() {
      Charge();
      Rig.RunLive(1);
    }

    public void RunToIron() {
      for (int i = 0; i < 12 * GameHour; i++) {
        Run();
        if (Rig.DrainPool() > 0)
          return;
      }
      Assert.Fail("no iron in 12 game hours");
    }

    private void Charge() {
      var door = Rig.Hopper;
      for (int guard = 0; guard < 400; guard++) {
        if (door.TankCount == 0) {
          // A round is under 144 units.
          if (_box == 0 && Rig.ColumnUnits + 144 > Stock)
            return;
          Item item =
            _box == 0
              ? Rig.DoorFuel(_fuel)
              : (Item)ReflectionHelpers.GetField(Rig, "_burdenItem")!;
          var stack = new ItemStack(item, Box);
          if (_box > 0)
            Burden.Write(stack, ColdBlastFurnaceScenes.Bed);
          door.Toggle();
          bool took = door.TryDeposit(new DummySlot(stack), wholeStack: true);
          door.Toggle();
          if (!took)
            return;
          _box = _box == _burden ? 0 : _box + 1;
        }
        int before = Rig.ColumnUnits;
        door.Toggle();
        ReflectionHelpers.Invoke(door, "OnServerTick", 1f);
        door.Toggle();
        if (Rig.ColumnUnits == before)
          return;
      }
    }
  }

  /// <summary>The temperature of the coldest column's lowest burden band in the melting zone.</summary>
  private static float LowestBand(ColdBlastFurnaceRig s) {
    int zone = s.Core.MeltingZoneRound;
    float low = float.MaxValue;
    foreach (ChargeColumn column in s.Core.ShaftColumns.Values)
      if (
        (ChargeSegment?)
          ReflectionHelpers.Invoke(s.Core, "RacewayBurden", column, zone) is { } band
      )
        low = Math.Min(low, band.Temperature);
    return low;
  }

  // Fails when the gas over the need is held at the need's while the burn is not: the lowest band falls under the
  // melt line.
  [Theory]
  [InlineData(ColdBlastFurnaceRig.CharcoalCode)]
  [InlineData(ColdBlastFurnaceRig.CokeCode)]
  public void Two_thousand_litres_keep_the_lowest_band_over_the_melt_line(
    string fuel
  ) {
    var shaft = new Shaft(_rigs, fuel, 2000f);
    shaft.RunToIron();
    var s = shaft.Rig;

    float lowest = float.MaxValue;
    int hung = 0;
    for (int i = 0; i < 24 * GameHour; i++) {
      shaft.Run();
      s.DrainPool();
      lowest = Math.Min(lowest, LowestBand(s));
      hung += s.HungColumns;
    }

    Assert.Equal(2000f, s.Core.BlastFlowLps, 20f);
    Assert.True(
      lowest > IiexValues.BfIronMeltingPoint,
      $"the lowest band fell to {lowest} C"
    );
    Assert.Equal(0, hung);
  }

  // Fails when the burn is held at the need: twice the air makes the same iron.
  [Theory]
  [InlineData(ColdBlastFurnaceRig.CharcoalCode)]
  [InlineData(ColdBlastFurnaceRig.CokeCode)]
  public void Twice_the_need_makes_twice_the_iron(string fuel) {
    float Iron(float lps) {
      var shaft = new Shaft(_rigs, fuel, lps);
      shaft.RunToIron();
      float iron = 0f;
      for (int i = 0; i < 24 * GameHour; i++) {
        shaft.Run();
        iron += shaft.Rig.DrainPool();
      }
      return iron;
    }

    float atNeed = Iron(Need(fuel));
    float twice = Iron(2f * Need(fuel));

    Assert.InRange(twice / atNeed, 1.9f, 2.1f);
  }

  // Hearth, stack gas and the unit-weighted charge temperature, C.
  private static string Temperatures(ColdBlastFurnaceRig s) {
    var bands = s.Core.ShaftColumns.Values.SelectMany(c => c.Segments).ToList();
    float charge =
      bands.Sum(b => b.Units * b.Temperature) / bands.Sum(b => b.Units);
    return string.Create(
      CultureInfo.InvariantCulture,
      $"{s.Temp:F2} {(float)ReflectionHelpers.GetField(s.Core, "_stackGasTemp")!:F2} {charge:F2}"
    );
  }

  // Fails when the gas's growth over the need reaches a flow at or under it.
  [Theory]
  [InlineData(ColdBlastFurnaceRig.CharcoalCode, 1f, "1634.89 1574.17 1464.03")]
  [InlineData(
    ColdBlastFurnaceRig.CharcoalCode,
    0.8f,
    "1604.31 1604.31 1411.99"
  )]
  [InlineData(ColdBlastFurnaceRig.CokeCode, 1f, "1596.78 1596.78 1375.43")]
  [InlineData(ColdBlastFurnaceRig.CokeCode, 0.8f, "1567.36 1566.62 1353.28")]
  public void At_and_under_the_need_the_shaft_stands_at_its_recorded_heat(
    string fuel,
    float share,
    string recorded
  ) {
    var shaft = new Shaft(_rigs, fuel, share * Need(fuel));
    for (int i = 0; i < 10 * GameHour; i++)
      shaft.Run();

    Assert.Equal(recorded, Temperatures(shaft.Rig));
  }

  // Fails when a breached shaft, which takes no blast, has its gas scaled by the blast.
  [Fact]
  public void A_breached_shaft_stands_at_its_recorded_heat() {
    var shaft = new Shaft(
      _rigs,
      ColdBlastFurnaceRig.CokeCode,
      Need(ColdBlastFurnaceRig.CokeCode)
    );
    shaft.RunToIron();
    var s = shaft.Rig;
    s.Breach();
    s.RunLive(2 * GameHour);

    Assert.Equal(0f, s.Core.BlastFlowLps);
    Assert.Equal("1442.82 1442.82 1296.52", Temperatures(s));
  }

  // Fails when a blower's offer is counted only where the main has room for it: the second blower's is lost.
  [Fact]
  public void Two_blowers_on_one_main_reach_the_furnace_summed() {
    var s = ColdBlastFurnaceScenes
      .Complete(charge: 0)
      .JoinTuyereMains()
      .PressuriseBlast(blowerLps: 200f);
    Assert.True(s.RunUntil(r => r.State != FurnaceState.Idle, 30) > 0);
    PipeNetwork main = s.Main;
    BlockPos inlet = main.Nodes.First();

    for (long t = 1_000_000; t < 1_006_000; t += 1000) {
      s.World.World.ElapsedMilliseconds.Returns(t + 300);
      foreach (
        var producer in new[] { new BlockPos(0, -64, 0), new(1, -64, 0) }
      )
        BlastMain.Blow(main, producer, inlet, 1000f, 1f, 20f, 14f);
      s.TickAt(t + 800);
    }

    Assert.Equal(2000f, s.Core.BlastFlowLps, 20f);
  }
}
