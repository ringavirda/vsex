using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.KilnRoastTests;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The kiln's fire: a flame at an open eye lights its column, a column burns by its eye's air, and the
/// kiln goes out when nothing burns.
/// </summary>
[Collection(FurnaceConfigCollection.Name)]
public class KilnFireTests {
  #region Lighting

  // Fails when the torch lights a fixed column: the other seven eyes then light nothing.
  [Fact]
  public void Torch_lights_its_column() {
    var (kiln, eyes) = Stood();
    foreach (var (column, eye) in eyes) {
      Lay(kiln, column, 2, Fuel(IiexValues.KilnRoastC));
      eye.ToggleMain();
    }

    int lit = 0;
    foreach (var (column, eye) in eyes) {
      Assert.True(kiln.TryLightFromTap(eye.Pos));
      Assert.Equal(++lit, kiln.LitColumns);
    }
    Assert.Equal(FurnaceState.Firing, kiln.State);
  }

  // Fails when the eye's light waits past the end of the game's hold (mutant: OnTryIgniteBlockOver returns under
  // IgniteHoldSeconds - 0.05f): a torch's hold ends at 3.2 s and lights the column at once.
  [Fact]
  public void A_flame_held_at_an_open_eye_lights_its_column_where_the_hold_ends() {
    var (kiln, eyes, rig) = StoodIn();
    BlockEntityKilnEye eye = eyes[Column];
    eye.ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC));
    var door = TestBlocks.Configure(
      new BlockChargeDoor(),
      "iiex:furnace-kilneye-left-n",
      799,
      ("type", "kilneye")
    );
    EntityAgent flame = rig.World.Player().Entity;
    var handling = EnumHandling.PassThrough;

    Assert.Equal(
      EnumIgniteState.Ignitable,
      door.OnTryIgniteBlock(flame, eye.Pos, 3.9f)
    );
    Assert.Equal(0, kiln.LitColumns);
    Assert.Equal(
      EnumIgniteState.IgniteNow,
      door.OnTryIgniteBlock(flame, eye.Pos, 4f)
    );
    door.OnTryIgniteBlockOver(flame, eye.Pos, 3.2f, ref handling);
    Assert.Equal(1, kiln.LitColumns);
  }

  // Fails when the open check is removed: a flame at a shut door then lights the column.
  [Fact]
  public void Shut_eye_refuses_the_torch() {
    var (kiln, eyes) = Stood();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC));

    Assert.False(kiln.TryLightFromTap(eyes[Column].Pos));
    Assert.Equal(0, kiln.LitColumns);
    Assert.Equal(FurnaceState.Idle, kiln.State);
  }

  // Fails when the full-charge condition is kept: a kiln with one band in one column then refuses the flame.
  [Fact]
  public void Lights_at_any_fill() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC));

    Assert.True(kiln.TryLightFromTap(eyes[Column].Pos));
    Assert.Equal(1, kiln.LitColumns);
  }

  // Fails when the bottom-band check is removed: a column resting on roasted ore then lights.
  [Fact]
  public void Bottom_band_not_kilncharge_refused() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    kiln.ChargeColumnAt(Column.X, Column.Z)!.Push(Roasted, 2, 20f, default);
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC));

    Assert.False(kiln.TryLightFromTap(eyes[Column].Pos));
    Assert.Equal(0, kiln.LitColumns);
  }

  // Fails when a lit column is dropped on the kiln's say rather than its own: a spent column then stays lit while another burns, and the charge laid on it catches with no flame.
  [Fact]
  public void Spent_column_goes_out_while_another_burns() {
    var (kiln, eyes) = Stood();
    (int X, int Z) spent = Column;
    (int X, int Z) burning = eyes.Keys.First(c => c != spent);
    eyes[spent].ToggleMain();
    eyes[burning].ToggleMain();
    float fuel = Fuel(IiexValues.KilnRoastC);
    Lay(kiln, spent, 2, fuel);
    Lay(kiln, burning, kiln.Shaft().Capacity(burning.X, burning.Z), fuel);
    Assert.True(kiln.TryLightFromTap(eyes[spent].Pos));
    Assert.True(kiln.TryLightFromTap(eyes[burning].Pos));

    Fire(kiln, Seconds(2 * fuel));
    Fire(kiln, IiexValues.KilnFireOutSec + 1f);

    Assert.Equal(1, kiln.LitColumns);
    Assert.Equal(FurnaceState.Firing, kiln.State);
    Lay(kiln, spent, 2, fuel);
    Fire(kiln, 10f);
    Assert.Equal(fuel, Bands(kiln, spent)[1].Mix.Fuel, 1e-6f);
    Assert.False(kiln.CanLightColumn(spent) && kiln.LitColumns == 2);
  }

  // Fails when a lit column is dropped from the lit set once its fire zone holds no fuel: the charge laid on it then lies cold.
  [Fact]
  public void Charge_on_a_burning_column_catches() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    float fuel = Fuel(IiexValues.KilnRoastC);
    Lay(kiln, Column, 2, fuel);
    Assert.True(kiln.TryLightFromTap(eyes[Column].Pos));
    Fire(kiln, Seconds(2 * fuel));
    Assert.Equal(Roasted, Bands(kiln, Column)[0].Material);

    Lay(kiln, Column, 2, fuel);
    Fire(kiln, 10f);

    Assert.True(Bands(kiln, Column)[1].Mix.Fuel < fuel);
    Assert.Equal(1, kiln.BurningColumns);
  }

  // Fails when the retort's self-lighting is inherited: a hot, full kiln then catches with no flame.
  [Fact]
  public void Hot_kiln_never_lights_itself() {
    var (kiln, _) = Stood();
    foreach (var (column, _) in kiln.ShaftColumns)
      Lay(
        kiln,
        column,
        kiln.Shaft().Capacity(column.X, column.Z),
        Fuel(IiexValues.KilnRoastC)
      );
    ReflectionHelpers.SetProperty(kiln, "_internalTemp", 1000f);

    Assert.False(
      (bool)ReflectionHelpers.Invoke(kiln, "TryIgniteCharge", new object())!
    );
  }

  // Fails when the melt delay is the firebox's 2.5 hours: the roast then waits that long after lighting.
  [Fact]
  public void Roast_starts_at_lighting() {
    var (kiln, _) = Stood();

    Assert.Equal(
      0f,
      (float)ReflectionHelpers.GetProperty(kiln, "MeltStartDelayHours")!
    );
  }

  #endregion

  #region Air and banking

  // Fails when the register's factor is ignored: a shut door with the register open then burns as fast as an open one.
  [Fact]
  public void Register_open_burns_half() {
    var (kiln, eyes) = Stood();
    float fuel = Fuel(IiexValues.KilnRoastC);
    Lay(kiln, Column, 2, fuel);
    eyes[Column].ToggleMain();
    Assert.True(kiln.TryLightFromTap(eyes[Column].Pos));
    eyes[Column].ToggleMain();
    eyes[Column].ToggleRegister();

    Fire(kiln, 20f);

    Assert.Equal(
      fuel - (20f * IiexValues.KilnFuelBurnPerSecond * 0.5f / 2f),
      Bands(kiln, Column)[0].Mix.Fuel,
      1e-6f
    );
  }

  // Fails when a banked column holds its heat: it then stays lit however long its register is shut.
  [Fact]
  public void Banked_column_cools_and_goes_out() {
    var (kiln, eyes) = Stood();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC), temperature: 450f);
    eyes[Column].ToggleMain();
    Assert.True(kiln.TryLightFromTap(eyes[Column].Pos));
    eyes[Column].ToggleMain();

    Fire(kiln, 10f);
    Assert.Equal(1, kiln.LitColumns);
    Assert.Equal(
      450f - (10f * IiexValues.KilnCoolPerSecond),
      Bands(kiln, Column)[0].Temperature,
      0.01f
    );
    Assert.Equal(FurnaceState.Firing, kiln.State);

    Fire(kiln, 20f);

    Assert.Equal(0, kiln.LitColumns);
    Assert.Equal(FurnaceState.Idle, kiln.State);
    Assert.Equal(2, kiln.ChargeColumnAt(Column.X, Column.Z)!.TotalUnits);
  }

  #endregion

  #region Going out

  // Fails when the out kiln's bands snap to ambient: the band then loses all its heat in one step.
  [Fact]
  public void Out_kiln_cools_over_game_time() {
    var (kiln, _) = Stood();
    kiln.ChargeColumnAt(Column.X, Column.Z)!.Push(Roasted, 2, 700f, default);

    ReflectionHelpers.Invoke(kiln, "CoolBands", 10f);

    Assert.Equal(
      700f - (10f * IiexValues.KilnCoolPerSecond),
      Bands(kiln, Column)[0].Temperature,
      0.01f
    );
  }

  // Fails when KilnFireOutSec is ignored: the kiln then goes out the step its fuel is spent, or never.
  [Fact]
  public void Goes_out_with_no_fuel_in_any_open_zone() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    float fuel = Fuel(IiexValues.KilnRoastC);
    Lay(kiln, Column, 2, fuel);
    Assert.True(kiln.TryLightFromTap(eyes[Column].Pos));

    Fire(kiln, Seconds(2 * fuel));
    Assert.Equal(FurnaceState.Firing, kiln.State);
    Fire(kiln, IiexValues.KilnFireOutSec / 2f);
    Assert.Equal(FurnaceState.Firing, kiln.State);
    Fire(kiln, IiexValues.KilnFireOutSec);

    Assert.Equal(FurnaceState.Idle, kiln.State);
    Assert.Equal(0, kiln.LitColumns);
  }

  // Fails when the structure is not read in the cycle: a lit kiln with a wall mined out then keeps roasting.
  [Fact]
  public void Broken_kiln_goes_out() {
    var (kiln, eyes, rig) = StoodIn();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC));
    Assert.True(kiln.TryLightFromTap(eyes[Column].Pos));
    Assert.Equal(FurnaceState.Firing, kiln.State);
    BlockPos brick = rig
      .Cells.First(c =>
        !c.Pos.Equals(kiln.Pos)
        && rig.World.GetBlock(c.Pos).Id != 0
        && rig.World.Accessor.GetBlockEntity(c.Pos) == null
      )
      .Pos;
    rig.World.Accessor.SetBlock(0, brick);
    rig.World.AdvanceBlockEntityTime(3000);
    Assert.False(kiln.StructureComplete);

    Fire(kiln, 10f);

    Assert.Equal(FurnaceState.Idle, kiln.State);
    Assert.Equal(0, kiln.LitColumns);
    Assert.Equal(2, Bands(kiln, Column).Sum(b => b.Units));
    Assert.Equal(Charge, Bands(kiln, Column)[0].Material);
  }

  // Fails when the firebox's charge floor is inherited: a quarter-full kiln then counts as disrupted.
  [Fact]
  public void Quarter_full_kiln_stays_lit() {
    var (kiln, _) = Stood();
    int quarter = (int)(
      kiln.ShaftColumns.Sum(c => kiln.Shaft().Capacity(c.Key.X, c.Key.Z)) / 4
    );
    Lay(kiln, Column, quarter, Fuel(IiexValues.KilnRoastC));

    int floor = (int)ReflectionHelpers.GetProperty(kiln, "DisruptionMixFloor")!;

    Assert.True(quarter >= floor);
  }

  #endregion
}
