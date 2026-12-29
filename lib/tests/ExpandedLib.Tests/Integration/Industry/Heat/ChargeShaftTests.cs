using System.Collections.Generic;
using System.Globalization;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The columns of one shaft: which takes a load, the charging rounds and the saved keys.</summary>
public class ChargeShaftTests {
  private const string Ore = "game:ore";
  private const string Coke = "game:coke";

  private readonly List<Vec3i> _cells = [];
  private int _units = 16;

  private ChargeShaft Shaft() =>
    new(() => _cells, () => _units, code => code == Coke);

  private void Column(int x, int z, int floor = 0, int height = 2) {
    for (int y = floor; y < floor + height; y++)
      _cells.Add(new Vec3i(x, y, z));
  }

  private static ExBlockState Declared(ChargeShaft shaft) {
    var state = new ExBlockState();
    shaft.Declare(
      state,
      "chargeCol",
      "chargeRound",
      "burdenSinceFuel",
      () => "mymod:kiln at 1, 2, 3"
    );
    return state;
  }

  private static TreeAttribute Saved(ChargeShaft shaft) {
    var tree = new TreeAttribute();
    Declared(shaft).ToTree(tree);
    return tree;
  }

  private static void Push(ChargeColumn column, string code, int units) =>
    column.Push(code, units, 20f, default);

  [Fact]
  public void TheLowestSurfaceTakesTheLoad() {
    Column(0, 0);
    Column(1, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(0, 0)!, Ore, 8);

    Assert.Same(shaft.At(1, 0), shaft.NextFor(Ore, null, false, out int room));
    Assert.Equal(32, room);
  }

  [Fact]
  public void TheSurfaceCountsTheFloorTheColumnStandsOn() {
    Column(0, 0, floor: 1);
    Column(1, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(1, 0)!, Ore, 8);

    Assert.Same(shaft.At(1, 0), shaft.NextFor(Ore, null, false, out _));
  }

  [Fact]
  public void EqualSurfacesGoByXThenZ() {
    Column(1, 0);
    Column(0, 1);
    Column(0, 0);
    ChargeShaft shaft = Shaft();

    Assert.Same(shaft.At(0, 0), shaft.NextFor(Ore, null, false, out _));
    Push(shaft.At(0, 0)!, Ore, 1);
    Assert.Same(shaft.At(0, 1), shaft.NextFor(Ore, null, false, out _));
  }

  [Fact]
  public void FuelIsRefusedOnFuelUnlessAllowed() {
    Column(0, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(0, 0)!, Coke, 4);

    Assert.Null(shaft.NextFor(Coke, null, false, out int room));
    Assert.Equal(0, room);
    Assert.Same(shaft.At(0, 0), shaft.NextFor(Coke, null, true, out room));
    Assert.Equal(28, room);
    Assert.Same(shaft.At(0, 0), shaft.NextFor(Ore, null, false, out _));
  }

  [Fact]
  public void OnlyColumnsNamedAndWithRoomAreTaken() {
    Column(0, 0, height: 1);
    Column(1, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(1, 0)!, Ore, 20);

    Assert.Same(
      shaft.At(1, 0),
      shaft.NextFor(Ore, new HashSet<(int X, int Z)> { (1, 0) }, false, out _)
    );
    Push(shaft.At(0, 0)!, Ore, 16);
    Assert.Same(shaft.At(1, 0), shaft.NextFor(Ore, null, false, out int room));
    Assert.Equal(12, room);
    Assert.Null(shaft.NextFor("", null, false, out _));
    Assert.Null(shaft.NextFor(null, null, false, out _));
  }

  [Fact]
  public void CellsAreBottomUpAndCapacityCountsThem() {
    _cells.Add(new Vec3i(0, 2, 0));
    _cells.Add(new Vec3i(0, 0, 0));
    _cells.Add(new Vec3i(0, 1, 0));
    ChargeShaft shaft = Shaft();

    Assert.Equal(
      [0, 1, 2],
      [.. System.Linq.Enumerable.Select(shaft.CellsOf(0, 0), c => c.Y)]
    );
    Assert.Equal(48, shaft.Capacity(0, 0));
    Assert.Empty(shaft.CellsOf(5, 5));
    Assert.Equal(0, shaft.Capacity(5, 5));
    Assert.Null(shaft.At(5, 5));
    _units = 0;
    Assert.Equal(3, shaft.Capacity(0, 0));
  }

  [Fact]
  public void AnEmptyLayoutIsNotRemembered() {
    ChargeShaft shaft = Shaft();
    Assert.Empty(shaft.Columns);
    Assert.Empty(shaft.CellsOf(0, 0));
    Assert.Null(shaft.NextFor(Ore, null, false, out _));

    Column(0, 0);

    Assert.Single(shaft.Columns);
    Assert.Equal(2, shaft.CellsOf(0, 0).Count);
  }

  [Fact]
  public void ColumnsAreBuiltOnce() {
    Column(0, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(0, 0)!, Ore, 3);
    Column(1, 0);

    Assert.Single(shaft.Columns);
    Assert.Equal(3, shaft.TotalUnits);
  }

  [Fact]
  public void TotalUnitsSumsTheColumns() {
    Column(0, 0);
    Column(1, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(0, 0)!, Ore, 3);
    Push(shaft.At(1, 0)!, Coke, 4);

    Assert.Equal(7, shaft.TotalUnits);
  }

  [Fact]
  public void ARoundStartsAtTheFirstFuelAfterBurden() {
    ChargeShaft shaft = Shaft();
    Assert.Equal(0, shaft.RoundFor(Coke));
    Assert.Equal(0, shaft.RoundFor(Ore));
    Assert.Equal(0, shaft.RoundFor(Ore));
    Assert.Equal(1, shaft.RoundFor(Coke));
    Assert.Equal(1, shaft.RoundFor(Coke));
    Assert.Equal(1, shaft.Round);
  }

  [Fact]
  public void ColumnsAndRoundsSaveUnderTheGivenKeys() {
    Column(-1, 0);
    Column(1, 2);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(1, 2)!, Ore, 5);
    shaft.RoundFor(Ore);
    shaft.RoundFor(Coke);
    shaft.RoundFor(Ore);

    TreeAttribute tree = Saved(shaft);

    Assert.Equal(1, tree.GetInt("chargeRound"));
    Assert.True(tree.GetBool("burdenSinceFuel"));
    Assert.NotNull(tree.GetTreeAttribute("chargeCol_-1_0"));
    Assert.NotNull(tree.GetTreeAttribute("chargeCol_1_2"));

    using var world = new TestWorld();
    world.RegisterItem(Ore);
    ChargeShaft read = Shaft();
    Declared(read).FromTree(tree, world.World);

    Assert.Equal(1, read.Round);
    Assert.Equal(2, read.RoundFor(Coke));
    Assert.Equal(5, read.At(1, 2)!.TotalUnits);
    Assert.Equal(0, read.At(-1, 0)!.TotalUnits);
  }

  [Fact]
  public void ColumnKeysIgnoreTheCulture() {
    Column(-1, 0);
    CultureInfo before = CultureInfo.CurrentCulture;
    var minus = (CultureInfo)CultureInfo.InvariantCulture.Clone();
    minus.NumberFormat.NegativeSign = "~";
    try {
      CultureInfo.CurrentCulture = minus;
      Assert.NotNull(Saved(Shaft()).GetTreeAttribute("chargeCol_-1_0"));
    } finally {
      CultureInfo.CurrentCulture = before;
    }
  }

  [Fact]
  public void ATreeWithNoColumnKeyLeavesTheColumns() {
    Column(0, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(0, 0)!, Ore, 3);

    using var world = new TestWorld();
    Declared(shaft).FromTree(new TreeAttribute(), world.World);

    Assert.Equal(3, shaft.TotalUnits);
  }

  [Fact]
  public void AColumnMissingFromADescribedTreeIsEmptied() {
    Column(0, 0);
    Column(1, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(1, 0)!, Ore, 3);
    TreeAttribute tree = Saved(shaft);
    tree.RemoveAttribute("chargeCol_0_0");
    Push(shaft.At(0, 0)!, Ore, 7);

    using var world = new TestWorld();
    world.RegisterItem(Ore);
    Declared(shaft).FromTree(tree, world.World);

    Assert.Equal(0, shaft.At(0, 0)!.TotalUnits);
    Assert.Equal(3, shaft.TotalUnits);
  }

  [Fact]
  public void ABandWhoseCodeIsGoneIsDroppedAndLogged() {
    Column(0, 0);
    ChargeShaft shaft = Shaft();
    Push(shaft.At(0, 0)!, "game:ore-gone", 3);
    Push(shaft.At(0, 0)!, Ore, 4);
    TreeAttribute tree = Saved(shaft);

    using var world = new TestWorld();
    world.RegisterItem(Ore);
    world.Log.Expect(
      EnumLogType.Warning,
      "under mymod:kiln at 1, 2, 3 charge band"
    );
    ChargeShaft read = Shaft();
    Declared(read).FromTree(tree, world.World);

    Assert.Equal(4, read.TotalUnits);
    Assert.Equal(Ore, read.At(0, 0)!.TopMaterial);
  }
}
