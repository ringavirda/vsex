using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The reheat furnace putting heat back into stock: the mill refuses a piece below rolling
/// heat, and the soak keeps a schedule of round trips from dead-ending on a cold piece.</summary>
public class ReheatSoakTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>The bed cell in the heating furnace's own drawing: layer 0, column 4, row 2, against
  /// its <c>Origin(-6, -2)</c>.</summary>
  private static readonly Vec3i BedCell = new(-2, 0, 0);

  /// <summary>A reheat furnace stood at <paramref name="side"/> with a real hearth in its bed cell;
  /// its fireboxes carry <paramref name="unitsPerCell"/> of fuel, zero for unlit.</summary>
  private static (
    BlockEntityHeatingFurnace Furnace,
    BlockEntityHeatingHearth Bed,
    StructureRig Rig
  ) Stood(string side = "north", int unitsPerCell = 0) {
    var furnace = new BlockEntityHeatingFurnace();
    var bed = new BlockEntityHeatingHearth();

    StructureRig rig = Stand(
      furnace,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      side,
      complete: false
    );

    // The legend is orientation-pinned: a furnace facing south wants its hearth coded -s.
    string letter = ExOrientation.RotateOrientationToken(
      "n",
      ExOrientation.AngleFromSide(side)
    );
    BlockPos cell = rig.Cell(BedCell.X, BedCell.Y, BedCell.Z);
    bed.Pos = cell.Copy();
    rig.Occupy(
      cell,
      TestBlocks.Configure(
        new Block(),
        $"iiex:furnace-heatinghearth-{letter}",
        900,
        ("side", ExOrientation.SideFromAngle(ExOrientation.AngleFromSide(side)))
      ),
      bed
    );
    rig.Complete();

    if (unitsPerCell > 0)
      LoadFireboxes(rig, furnace, unitsPerCell);
    // Refreshes outlets once the fireboxes are loaded.
    ReflectionHelpers.Invoke(furnace, "ScanForOutlets");
    return (furnace, bed, rig);
  }

  /// <summary>A furnace whose fireboxes are full.</summary>
  private static (
    BlockEntityHeatingFurnace Furnace,
    BlockEntityHeatingHearth Bed,
    StructureRig Rig
  ) Fuelled() => Stood(unitsPerCell: FuelBedText.DefaultCellCapacity);

  private const double Second = FurnaceClock.Second;

  /// <summary>Runs <paramref name="hours"/> game hours of one-second production ticks.</summary>
  private static void Tick(BlockEntityFurnaceCore be, double hours) =>
    FurnaceClock.RunHours(be, hours);

  /// <summary>Ticks until the chamber stands 50 C over rolling heat; the stack settles it at 1015 C.</summary>
  private static void BringToHeat(BlockEntityHeatingFurnace furnace) {
    for (
      int i = 0;
      i < 900 && Internal(furnace) < IiexValues.RollingTempC + 50f;
      i++
    )
      Tick(furnace, Second);
    Assert.True(
      Internal(furnace) >= IiexValues.RollingTempC + 50f,
      $"the chamber came up to only {Internal(furnace):F0} C"
    );
  }

  /// <summary>A piece of cast stock <paramref name="cast"/> (the item's form variant) lying at
  /// <paramref name="tempC"/>, drawn and soaked as <paramref name="form"/>.</summary>
  private static ItemStack Piece(
    StructureRig rig,
    StockForm form,
    float tempC = 20f,
    string cast = "bloom"
  ) {
    Item item = rig.World.RegisterItem($"iiex:caststock-{cast}", 1500f);
    item.Attributes = new JsonObject(
      JToken.Parse($"{{ \"stockForm\": \"{form.Name}\" }}")
    );
    var stack = new ItemStack(item);
    stack.Collectible.SetTemperature(rig.World.World, stack, tempC);
    return stack;
  }

  /// <summary>How hot the piece lying in <paramref name="row"/> is, read off the bed.</summary>
  private static float TempIn(
    StructureRig rig,
    BlockEntityHeatingHearth bed,
    HearthRows.Row row
  ) =>
    bed.StockIn(row) is { } stack
      ? stack.Collectible.GetTemperature(rig.World.World, stack)
      : float.NaN;

  private static void Lay(
    BlockEntityHeatingHearth bed,
    HearthRows.Row row,
    ItemStack stack
  ) =>
    Assert.True(
      bed.TryLoad(row, new DummySlot(stack)),
      $"the bed refused a piece in {row}"
    );

  private static float Internal(BlockEntityFurnaceCore be) =>
    (float)ReflectionHelpers.GetProperty(be, "_internalTemp")!;

  #endregion

  #region The core names its bed

  /// <summary>The link the whole unit hangs off: <c>ShaftCentrePos</c> is
  /// <c>GlobalOf(ShaftCentre)</c>.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_core_resolves_the_hearth_standing_in_its_bed_cell(string side) {
    var (furnace, bed, _) = Stood(side);

    Assert.True(
      furnace.StructureComplete,
      $"the furnace did not complete at {side}"
    );
    Assert.Same(bed, furnace.Hearth);
  }

  /// <summary>The bed cell is the one the drawing puts an <c>H</c> in.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_bed_cell_is_the_rotated_shaft_centre(string side) {
    var (furnace, bed, rig) = Stood(side);

    Assert.Equal(rig.Cell(BedCell.X, BedCell.Y, BedCell.Z), bed.Pos);
    Assert.Equal(
      bed.Pos,
      (BlockPos)ReflectionHelpers.GetProperty(furnace, "ShaftCentrePos")!
    );
  }

  /// <summary>The control: a bed cell holding no hearth reads null.</summary>
  [Fact]
  public void A_furnace_with_no_hearth_in_its_bed_cell_reads_null() {
    var furnace = new BlockEntityHeatingFurnace();
    Stand(
      furnace,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );

    Assert.Null(furnace.Hearth);
  }

  #endregion

  #region A lit furnace brings its stock back to heat

  [Fact]
  public void A_cold_piece_on_a_lit_hearth_rises() {
    var (furnace, bed, rig) = Fuelled();
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));

    BringToHeat(furnace);
    Tick(furnace, 480 * Second);

    Assert.True(
      TempIn(rig, bed, HearthRows.Row.Left) > IiexValues.RollingTempC,
      $"the bar came up to only {TempIn(rig, bed, HearthRows.Row.Left):F0} C"
    );
  }

  /// <summary>A bloom reaches rolling heat when the soak law says: the chamber's settled heat, the bloom's area over
  /// volume and <c>ReheatRateKPerHour</c> give the time, and the time is 0.449 h; a tenth over it brings the bloom there and a tenth under does not.</summary>
  // Fails when SoakTick is passed ReheatRateKPerHour / 120, the old per-second rate.
  [Fact]
  public void Stock_reaches_rolling_heat_when_the_soak_law_says() {
    var stood = Stood().Furnace;
    float settled = DraughtSettle.Settles(stood, Metres(stood));
    bool Reaches(double fraction, out double lawHours) {
      var (furnace, bed, rig) = Fuelled();
      BringToHeat(furnace);
      Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));
      WorkPiece piece = WorkPiece.FromStack(bed.StockIn(HearthRows.Row.Left)!)!;
      float rate =
        IiexValues.ReheatRateKPerHour
        * RollingPass.AreaOverVolume(piece.Width, piece.Thickness);
      lawHours =
        System.Math.Log((settled - 20f) / (settled - IiexValues.RollingTempC))
        / rate;
      FurnaceClock.Jump(furnace, lawHours * fraction);
      return TempIn(rig, bed, HearthRows.Row.Left) >= IiexValues.RollingTempC;
    }

    Assert.True(Reaches(1.1, out double hours), $"law time {hours:F3} h");
    Assert.Equal(0.449, hours, 0.005);
    Assert.False(Reaches(0.9, out _));
  }

  private static float Metres(object furnace) =>
    (float)ReflectionHelpers.GetProperty(furnace, "StackHeightMetres")!;

  /// <summary>The control: an unlit furnace never crosses into its melt phase.</summary>
  [Fact]
  public void An_unlit_furnace_soaks_nothing() {
    var (furnace, bed, rig) = Stood();
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));

    Tick(furnace, 600 * Second);

    Assert.NotEqual(FurnaceState.Melting, furnace.State);
    Assert.True(
      TempIn(rig, bed, HearthRows.Row.Left) <= 20f,
      $"an unlit furnace warmed the bar to {TempIn(rig, bed, HearthRows.Row.Left):F0} C"
    );
  }

  /// <summary>The soak starts with the fire: a piece on a freshly lit hearth has gained heat within the
  /// first game hour.</summary>
  // Fails when SoakTick is skipped until the furnace has been lit 2.5 game hours.
  [Fact]
  public void A_piece_gains_heat_within_the_first_hour_of_a_lit_furnace() {
    var (furnace, bed, rig) = Fuelled();
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));

    Tick(furnace, 120 * Second);

    Assert.True(
      TempIn(rig, bed, HearthRows.Row.Left) > 400f,
      $"the bar came up to only {TempIn(rig, bed, HearthRows.Row.Left):F0} C in the first hour"
    );
  }

  /// <summary>The soak runs on after the bed is spent, for as long as the chamber stands at or over rolling heat.</summary>
  // Fails when the cooling pass gates the soak on the fire being lit.
  [Fact]
  public void A_soak_follows_the_falling_chamber_after_burn_out() {
    var (furnace, bed, rig) = Fuelled();
    FireboxTickTests.SpendBeds(furnace);
    Tick(furnace, Second);
    Assert.Equal(FurnaceState.Idle, furnace.State);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1500f);
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));

    Tick(furnace, 120 * Second);
    float warmed = TempIn(rig, bed, HearthRows.Row.Left);
    Assert.True(warmed > 400f, $"the bar came up to only {warmed:F0} C");

    Tick(furnace, 2 * 120 * Second);
    Assert.True(Internal(furnace) < IiexValues.RollingTempC);
    float settled = TempIn(rig, bed, HearthRows.Row.Left);
    Tick(furnace, 120 * Second);
    Assert.True(TempIn(rig, bed, HearthRows.Row.Left) <= settled + 1f);
  }

  /// <summary>The bed soaks three pieces at once for one fire, which is the whole of this machine's
  /// advantage over a forge.</summary>
  [Fact]
  public void Every_loaded_row_soaks() {
    var (furnace, bed, rig) = Fuelled();
    // Flanks load ahead of centre: a loaded centre blocks both flanks.
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));
    Lay(bed, HearthRows.Row.Right, Piece(rig, Stock.Bloom));
    Lay(bed, HearthRows.Row.Centre, Piece(rig, Stock.Bloom));

    BringToHeat(furnace);
    Tick(furnace, 480 * Second);

    Assert.Equal(3, bed.LoadedRows);
    Assert.Equal(3, bed.RowsAtRollingHeat);
  }

  /// <summary>The area law, measured on the machine: a thick bloom presents less surface for its bulk than
  /// a thin merchant bar.</summary>
  [Fact]
  public void A_bloom_comes_up_slower_than_a_merchant_bar() {
    var (furnace, bed, rig) = Fuelled();
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));
    Lay(
      bed,
      HearthRows.Row.Right,
      Piece(rig, Stock.MerchantBar, cast: "billet")
    );

    BringToHeat(furnace);
    Tick(furnace, 30 * Second);

    float bloomC = TempIn(rig, bed, HearthRows.Row.Left);
    float barC = TempIn(rig, bed, HearthRows.Row.Right);
    // The premise: both moved.
    Assert.True(bloomC > 20f, "neither piece soaked at all");
    Assert.True(
      barC > bloomC,
      $"merchant bar {barC:F0} C is no hotter than bloom {bloomC:F0} C"
    );
  }

  /// <summary>A piece can never come out hotter than the chamber holding it: the approach is
  /// asymptotic.</summary>
  [Fact]
  public void A_piece_never_passes_the_chamber_it_lies_in() {
    var (furnace, bed, rig) = Fuelled();
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));

    BringToHeat(furnace);
    Tick(furnace, 900 * Second);

    float reached = TempIn(rig, bed, HearthRows.Row.Left);
    // The premise again: a piece that never soaked is trivially under the chamber.
    Assert.True(reached > IiexValues.RollingTempC, "the bar never soaked");
    Assert.True(
      reached <= Internal(furnace) + 0.5f,
      $"the bar reached {reached:F0} C in a {Internal(furnace):F0} C chamber"
    );
  }

  /// <summary>A chamber run hotter than the stock's own melting point must not cook it on the
  /// bed.</summary>
  [Fact]
  public void A_piece_stops_at_its_own_melting_point() {
    var (_, bed, rig) = Fuelled();
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));

    // Past anything the heat balance can produce; the clamp is the only thing holding it.
    for (int i = 0; i < 600; i++)
      bed.SoakTick(3000f, (float)Second);

    float reached = TempIn(rig, bed, HearthRows.Row.Left);
    // The premise: it climbed most of the way there.
    Assert.True(reached > 1400f, $"the bar only reached {reached:F0} C");
    Assert.True(
      reached <= 1500f,
      $"the bar reached {reached:F0} C, past its 1500 C melting point"
    );
  }

  #endregion

  #region Break safety

  /// <summary>Every piece on the bed is unique: its own gauge, crop tally and heat.</summary>
  [Fact]
  public void Breaking_a_loaded_hearth_drops_its_pieces() {
    var (_, bed, rig) = Fuelled();
    Lay(bed, HearthRows.Row.Left, Piece(rig, Stock.Bloom));
    Lay(bed, HearthRows.Row.Right, Piece(rig, Stock.Bloom));
    rig.World.Drops.Clear();

    bed.OnBlockBroken();

    Assert.Equal(0, bed.LoadedRows);
    Assert.Equal(2, rig.World.Drops.Count);
  }

  #endregion

  #region Cast slabs

  // Fails when Draws lets the centre row take a slab, or SlabsPerCharge counts all three rows.
  [Fact]
  public void A_charge_of_cast_slabs_is_four_laid_in_the_flank_rows() {
    var (_, bed, rig) = Stood();
    Item slab = rig.World.RegisterItem("iiex:caststock-slab", 1500f);

    Assert.False(
      bed.TryLoad(HearthRows.Row.Centre, new DummySlot(new ItemStack(slab)))
    );
    Assert.True(
      bed.TryLoad(HearthRows.Row.Left, new DummySlot(new ItemStack(slab)))
    );
    Assert.True(
      bed.TryLoad(HearthRows.Row.Right, new DummySlot(new ItemStack(slab)))
    );
    Assert.Equal(2, bed.LoadedRows);
    Assert.Equal(4, HeatingHearthLayout.SlabsPerCharge);
  }

  #endregion

  #region Client side

  // Fails when HandleInteract's side check is dropped and the client lays the held piece itself.
  [Fact]
  public void A_client_click_with_a_piece_leaves_the_bed_to_the_server() {
    var world = new TestWorld();
    var bed = new BlockEntityHeatingHearth();
    var block = TestBlocks.Configure(
      new BlockHeatingHearth(),
      "iiex:furnace-heatinghearth-n",
      900,
      ("side", "north")
    );
    world.Place(Anchor, block, bed);
    world.Attach(bed);
    var player = world.Player();
    player.Hold(new ItemStack(world.RegisterItem("iiex:caststock-bloom")));

    ClientTwin.Stand(world, bed);
    Assert.True(
      block.OnBlockInteractStart(
        world.ClientApi.World,
        player.Player,
        new BlockSelection { Position = Anchor.Copy() }
      )
    );
    Assert.Equal(1, player.ActiveSlot.StackSize);
    Assert.Null(bed.StockIn(HearthRows.Row.Centre));
  }

  #endregion
}
