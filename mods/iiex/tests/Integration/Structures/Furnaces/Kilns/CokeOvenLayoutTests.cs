using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The coke oven's drawing: one chamber in its own walls, the core under its centre cell.
/// </summary>
public class CokeOvenLayoutTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static ExBlockDef Def =>
    BlockCokeOvenCore.Definitions("iiex").Single();

  /// <summary>The oven stood at <paramref name="side"/>, completing itself from a raised
  /// footprint.</summary>
  private static (BlockEntityCokeOven Oven, StructureRig Rig) Stood(string side) {
    var oven = new BlockEntityCokeOven();
    StructureRig rig = Stand(
      oven,
      Def,
      Anchor,
      "iiex:furnace-cokeovencore",
      side
    );
    return (oven, rig);
  }

  /// <summary>The chamber cells in the authored frame, read off the drawing rather than off the
  /// def.</summary>
  private static IEnumerable<Vec3i> AuthoredChamber() {
    foreach (int x in new[] { -1, 0, 1 })
      foreach (int z in new[] { -1, 0, 1 })
        yield return new Vec3i(x, 1, z);
  }

  #endregion

  #region The drawing

  /// <summary>Nine chamber cells, one chamber, all marked <c>Chargeable</c>.</summary>
  // Fails when the layout draws the twin chambers again.
  [Fact]
  public void The_drawing_marks_nine_chamber_cells_in_one_chamber() {
    List<Vec3i> marked = RoleCellsOf(Def, FurnaceCellRoles.Chargeable);

    Assert.Equal(
      AuthoredChamber().OrderBy(c => c.X).ThenBy(c => c.Z).ToList(),
      marked.OrderBy(c => c.X).ThenBy(c => c.Z).ToList()
    );
  }

  /// <summary>The oven is 5 wide, 5 deep and 5 tall, the core at layer 0's centre.</summary>
  // Fails when the core moves off layer 0's centre or the footprint grows.
  [Fact]
  public void The_core_sits_at_the_centre_of_layer_zero() {
    (BlockEntityCokeOven oven, StructureRig rig) = Stood("north");

    List<Vec3i> locals = [.. rig.Cells.Select(c => oven.LocalOf(c.Pos))];
    Assert.Equal((-2, 2), (locals.Min(c => c.X), locals.Max(c => c.X)));
    Assert.Equal((-2, 2), (locals.Min(c => c.Z), locals.Max(c => c.Z)));
    Assert.Equal((0, 4), (locals.Min(c => c.Y), locals.Max(c => c.Y)));
  }

  /// <summary>The core is walled in: brick on its four sides, the chamber's centre cell over it.</summary>
  // Fails when the core's side cell is not brick or the chamber's centre cell is not over it.
  [Fact]
  public void The_core_is_walled_in_under_the_chamber_centre() {
    (BlockEntityCokeOven oven, StructureRig rig) = Stood("north");
    string Wanted(int x, int y, int z) =>
      rig.Cells.Single(c => c.Pos.Equals(rig.Cell(x, y, z))).Wanted;

    foreach ((int x, int z) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
      Assert.Equal(VanillaCodes.FireBricks, Wanted(x, 0, z));
    Assert.Contains(rig.Cell(0, 1, 0), oven.Chambers.Single());
  }

  /// <summary>A sealed retort has no stack: the drawing marks no flue and no other
  /// role.</summary>
  [Fact]
  public void The_drawing_marks_no_flue_and_no_other_role() {
    Assert.Empty(RoleCellsOf(Def, FurnaceCellRoles.Flue));
    Assert.Equal([nameof(FurnaceCellRoles.Chargeable)], RoleNamesOf(Def));
  }

  /// <summary>The drawing door is a 2 x 2 x 1 megablock: its own cell, the cell above it and the two east of
  /// them.</summary>
  // Fails when the door's footprint loses a cell.
  [Fact]
  public void The_drawing_door_declares_its_other_three_cells() {
    ExBlockDef door = BlockChargeDoor
      .Definitions("iiex")
      .Single(d =>
        (string)d.ToJson()["variantgroups"]![0]!["states"]![0]!
        == "cokechargedoor"
      );

    var cells = DefinitionLayouts.Resolved(door)["attributes"]![
      "fillerOffsets"
    ]!
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    Assert.Equal([(0, 1, 0), (1, 0, 0), (1, 1, 0)], cells.Order());
  }

  /// <summary>The oven carries no <c>tier</c> group; it varies only by side.</summary>
  [Fact]
  public void The_core_is_tierless_and_varies_only_by_side() {
    var groups = Def.ToJson()["variantgroups"]!
      .Select(g => (string)g["code"]!)
      .ToList();

    Assert.Equal(["type", "side"], groups);
  }

  #endregion

  #region Standing it up

  /// <summary>The oven completes at every facing.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_oven_completes_at_every_facing(string side) {
    (BlockEntityCokeOven oven, _) = Stood(side);

    Assert.True(oven.StructureComplete);
  }

  /// <summary>The chamber comes back as nine world cells at every facing.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void Nine_chamber_cells_resolve_at_every_facing(string side) {
    (BlockEntityCokeOven oven, StructureRig rig) = Stood(side);

    IReadOnlyList<BlockPos> cells = oven.ChargeableCells;
    Assert.Equal(9, cells.Count);
    Assert.Equal(9, cells.Distinct().Count());
    // Rotation moves the chamber; it still lies in one course, one cell above the core.
    Assert.All(cells, c => Assert.Equal(rig.Cell(0, 1, 0).Y, c.Y));
  }

  #endregion
}
