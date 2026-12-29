using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.CastIron;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The 2x2 floor flask: where its fillers land at each facing, that only its own patterns press into it,
/// and that a pour of chequer plates shakes out as plates.
/// </summary>
public class FloorFlaskTests {
  private static readonly BlockPos At = new(48, 12, 48, 0);

  private const string PlateCode = "iiex:castplate-chequer";

  private static BlockSandCastingFloorFlask Block(string side) {
    var block = TestBlocks.Configure(
      new BlockSandCastingFloorFlask(),
      $"iiex:casting-floorflask-floor-{side}",
      211,
      ("depth", "floor"),
      ("side", side)
    );
    block.Attributes = new JsonObject(
      new JObject {
        ["structureTurn"] = ShippedAttributes.FloorFlaskTurn,
        ["fillerOffsets"] = new JArray(
          FloorFlaskCells.Floor.Select(c => new JObject {
            ["x"] = c.X,
            ["y"] = c.Y,
            ["z"] = c.Z,
          })
        ),
      }
    );
    return block;
  }

  private static ItemStack ChequerPattern(CastingCellScenes rig) =>
    rig.PatternStack(
      "castchequerplates",
      size: "floorflask",
      capacity: 3 * StructuralCastItemDefinitions.ChequerPlateUnits,
      outputQuantity: 3,
      outputCode: PlateCode
    );

  #region Footprint

  [Fact]
  public void The_layout_declares_three_fillers_round_the_principal() {
    Assert.Equal(3, FloorFlaskCells.Floor.Count);
    Assert.Equal(4, FloorFlaskLayout.CellCount);
  }

  [Fact]
  // Fails when PitCells drifts from the floor layout, a cell dropped or moved.
  public void The_pit_form_holds_the_cells_of_the_layout() {
    Assert.Equal(
      FloorFlaskCells.Floor.Append((0, 0, 0)).Order(),
      FloorFlaskLayout.PitCells.Select(c => (c.X, c.Y, c.Z)).Order()
    );
  }

  [Theory]
  [InlineData("floor")]
  [InlineData("pit")]
  // Fails when a depth's shape keeps other elements than its construction's one stage draws.
  public void The_shape_draws_the_elements_of_the_stage_each_depth_pays(
    string depth
  ) {
    JObject def = DefinitionLayouts.Resolved(
      BlockSandCastingFloorFlask.Definitions("iiex").Single()
    );

    string[] stage =
    [
      .. def["entityBehaviorsByType"]![$"*-{depth}-*"]!.Single(b =>
        (string?)b["name"] == "ExRightClickConstructable"
      )["properties"]!["stages"]!.Single()["addElements"]!.Select(e =>
        $"{e}/*"
      ),
    ];

    Assert.NotEmpty(stage);
    foreach (string side in new[] { "n", "e", "s", "w" })
      Assert.Equal(
        stage.Order(),
        def["shapebytype"]![$"*-{depth}-{side}"]!["selectiveElements"]!
          .Select(e => (string)e!)
          .Order()
      );
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  // Fails when the fillers are not turned with the facing (StructureAngle left at the side angle alone).
  public void The_fillers_stand_under_the_body_the_shell_draws_at_each_side(
    string side
  ) {
    var block = Block(side);

    // The shell covers the principal's quadrant and the three beside it at x 16..32, z -16..0.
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
      .OrderBy(c => c)
      .ToArray();

    (int, int)[] standing = StructureFillers
      .FootprintCells(block, At, block.StructureAngle)
      .Select(f => (f.Pos.X - At.X, f.Pos.Z - At.Z))
      .OrderBy(c => c)
      .ToArray();

    Assert.Equal(drawn, standing);
  }

  #endregion

  #region Interaction

  [Fact]
  // Fails when the reroute hands the click back to the filler cell.
  public void A_click_on_a_filler_reaches_the_principal() {
    var rig = CastingCellScenes.RammedFullFloorFlask();

    bool handled = rig.InteractFiller(ChequerPattern(rig));

    Assert.True(handled);
    Assert.True(rig.Cell.HasImpression);
    Assert.Null(rig.LastError);
  }

  #endregion

  #region Pattern size

  [Fact]
  // Fails when the cells' floor flask refusal is applied to the flask itself.
  public void The_chequer_pattern_is_accepted_by_the_floor_flask() {
    var rig = CastingCellScenes.RammedFullFloorFlask();

    bool handled = rig.Interact(ChequerPattern(rig));

    Assert.True(handled);
    Assert.True(rig.Cell.HasImpression);
    Assert.Null(rig.LastError);
  }

  [Fact]
  // Fails when the entity reads the pattern's first station entry whatever its own size.
  public void A_two_station_chequer_pattern_yields_three_plates_at_the_floor_flask() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    for (int press = 0; press < 3; press++)
      rig.Interact(
        rig.StationsPatternStack(
          "castchequerplates",
          StructuralCastItemDefinitions.ChequerPlateUnits,
          [("longflask", 9), ("floorflask", 3)],
          outputCode: PlateCode
        )
      );

    Assert.Equal(3, rig.Cell.Spec!.Pieces);
    Assert.Equal(
      3 * StructuralCastItemDefinitions.ChequerPlateUnits,
      rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.MaxUnitCapacity
    );
  }

  [Fact]
  // Fails when the wall box's floor flask entry in PatternItemDefinitions pours a count other than four.
  public void A_wall_box_pattern_yields_four_wall_boxes_at_the_floor_flask() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    for (int press = 0; press < 4; press++)
      rig.Interact(rig.ShippedPatternStack("castwallbox"));

    Assert.Equal(4, rig.Cell.Spec!.Pieces);
    Assert.Equal(
      4 * StructuralCastItemDefinitions.WallBoxUnits,
      rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.MaxUnitCapacity
    );
    rig.PourUntilFull(1500f).CoolToHardened();
    rig.InteractEmptyHanded();

    ItemStack boxes = Assert.Single(rig.Harvested);
    Assert.Equal(4, boxes.StackSize);
    Assert.Equal("iiex:castwallbox", boxes.Collectible.Code.ToString());
  }

  [Fact]
  // Fails when castings that only partly fit are lost (mutant: Harvest drops on TryGiveItemstack's false only).
  public void Wall_boxes_that_partly_fit_are_given_and_the_rest_dropped() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    for (int press = 0; press < 4; press++)
      rig.Interact(rig.ShippedPatternStack("castwallbox"));
    rig.PourUntilFull(1500f).CoolToHardened();
    int taken = 0;
    rig.Player.InventoryManager.TryGiveItemstack(
        Arg.Any<ItemStack>(),
        Arg.Any<bool>()
      )
      .Returns(call => {
        call.Arg<ItemStack>().StackSize -= 1;
        taken++;
        return true;
      });

    rig.InteractEmptyHanded();

    Assert.Equal(1, taken);
    ItemStack rest = Assert.Single(rig.Harvested);
    Assert.Equal("iiex:castwallbox", rest.Collectible.Code.ToString());
    Assert.Equal(3, rest.StackSize);
  }

  [Fact]
  // Fails when the wrong-size error code override is dropped.
  public void A_cell_pattern_is_refused_by_the_floor_flask() {
    var rig = CastingCellScenes.RammedFullFloorFlask();

    bool handled = rig.Interact(rig.PatternStack("heavyplate"));

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  // Fails when the wrong-size error code override is dropped.
  public void A_long_pattern_is_refused_by_the_floor_flask() {
    var rig = CastingCellScenes.RammedFullFloorFlask();

    bool handled = rig.Interact(
      rig.PatternStack("castslab", size: "longflask", capacity: 3000)
    );

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  public void The_floor_flask_hands_its_size_to_the_filling_shape() {
    var rig = CastingCellScenes.RammedFullFloorFlask();

    Assert.Equal(
      "iiex:casting/floorflask-filling-base",
      rig.Cell.FillingShapeRef
    );
  }

  #endregion

  #region Yield

  [Fact]
  // Fails when the flask's AcceptedSize is left at the base's Cell.
  public void A_pour_of_900_units_yields_three_chequer_plates_and_returns_to_full_sand() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    for (int press = 0; press < 3; press++)
      rig.Interact(ChequerPattern(rig));
    rig.PourUntilFull(1500f).CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack plates = Assert.Single(rig.Harvested);
    Assert.Equal(PlateCode, plates.Collectible.Code.ToString());
    Assert.Equal(3, plates.StackSize);
    Assert.Equal(SandStationLevel.Full, rig.Cell.Sand);
    Assert.False(rig.Cell.HasImpression);
  }

  #endregion
}
