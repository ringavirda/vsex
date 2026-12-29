using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The pit depth of the floor flask: its twelve cells at each facing, that only its own patterns press into
/// it and the floor depth refuses its patterns, and the sand it draws.
/// </summary>
public class PitFlaskTests {
  private static readonly BlockPos At = new(48, 12, 48, 0);

  private static BlockSandCastingFloorFlask Block(string side) {
    var block = TestBlocks.Configure(
      new BlockSandCastingFloorFlask(),
      $"iiex:casting-floorflask-pit-{side}",
      211,
      ("depth", "pit"),
      ("side", side)
    );
    block.Attributes = new JsonObject(
      new JObject {
        ["structureTurn"] = ShippedAttributes.FloorFlaskTurn,
        ["fillerOffsets"] = new JArray(
          FloorFlaskCells.Pit.Select(c => new JObject {
            ["x"] = c.X,
            ["y"] = c.Y,
            ["z"] = c.Z,
          })
        ),
      }
    );
    return block;
  }

  private static ItemStack Pattern(CastingCellScenes rig, string size) =>
    rig.PatternStack("rollerblanks", size: size, capacity: 200);

  #region Footprint

  [Fact]
  // Fails when a pit course is dropped or the principal's course keeps four fillers.
  public void The_layout_declares_eleven_fillers_in_three_courses() {
    Assert.Equal(11, FloorFlaskCells.Pit.Count);
    Assert.Equal(12, FloorFlaskLayout.PitCellCount);
    Assert.Equal(12, FloorFlaskLayout.PitFlaskCells.Count);
    Assert.Equal(3, FloorFlaskCells.Pit.Count(c => c.Y == 0));
    Assert.Equal(4, FloorFlaskCells.Pit.Count(c => c.Y == -1));
    Assert.Equal(4, FloorFlaskCells.Pit.Count(c => c.Y == -2));
  }

  [Fact]
  // Fails when PitFlaskCells drifts from the pit layout, a cell dropped or moved.
  public void The_pit_form_holds_the_cells_of_the_layout() {
    Assert.Equal(
      FloorFlaskCells.Pit.Append((0, 0, 0)).Order(),
      FloorFlaskLayout.PitFlaskCells.Select(c => (c.X, c.Y, c.Z)).Order()
    );
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  // Fails when the fillers are not turned with the facing (offsets taken as drawn).
  public void The_fillers_stand_under_the_body_the_shell_draws_at_each_side(
    string side
  ) {
    var block = Block(side);

    (int, int)[] drawn = new[] { (1, 0), (0, -1), (1, -1) }
      .Select(c => {
        (double rx, double rz) = ExOrientation.RotateXZ(
          c.Item1 * 16,
          c.Item2 * 16,
          ExOrientation.AngleFromSide(side)
        );
        return (
          (int)System.Math.Round(rx / 16),
          (int)System.Math.Round(rz / 16)
        );
      })
      .ToArray();
    (int, int, int)[] expected = new[] { 0, -1, -2 }
      .SelectMany(y =>
        new[] { (0, 0) }.Concat(drawn).Select(c => (c.Item1, y, c.Item2))
      )
      .Where(c => c != (0, 0, 0))
      .OrderBy(c => c)
      .ToArray();

    (int, int, int)[] standing = StructureFillers
      .FootprintCells(block, At, block.StructureAngle)
      .Select(f => (f.Pos.X - At.X, f.Pos.Y - At.Y, f.Pos.Z - At.Z))
      .OrderBy(c => c)
      .ToArray();

    Assert.Equal(expected, standing);
  }

  [Fact]
  // Fails when the pit block takes the floor depth's footprint.
  public void The_shipped_pit_blocks_carry_the_pit_footprint() {
    JToken attrs = DefinitionLayouts.Resolved(
      BlockSandCastingFloorFlask.Definitions("iiex").Single()
    )["attributesByType"]!;

    Assert.Equal(11, attrs["*-pit-*"]!["fillerOffsets"]!.Count());
    Assert.Equal(3, attrs["*-floor-*"]!["fillerOffsets"]!.Count());
  }

  #endregion

  #region Interaction

  [Fact]
  // Fails when the reroute hands the click back to the filler cell.
  public void A_click_on_a_lower_course_filler_reaches_the_principal() {
    var rig = CastingCellScenes.RammedFullPitFlask();

    bool handled = rig.InteractFiller(
      Pattern(rig, "pitflask"),
      rig.Cell.Pos.DownCopy()
    );

    Assert.True(handled);
    Assert.True(rig.Cell.HasImpression);
    Assert.Null(rig.LastError);
  }

  #endregion

  #region Pattern size

  [Fact]
  // Fails when the entity's AcceptedSize ignores the depth.
  public void A_pit_pattern_is_accepted_by_the_pit_flask() {
    var rig = CastingCellScenes.RammedFullPitFlask();

    bool handled = rig.Interact(Pattern(rig, "pitflask"));

    Assert.True(handled);
    Assert.True(rig.Cell.HasImpression);
    Assert.Equal("iiex:pitflask", rig.Cell.Spec!.Station);
  }

  [Fact]
  // Fails when the pit depth keeps the floor depth's accepted size.
  public void A_floor_pattern_is_refused_by_the_pit_flask() {
    var rig = CastingCellScenes.RammedFullPitFlask();

    bool handled = rig.Interact(Pattern(rig, "floorflask"));

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  // Fails when the pit depth is accepted at the floor depth.
  public void A_pit_pattern_is_refused_by_the_floor_flask_with_the_floors_code() {
    var rig = CastingCellScenes.RammedFullFloorFlask();

    bool handled = rig.Interact(Pattern(rig, "pitflask"));

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  // Fails when the pit flask draws the floor flask's pair.
  public void The_pit_flask_hands_its_size_to_the_filling_shape() {
    var rig = CastingCellScenes.RammedFullPitFlask();

    Assert.Equal(
      "iiex:casting/pitflask-filling-base",
      rig.Cell.FillingShapeRef
    );
  }

  #endregion
}
