using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using BoilerState = IronIndustryExpanded.Structures.Steam.Boilers.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the Cornish lever safety valve: its setting, blow-off, reseat and readout.</summary>
public class BoilerSafetyValveTests {
  // 600 L of water leaves 1000 L of steam space, so steam litres / 1000 is the pressure in atm.
  private static BoilerRig Rig(float atm, bool fitted = true, int notch = 0) =>
    new BoilerRig()
      .SetWater(600f)
      .SetSteam(atm * 1000f)
      .SetSafetyValve(fitted, notch);

  private static string Hud(BoilerRig rig) {
    var sb = new StringBuilder();
    rig.Be.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  // Fails when the valve lifts under its setting, or reads the notch step as anything but 0.5 atm.
  [Theory]
  [InlineData(2.99f, 0)]
  [InlineData(3.49f, 1)]
  [InlineData(3.99f, 2)]
  public void The_valve_holds_under_its_setting(float atm, int notch) {
    var rig = Rig(atm, notch: notch);

    rig.BlowSafetyValve(0.1f);

    Assert.Equal(atm * 1000f, rig.SteamVolume, 2);
    Assert.False(rig.SafetyValveOpen);
  }

  // Fails when the valve ignores the setting (`>=` made `>`), or stays seated when unfitted.
  [Theory]
  [InlineData(3.0f, 0)]
  [InlineData(4.0f, 2)]
  public void The_valve_blows_at_its_setting(float atm, int notch) {
    var rig = Rig(atm, notch: notch);

    rig.BlowSafetyValve(0.1f);

    Assert.Equal(atm * 1000f - 12.8f, rig.SteamVolume, 2);
    Assert.True(rig.SafetyValveOpen);
  }

  // Fails when a blank seat vents.
  [Fact]
  public void A_blank_seat_never_blows() {
    var rig = Rig(4.5f, fitted: false);

    rig.BlowSafetyValve(1f);

    Assert.Equal(4500f, rig.SteamVolume, 2);
  }

  // Fails when the vent is not capped at SafetyValveVentRate x dt.
  [Fact]
  public void The_vent_is_capped_at_the_rate() {
    var rig = Rig(4.5f);

    rig.BlowSafetyValve(0.5f);

    Assert.Equal(
      4500f - IiexValues.SafetyValveVentRate * 0.5f,
      rig.SteamVolume,
      2
    );
  }

  // Fails when the hysteresis is dropped: the valve then seats the moment the pressure is under its setting.
  [Fact]
  public void An_open_valve_keeps_blowing_under_its_setting() {
    var rig = Rig(3.0f);
    rig.BlowSafetyValve(0.1f);
    float afterFirst = rig.SteamVolume;

    rig.BlowSafetyValve(0.1f);

    Assert.Equal(afterFirst - 12.8f, rig.SteamVolume, 2);
  }

  // Fails when the valve vents past, or short of, the setting minus SafetyValveBlowdown, or stays open there.
  [Fact]
  public void The_valve_reseats_at_the_setting_less_the_blowdown() {
    var rig = Rig(3.0f);

    rig.BlowSafetyValve(1f);

    float reseat = 3.0f - IiexValues.SafetyValveBlowdown;
    Assert.Equal(reseat * 1000f, rig.SteamVolume, 2);
    Assert.False(rig.SafetyValveOpen);

    rig.SetSteam(2970f);
    rig.BlowSafetyValve(1f);
    Assert.Equal(2970f, rig.SteamVolume, 2);
  }

  // Fails when the notch limit stops tracking the rating: the 5.0 atm rating is notch 4.
  [Fact]
  public void The_notch_limit_is_the_highest_setting_within_the_rating() {
    var rig = new BoilerRig();

    Assert.Equal(4, rig.Be.SafetyValveMaxNotch);
  }

  // Fails when the seat cell stops resolving to (0,2,-6) through the structure angle.
  [Fact]
  public void The_seat_is_two_up_and_six_back_of_the_principal() {
    var rig = new BoilerRig();

    Assert.Equal(
      rig.Be.Pos.AddCopy(0, 2, -6),
      rig.Block.SafetyValveWorldPos(rig.Be.Pos)
    );
  }

  // Fails when fitted, notch or the lifted state is not saved and synced.
  [Fact]
  public void The_valve_state_survives_a_tree_round_trip() {
    var src = Rig(4.0f, notch: 2);
    src.BlowSafetyValve(0.1f);
    var tree = new TreeAttribute();
    src.Be.ToTreeAttributes(tree);

    var dst = new BoilerRig();
    dst.Be.FromTreeAttributes(tree, dst.World.World);

    Assert.True(dst.Be.SafetyValveFitted);
    Assert.Equal(2, dst.Be.SafetyValveNotch);
    Assert.True(dst.SafetyValveOpen);
  }

  // Fails when the fitted line does not name the setting, its notch counted from 1, and the notch count.
  [Fact]
  public void The_HUD_names_a_fitted_valve() {
    var rig = Rig(1f, notch: 2);

    string hud = Hud(rig);

    Assert.DoesNotContain("safetyvalveblank", hud);
    Assert.DoesNotContain("blowingoff", hud);
    TestLang
      .Service.Received()
      .Get(
        "iiex:boiler-info-safetyvalve",
        Arg.Is<object[]>(a =>
          a.Length == 3
          && (string)a[0] == ExMeasure.Pressure(4.0f)
          && (int)a[1] == 3
          && (int)a[2] == rig.Be.SafetyValveMaxNotch + 1
        )
      );
  }

  // Fails when a blank seat is not shown.
  [Fact]
  public void The_HUD_shows_a_blank_seat() {
    string hud = Hud(Rig(1f, fitted: false));

    Assert.Contains("iiex:boiler-info-safetyvalveblank", hud);
  }

  // Fails when the blow-off line is missing while the valve blows, or stays after it seats.
  [Fact]
  public void The_HUD_shows_the_blow_off_only_while_blowing() {
    var rig = Rig(4.5f);
    Assert.DoesNotContain("blowingoff", Hud(rig));

    ReflectionHelpers.SetField(rig.Be, "_safetyValveRate", 64f);

    Assert.Contains("iiex:boiler-info-blowingoff", Hud(rig));
  }

  // Fails when an opened man hatch leaves the valve lifted and its blow-off rate standing.
  [Fact]
  public void An_open_man_hatch_stops_the_blow_off() {
    var rig = Rig(4.5f).SetState(BoilerState.Boiling);
    rig.Tick(0.5f);
    Assert.True(rig.SafetyValveRate > 0f);

    rig.Be.ToggleManHatch();
    rig.Tick(0.5f);

    Assert.Equal(0f, rig.SafetyValveRate);
    Assert.False(rig.SafetyValveOpen);
  }
}
