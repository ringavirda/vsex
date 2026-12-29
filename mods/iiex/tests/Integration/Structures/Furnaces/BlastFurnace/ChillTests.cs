using System;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The chill: under-coked burden reaches a raceway too cold to melt, hangs in place, and stops the
/// column above it from descending.
/// </summary>
[Collection(FurnaceConfigCollection.Name)]
public class ChillTests {
  #region Scenes

  /// <summary>Comfortably over the 1482 C melt line; burden this hot renders.</summary>
  private const float Molten = 1600f;

  /// <summary>Comfortably under the melt line, but not ambient.</summary>
  private const float Chilled = 900f;

  private const int GameHour = 120;

  private const float FullBlast = 400f;

  /// <summary>Over the starvation floor, its flame under the melt line.</summary>
  private const float WeakBlast = 150f;

  /// <summary>A complete, blown furnace with a hot hearth: a bed of coke lit and drawing, then eight rounds of burden laid course by
  /// course over it, column 0 at <paramref name="firstTemp"/>, the rest at <paramref name="restTemp"/>. The burden is
  /// laid after the blow-in because the lighting tick reads no blast and would cool every band to the chamber.</summary>
  private static ColdBlastFurnaceRig Scene(float firstTemp, float restTemp) {
    var scene = ColdBlastFurnaceScenes.Complete(charge: -1);
    var keys = scene.ColumnKeys;

    foreach (var (x, z) in keys)
      scene.LayCourseInto(x, z, 2, 0, crucible: false);
    scene.PressuriseBlast().RunLive(2);
    ReflectionHelpers.SetProperty(scene.Core, "_internalTemp", Molten);

    for (int i = 0; i < keys.Count; i++) {
      float temp = i == 0 ? firstTemp : restTemp;
      scene.LayCourseInto(
        keys[i].X,
        keys[i].Z,
        0,
        13,
        burdenTemp: temp,
        crucible: false
      );
      scene.LayCourseInto(
        keys[i].X,
        keys[i].Z,
        3,
        13,
        rounds: 7,
        burdenTemp: temp,
        crucible: false
      );
    }

    return scene.RunLive(1);
  }

  /// <summary>A complete, blown furnace laid in one go with every burden band at <see cref="Chilled"/>, lit and
  /// drawing after two ticks.</summary>
  private static ColdBlastFurnaceRig ChilledScene() {
    var scene = ColdBlastFurnaceScenes.Complete(charge: -1);
    foreach (var (x, z) in scene.ColumnKeys)
      scene.LayCourseInto(
        x,
        z,
        2,
        14,
        rounds: 8,
        burdenTemp: Chilled,
        crucible: false
      );

    // The first tick lights the furnace, the second draws the blast: every read under test is derived.
    return scene.PressuriseBlast().RunLive(2);
  }

  #endregion

  #region A hang is per column

  /// <summary>The column whose raceway burden is under the melt line hangs; its neighbours over
  /// the line do not.</summary>
  [Fact]
  public void The_column_whose_raceway_burden_is_below_the_melt_line_is_the_one_that_hangs() {
    var scene = Scene(firstTemp: Chilled, restTemp: Molten);
    var keys = scene.ColumnKeys;

    Assert.True(
      scene.IsHung(keys[0].X, keys[0].Z),
      "the chilled column should hang"
    );
    for (int i = 1; i < keys.Count; i++)
      Assert.False(
        scene.IsHung(keys[i].X, keys[i].Z),
        $"column {i} carries burden over the melt line and must not hang"
      );
    Assert.Equal(1, scene.HungColumns);
  }

  /// <summary>A melting zone holding no burden at all is not hung, and burns on at the air's rate. Fails with a zone that holds no burden counted hung (the burden test read true on a missing band).</summary>
  [Fact]
  public void A_zone_with_no_burden_in_it_at_all_is_not_hung() {
    var scene = ColdBlastFurnaceScenes.Complete(charge: -1);

    foreach (var (x, z) in scene.ColumnKeys)
      scene.LayCourseInto(x, z, 32, 0);

    float carbon = scene.CarbonUnits;
    scene.PressuriseBlast().RunLive(600);

    Assert.NotEqual(FurnaceState.Idle, scene.State);
    Assert.Equal(0, scene.HungColumns);
    Assert.True(
      scene.CarbonUnits < carbon,
      $"a coke-only zone should burn; {carbon} -> {scene.CarbonUnits}"
    );
  }

  /// <summary>The hang is derived, so a furnace that is out reports none however cold its
  /// columns are.</summary>
  [Fact]
  public void A_furnace_that_is_out_reports_no_hang_however_cold_its_columns_are() {
    var scene = ChilledScene();
    Assert.True(
      scene.HungColumns > 0,
      "a wholly chilled shaft should hang while it is lit"
    );

    scene.PutOut();
    Assert.Equal(FurnaceState.Idle, scene.State);

    Assert.Equal(0, scene.HungColumns);
    foreach (var (x, z) in scene.ColumnKeys)
      Assert.False(scene.IsHung(x, z));
  }

  #endregion

  #region The melt walk and the state label read the same band

  /// <summary><c>MeltBurden</c> stops at the first burden band it cannot melt, and
  /// <c>AtMeltingTemperature</c> must read that same band.</summary>
  [Fact]
  public void Hot_burden_stranded_above_a_chilled_band_does_not_make_the_furnace_Melting() {
    var scene = ColdBlastFurnaceScenes.Complete(charge: -1);

    // [fuel 16, 8 items][burden 4 cold][burden 12 hot], inside one 32-unit raceway slice, laid rich.
    foreach (var (x, z) in scene.ColumnKeys) {
      scene.LayCourseInto(x, z, 16, 4, burdenTemp: Chilled, crucible: false);
      scene.LayCourseInto(x, z, 0, 12, burdenTemp: Molten);
      scene.LayCourseInto(x, z, 16, 24, rounds: 3, burdenTemp: Molten);
    }

    scene.PressuriseBlast().RunLive(10);

    // Lit: not passing because the furnace is dead.
    Assert.NotEqual(FurnaceState.Idle, scene.State);

    // Control: AtMeltingTemperature ANDs flame-over-line with burden-over-line.
    Assert.True(
      scene.Heat.TProcess > IiexValues.BfIronMeltingPoint,
      $"the flame must be over the melt line or the claim below is vacuous; T_process was {scene.Heat.TProcess} C"
    );

    // The cold band decides, even with 24 units of molten-hot burden sitting on top of it.
    Assert.NotEqual(FurnaceState.Melting, scene.State);
    // The column reports it as a hang.
    Assert.Equal(scene.ColumnKeys.Count, scene.HungColumns);

    // It renders nothing.
    float ironBefore = scene.MoltenIron;
    scene.RunLive(30);
    Assert.Equal(ironBefore, scene.MoltenIron, 3);
  }

  #endregion

  #region The whole stockline

  /// <summary>When every column hangs the furnace stops melting and burns nothing: the derived state
  /// falls to <c>Firing</c> and the stock stands. Fails with a hung zone whose carbon burns on.</summary>
  [Fact]
  public void A_wholly_hung_shaft_stops_melting_and_burns_nothing() {
    var scene = ChilledScene();

    Assert.Equal(scene.ColumnKeys.Count, scene.HungColumns);
    Assert.NotEqual(FurnaceState.Idle, scene.State);
    Assert.NotEqual(FurnaceState.Melting, scene.State);

    float iron = scene.MoltenIron;
    float carbon = scene.CarbonUnits;
    int stock = scene.ColumnUnits;
    bool wasHung = true;
    int heldTicks = 0;
    scene.RunLive(
      1200,
      s => {
        if (wasHung) {
          Assert.Equal(iron, s.MoltenIron, 3); // it renders nothing
          Assert.Equal(carbon, s.CarbonUnits, 3);
          Assert.Equal(stock, s.ColumnUnits);
          heldTicks++;
        }
        wasHung = s.HungColumns == s.ColumnKeys.Count;
        iron = s.MoltenIron;
        carbon = s.CarbonUnits;
        stock = s.ColumnUnits;
      }
    );

    Assert.True(
      heldTicks > 100,
      $"the shaft stayed wholly hung {heldTicks} ticks"
    );
  }

  #endregion

  #region Getting a chilled charge back out

  /// <summary>A chilled column is dug out with a shovel through the shaft wall, a left-click, and the burden comes
  /// back with its grade intact.</summary>
  [Fact]
  public void A_chilled_column_can_be_dug_out_through_the_wall_and_the_burden_keeps_its_grade() {
    var scene = ChilledScene();
    Assert.Equal(scene.ColumnKeys.Count, scene.HungColumns); // the premise: it really is stuck

    BurdenMix charged = ColdBlastFurnaceScenes.Bed;
    var (x, z) = scene.ColumnKeys[0];

    // The lowest charge block of that column, searched rather than named.
    BlockEntityChargePile? pile = null;
    for (int y = 0; y < 8 && pile == null; y++)
      pile = scene.PileAtLocal(x, y, z);
    Assert.NotNull(pile);
    int before = scene.ColumnUnitsAt(x, z);
    scene.World.Drops.Clear();

    pile.Block.OnBlockBroken(scene.World.World, pile.Pos, ShovelPlayer());

    // It came back as burden of the grade that went in.
    Assert.NotEmpty(scene.World.Drops);
    ItemStack? burden = scene.World.Drops.Find(Burden.Is);
    Assert.NotNull(burden);
    Assert.Equal(charged, Burden.Read(burden));

    // The column is shorter: recovery, not duplication.
    Assert.True(
      scene.ColumnUnitsAt(x, z) < before,
      $"the column should have lost the window it gave back; {before} -> {scene.ColumnUnitsAt(x, z)}"
    );
  }

  private static IPlayer ShovelPlayer() {
    var shovel = new ItemStack(
      new Item {
        Code = new AssetLocation("game:shovel-iron"),
        Tool = EnumTool.Shovel,
        Durability = 100,
      }
    );
    var slot = new DummySlot(shovel);
    var entity = Substitute.For<EntityPlayer>();
    entity.RightHandItemSlot.Returns(slot);
    var player = Substitute.For<IPlayer>();
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    return player;
  }

  #endregion

  #region The readout

  /// <summary>Blows <paramref name="scene"/> five seconds on a blast whose flame is under the melt line, its hearth still
  /// over it.</summary>
  private static ColdBlastFurnaceRig Weakened(ColdBlastFurnaceRig scene) {
    scene.PressuriseBlast(blowerLps: WeakBlast).RunLive(5);
    Assert.True(scene.Heat.TProcess < IiexValues.BfIronMeltingPoint);
    Assert.True(scene.Temp > IiexValues.BfIronMeltingPoint);
    return scene;
  }

  /// <summary>A hang has no other symptom the player can attribute; the readout is the only
  /// diagnosis. Fails when the hang reads heating under a flame below the melt line (mutant: the hearth read for the
  /// flame, or the heating line chosen always) or hung under one over it (mutant: the heating line never chosen).
  /// </summary>
  [Fact]
  public void The_readout_names_the_hang_and_says_when_the_whole_stockline_has_gone() {
    var partial = Scene(firstTemp: Chilled, restTemp: Molten);
    MakeIron(partial);
    Assert.Contains("bf-info-chargeheating", partial.CoreInfo());
    Assert.DoesNotContain("bf-info-hung", partial.CoreInfo());

    string stuck = Weakened(partial).CoreInfo();
    Assert.Equal(1, partial.HungColumns);
    Assert.Contains("bf-info-hung", stuck);
    Assert.DoesNotContain("bf-info-hungall", stuck);
    Assert.DoesNotContain("bf-info-chargeheating", stuck);

    var whole = Scene(firstTemp: Chilled, restTemp: Chilled);
    MakeIron(whole);
    Assert.Contains("bf-info-chargeheating", whole.CoreInfo());
    Assert.Contains("bf-info-hungall", Weakened(whole).CoreInfo());

    // A furnace with nothing wrong says nothing: the line is a diagnosis, not a status field.
    var sound = Scene(firstTemp: Molten, restTemp: Molten);
    MakeIron(sound);
    Assert.DoesNotContain("bf-info-hung", sound.CoreInfo());
    Assert.DoesNotContain("bf-info-chargeheating", sound.CoreInfo());
  }

  /// <summary>A furnace that has made iron, blown at <see cref="FullBlast"/>.</summary>
  private static ColdBlastFurnaceRig Working() {
    var rig = ColdBlastFurnaceScenes
      .StandardBurden()
      .PressuriseBlast(blowerLps: FullBlast);
    Assert.True(rig.RunUntil(s => s.Core.IronMade, 2400) > 0);
    return rig;
  }

  // Fails when the warming charge reads hung (mutant: the heating line never chosen).
  [Fact]
  public void After_a_long_stop_the_readout_says_heating_until_the_charge_melts() {
    var rig = Working();
    rig.CutBlast().RunLive(6 * GameHour);
    rig.PressuriseBlast(blowerLps: FullBlast);

    int heating = 0;
    int changes = 0;
    bool last = true;
    rig.RunLive(
      5 * GameHour,
      r => {
        r.DrainPool();
        string info = FurnaceInfo.Read(r.Core);
        Assert.DoesNotContain("bf-info-hung", info);
        bool reads = info.Contains("bf-info-chargeheating");
        Assert.Equal(r.HungColumns > 0, reads);
        if (reads)
          heating++;
        if (reads != last)
          changes++;
        last = reads;
      }
    );

    Assert.InRange(heating, GameHour, 4 * GameHour);
    Assert.Equal(1, changes);
    Assert.Equal(FurnaceState.Melting, rig.State);
  }

  // Fails when a charge the flame cannot melt reads heating (mutant: the heating line chosen always).
  [Fact]
  public void A_charge_on_too_little_air_reads_hung_and_never_heating() {
    var rig = Working();
    rig.PressuriseBlast(blowerLps: WeakBlast);

    rig.RunLive(
      5 * GameHour,
      r =>
        Assert.DoesNotContain("bf-info-chargeheating", FurnaceInfo.Read(r.Core))
    );
    Assert.True(rig.Heat.TProcess < IiexValues.BfIronMeltingPoint);

    rig.RunLive(
      5 * GameHour,
      r => {
        string info = FurnaceInfo.Read(r.Core);
        Assert.Contains("bf-info-hungall", info);
        Assert.DoesNotContain("bf-info-chargeheating", info);
      }
    );
  }

  private static string Board(ColdBlastFurnaceRig scene) =>
    FurnaceInfo.Read(scene.Core, board: true);

  private static void MakeIron(ColdBlastFurnaceRig scene) =>
    ReflectionHelpers.SetField(scene.Core, "<IronMade>k__BackingField", true);

  // Fails when the hang shows before the first iron, or the top reads the make before it (mutant: AppendRunLines
  // writing the rate without IronMade), or the heating line outlives it (mutant: ChillLine not guarded on IronMade).
  [Fact]
  public void Until_the_first_iron_the_readout_shows_the_heating_line_only() {
    var heating = ChilledScene();
    string before = heating.CoreInfo();
    Assert.Contains("bf-info-firstheating", before);
    Assert.DoesNotContain("bf-info-hung", before);
    Assert.DoesNotContain("bf-info-makerate", Board(heating));

    var melting = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      melting.RunUntil(s => s.State == FurnaceState.Melting, 900) > 0,
      "the furnace should have reached Melting"
    );
    ReflectionHelpers.SetField(
      melting.Core,
      "<IronMade>k__BackingField",
      false
    );
    Assert.DoesNotContain("bf-info-makerate", Board(melting));

    MakeIron(melting);
    Assert.Contains("bf-info-makerate", Board(melting));
    MakeIron(heating);
    string after = heating.CoreInfo();
    Assert.Contains("bf-info-hungall", after);
    Assert.DoesNotContain("bf-info-firstheating", after);
  }

  // Fails when a lit furnace whose coldest zone burden is over the melt line still says it is heating (mutant: the
  // melting line not chosen at the melt line) or one under it says melting (mutant: the line chosen always).
  [Fact]
  public void Before_the_first_iron_burden_over_the_melt_line_reads_melting_and_under_it_heating() {
    string hot = Scene(firstTemp: Molten, restTemp: Molten).CoreInfo();
    Assert.Contains("bf-info-firstmelting", hot);
    Assert.DoesNotContain("bf-info-firstheating", hot);

    string cold = Scene(firstTemp: Chilled, restTemp: Molten).CoreInfo();
    Assert.Contains("bf-info-firstheating", cold);
    Assert.DoesNotContain("bf-info-firstmelting", cold);
  }

  #endregion
}
