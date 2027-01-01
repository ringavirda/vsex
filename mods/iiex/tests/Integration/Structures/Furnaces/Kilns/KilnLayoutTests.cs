using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The calcining kiln's drawing: a ring of eight shaft columns round a pillar, five cells wide, in the
/// walls of the core's own brick.
/// </summary>
public class KilnLayoutTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static ExBlockDef DefOf(string brick) =>
    BlockKilnCore
      .Definitions("iiex")
      .Single(d =>
        (string)d.ToJson()["variantgroups"]![1]!["states"]![0]! == brick
      );

  /// <summary>The kiln of <paramref name="brick"/> stood at <paramref name="side"/>, its footprint raised;
  /// completed only when <paramref name="complete"/>.</summary>
  private static (BlockEntityCalciningKiln Kiln, StructureRig Rig) Stood(
    string side,
    string brick = "fire",
    bool complete = true
  ) {
    var kiln = new BlockEntityCalciningKiln();
    StructureRig rig = Stand(
      kiln,
      DefOf(brick),
      Anchor,
      $"iiex:furnace-kilncore-{brick}",
      side,
      complete
    );
    return (kiln, rig);
  }

  private static Block Laid(string code) =>
    TestBlocks.Configure(new Block(), code, 900);

  #endregion

  #region The drawing

  /// <summary>The drawing declares 143 cells, 40 of them shaft cells.</summary>
  // Fails when a chargeable cell is drawn as the pillar's brick or any cell is dropped.
  [Fact]
  public void Layout_is_143_cells_40_chargeable() {
    (_, StructureRig rig) = Stood("north", complete: false);

    Assert.Equal(143, rig.Cells.Count);
    Assert.Equal(
      40,
      RoleCellsOf(DefOf("fire"), FurnaceCellRoles.Chargeable).Count
    );
  }

  /// <summary>The pillar head is a seat, not a shaft cell.</summary>
  // Fails when the head's cell is marked chargeable: 41 cells, 1312 u.
  [Fact]
  public void Head_is_not_chargeable() {
    (BlockEntityCalciningKiln kiln, StructureRig rig) = Stood("north");

    Assert.DoesNotContain(rig.Cell(0, 5, 0), kiln.ChargeableCells);
    Assert.DoesNotContain(
      new Vec3i(0, 5, 0),
      RoleCellsOf(DefOf("fire"), FurnaceCellRoles.Chargeable)
    );
  }

  /// <summary>Each brick has its own core, and each core names its brick.</summary>
  [Fact]
  public void Every_hopper_brick_has_a_core() {
    Assert.Equal(
      ["fire", "black", "brown", "cream", "gray", "orange", "red", "tan"],
      BlockKilnCore
        .Definitions("iiex")
        .Select(d => (string)d.ToJson()["variantgroups"]![1]!["states"]![0]!)
    );
  }

  #endregion

  #region Standing it up

  /// <summary>The kiln completes at every facing, eyes included.</summary>
  // Fails when an eye glyph is laid with LegendAnyFacing: the side eyes then stay put as the kiln turns.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void Every_facing_completes(string side) {
    (BlockEntityCalciningKiln kiln, StructureRig rig) = Stood(side);

    Assert.True(kiln.StructureComplete);
    Assert.Equal(0, rig.Missing);
    foreach (
      ((int x, int z) eye, (int x, int z) column) in new[]
      {
        ((-2, 0), (-1, 0)),
        ((2, 0), (1, 0)),
        ((0, 2), (0, 1)),
        ((0, -2), (0, -1)),
      }
    ) {
      BlockPos eyePos = rig.Cell(eye.x, 1, eye.z);
      BlockPos columnPos = rig.Cell(column.x, 1, column.z);
      string outward =
        eyePos.X > columnPos.X ? "e"
        : eyePos.X < columnPos.X ? "w"
        : eyePos.Z > columnPos.Z ? "s"
        : "n";
      string wanted = rig.Cells.Single(c => c.Pos.Equals(eyePos)).Wanted;
      Assert.EndsWith($"-{outward}", wanted);
    }
  }

  /// <summary>Every eye pairs with the column whose lowest cell it adjoins.</summary>
  // Fails when ColumnOfEye steps along the wrong axis.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void Eyes_pair_with_the_column_beside_them(string side) {
    (BlockEntityCalciningKiln kiln, StructureRig rig) = Stood(side);

    foreach (int x in new[] { -1, 0, 1 }) {
      Assert.Equal((x, 1), kiln.ColumnOfEye(rig.Cell(x, 1, 2)));
      Assert.Equal((x, -1), kiln.ColumnOfEye(rig.Cell(x, 1, -2)));
    }
    Assert.Equal((-1, 0), kiln.ColumnOfEye(rig.Cell(-2, 1, 0)));
    Assert.Equal((1, 0), kiln.ColumnOfEye(rig.Cell(2, 1, 0)));
  }

  #endregion

  #region One brick, thin hooped top

  /// <summary>A wall of another brick leaves the structure incomplete.</summary>
  // Fails when KilnBanded stops pinning the core's brick.
  [Fact]
  public void Walls_of_another_brick_refused() {
    (_, StructureRig rig) = Stood("north", complete: false);
    Assert.Equal(0, rig.Missing);

    rig.Occupy(rig.Cell(-2, 0, -2), Laid("iiex:bandedbrick-plain-cream"));

    Assert.Equal(1, rig.Missing);
  }

  /// <summary>The ring of layers 4 and 5 is thin hooped brick: the same brick plain or banded is refused.</summary>
  // Fails when the ring's cell admits a plain brick.
  [Theory]
  [InlineData("game:claybricks-good-fire")]
  [InlineData("iiex:bandedbrick-plain-fire")]
  public void Layer_4_wants_thin_hooped(string laid) {
    (_, StructureRig rig) = Stood("north", complete: false);
    Assert.Equal(0, rig.Missing);

    rig.Occupy(rig.Cell(-2, 4, -2), Laid(laid));

    Assert.Equal(1, rig.Missing);
  }

  /// <summary>The pillar takes the kiln's brick bare or banded, and no other brick.</summary>
  // Fails when KilnPlain refuses a banded brick, or admits a second kind.
  [Theory]
  [InlineData("iiex:bandedbrick-plain-fire", 0)]
  [InlineData("iiex:bandedbrick-plain-red", 1)]
  public void Pillar_takes_its_brick_banded(string laid, int missing) {
    (_, StructureRig rig) = Stood("north", complete: false);

    rig.Occupy(rig.Cell(0, 3, 0), Laid(laid));

    Assert.Equal(missing, rig.Missing);
  }

  #endregion

  #region The build outline

  /// <summary>Ctrl+Shift on an incomplete kiln resolves the kiln and lists the cell still missing; a
  /// finished one resolves nothing.</summary>
  // Fails when the kiln is not an outline anchor: the incomplete one resolves null.
  [Fact]
  public void Outline_of_an_incomplete_kiln_lists_the_missing_cell() {
    (BlockEntityCalciningKiln kiln, StructureRig rig) = Stood(
      "north",
      complete: false
    );
    BlockPos pillar = rig.Cell(0, 3, 0);
    rig.Occupy(pillar, Laid("iiex:bandedbrick-plain-red"));

    Assert.Same(
      kiln,
      BlockBehaviorMultiblockStructure.ResolveIncompleteAnchor(
        rig.World.World,
        kiln.Pos
      )
    );
    Assert.Contains($"{pillar}: wants", rig.MissingReport);
    Assert.Equal(1, rig.Missing);

    (BlockEntityCalciningKiln done, StructureRig doneRig) = Stood("north");
    Assert.Null(
      BlockBehaviorMultiblockStructure.ResolveIncompleteAnchor(
        doneRig.World.World,
        done.Pos
      )
    );
  }

  #endregion
}
