using System;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A blast furnace whose every column is hung while blast passes melts its zone's burden with the coke it
/// burns, at the flame's temperature.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class HungZoneMeltTests {
  private const int Box = ItemChargingBox.ItemMeasure;

  /// <summary>A worked furnace whose blast has dropped to 150 L/s, under what keeps the flame at the melt line.</summary>
  private static ColdBlastFurnaceRig Hung() {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    ).PressuriseBlast(blowerLps: 398f);
    rig.LayBedFromDoor();
    rig.FillFromDoor(Box, 5 * Box);
    rig.BlowIn();
    Assert.True(rig.RunUntil(s => s.MoltenIron > 1000, 4000) > 0);
    rig.PressuriseBlast(blowerLps: 150f);
    Assert.True(
      rig.RunUntil(r => r.HungColumns == r.Core.ShaftColumns.Count, 600) > 0
    );
    return rig;
  }

  /// <summary>Fails with the hung zone's melt not run: the coke falls and the burden stands.</summary>
  [Fact]
  public void A_hung_zone_under_blast_burns_coke_and_burden_in_the_charge_ratio() {
    var rig = Hung();
    float coke = rig.Core.ZoneCarbonUnits;
    float burden = rig.Core.ZoneBurdenUnits;

    rig.RunLive(600);

    Assert.Equal(rig.Core.ShaftColumns.Count, rig.HungColumns);
    float cokeFallen = coke - rig.Core.ZoneCarbonUnits;
    float burdenFallen = burden - rig.Core.ZoneBurdenUnits;
    Assert.True(cokeFallen > 0f);
    Assert.InRange(
      burdenFallen / cokeFallen,
      0.9f * burden / coke,
      1.1f * burden / coke
    );
  }

  /// <summary>Fails with the make line shown on a lit furnace that is not melting.</summary>
  [Fact]
  public void A_hung_zone_states_no_make() {
    var rig = Hung().RunLive(1);
    var board = new System.Text.StringBuilder();
    rig.CoreInfo();
    rig.Hopper.GetBlockInfo(rig.World.Player().Player, board);

    Assert.Contains("bf-info-charge", board.ToString());
    Assert.DoesNotContain("bf-info-makerate", board.ToString());
  }

  /// <summary>Fails with the hung melt run whether or not blast passes.</summary>
  [Fact]
  public void A_hung_zone_without_blast_melts_nothing() {
    var rig = Hung().CutBlast().RunLive(2);
    float coke = rig.Core.ZoneCarbonUnits;
    float burden = rig.Core.ShaftBurdenUnits;
    float pooled = rig.MoltenIron + rig.MoltenSlag;

    rig.RunLive(600);

    Assert.Equal(rig.Core.ShaftColumns.Count, rig.HungColumns);
    Assert.True(rig.Core.ZoneCarbonUnits < coke);
    Assert.Equal(burden, rig.Core.ShaftBurdenUnits);
    Assert.Equal(pooled, rig.MoltenIron + rig.MoltenSlag);
  }

  /// <summary>Fails with the hung melt run over a rejected charge.</summary>
  [Fact]
  public void A_hung_zone_holding_a_rejected_charge_melts_nothing() {
    var rig = Hung();
    var (x, z) = rig.ColumnKeys[0];
    rig.Core.ChargeColumnAt(x, z)!
      .Push("iiex:pig", 1, 20f, default, rig.Core.MeltingZoneRound + 20);
    rig.RunLive(1);
    float burden = rig.Core.ShaftBurdenUnits;
    float coke = rig.Core.ZoneCarbonUnits;

    rig.RunLive(600);

    Assert.True(rig.Core.ZoneCarbonUnits < coke);
    Assert.Equal(burden, rig.Core.ShaftBurdenUnits);
  }

  /// <summary>Fails with the slag of the melt not pooled.</summary>
  [Fact]
  public void What_melts_over_a_hang_and_out_of_it_is_what_the_burden_held() {
    var rig = Hung();
    BurdenMix mix = ColdBlastFurnaceScenes.Bed;
    float iron = PerUnit(rig, "ProductPerUnit", mix);
    float slag =
      PerUnit(rig, "SlagPerUnit", mix)
      + PerUnit(rig, "SlaggedIronPerUnit", mix);
    int burden = rig.BurdenUnits;
    float pooledIron = rig.MoltenIron;
    float pooledSlag = rig.MoltenSlag;

    Assert.True(rig.RunUntil(r => burden - r.BurdenUnits >= 5, 30000) > 0);
    Assert.Equal(rig.Core.ShaftColumns.Count, rig.HungColumns);
    int hungFallen = burden - rig.BurdenUnits;
    rig.PressuriseBlast(blowerLps: 398f).RunLive(240);

    Assert.Equal(0, rig.HungColumns);
    int fallen = burden - rig.BurdenUnits;
    Assert.True(fallen > hungFallen);
    // One unit either way for the fraction not yet poolable.
    Assert.InRange(
      rig.MoltenIron - pooledIron,
      (fallen * iron) - 1f,
      (fallen * iron) + 1f
    );
    Assert.InRange(
      rig.MoltenSlag - pooledSlag,
      (fallen * slag) - 1f,
      (fallen * slag) + 1f
    );
  }

  /// <summary>Charges a round of one box of coke and five of burden through the tunnel door while the shaft has room,
  /// a box waiting in the door's tank until it has dripped in.</summary>
  /// <param name="next">The box of the round to load next, 0 for its coke.</param>
  internal static void KeepFull(ColdBlastFurnaceRig rig, ref int next) {
    for (int guard = 0; guard < 400; guard++) {
      if (rig.Hopper.TankCount == 0) {
        if (next == 0 && rig.ColumnUnits + 144 > 1100)
          return;
        var item = (Item)
          ReflectionHelpers.GetField(
            rig,
            next == 0 ? "_cokeItem" : "_burdenItem"
          )!;
        var stack = new ItemStack(item, Box);
        if (next > 0)
          Burden.Write(stack, ColdBlastFurnaceScenes.Bed);
        rig.Hopper.Toggle();
        bool took = rig.Hopper.TryDeposit(
          new DummySlot(stack),
          wholeStack: true
        );
        rig.Hopper.Toggle();
        if (!took)
          return;
        next = next == 5 ? 0 : next + 1;
      }
      int before = rig.ColumnUnits;
      rig.Hopper.Toggle();
      ReflectionHelpers.Invoke(rig.Hopper, "OnServerTick", 1f);
      rig.Hopper.Toggle();
      if (rig.ColumnUnits == before)
        return;
    }
  }

  private static float PerUnit(
    ColdBlastFurnaceRig rig,
    string method,
    BurdenMix mix
  ) => (float)ReflectionHelpers.Invoke(rig.Core, method, mix)!;

  /// <summary>43 game hours of a blower at 334 L/s wandering 20 % each way, the shaft kept full, hang no spell of over
  /// 3 game hours after the first ten. Fails with the hung zone's melt not run and the hearth taking a cooler flame at
  /// once, both together.</summary>
  [Fact]
  public void A_weak_wavering_blast_never_hangs_for_long() {
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    ).PressuriseBlast(blowerLps: 334f);
    rig.LayBedFromDoor();
    rig.LayDoorRound(Box, 5 * Box);
    rig.LayDoorRound(Box, 5 * Box);
    rig.BlowIn();

    var random = new Random(7);
    int next = 0;
    float drift = 0f;
    int spell = 0;
    int longest = 0;
    for (int t = 0; t < 43 * 120; t++) {
      KeepFull(rig, ref next);
      drift = Math.Clamp(
        drift + ((float)(random.NextDouble() - 0.5) * 0.4f),
        -1f,
        1f
      );
      rig.PressuriseBlast(blowerLps: 334f * (1f + (0.2f * drift))).RunLive(1);
      rig.DrainPool();
      spell = t >= 10 * 120 && rig.HungColumns > 0 ? spell + 1 : 0;
      longest = Math.Max(longest, spell);
    }

    Assert.InRange(longest, 0, 3 * 120);
  }
}
