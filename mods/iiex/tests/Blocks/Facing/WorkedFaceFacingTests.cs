using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Later;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Machines worked from one face, placed on a floor from each of the four sides: the worked face lies toward
/// the player, or for a two-orientation machine along his look.</summary>
public class WorkedFaceFacingTests {
  private static BlockFacing Side(string side) => BlockFacing.FromCode(side)!;

  // Fails when the steam hammer's Variant call drops its worked face: the hammer then turns to the look and its
  // front (0,0,-1 in the n frame) lies sideways or away from the player.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_steam_hammer_front_faces_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(BlockSteamHammer.Definitions("iiex").ToArray());
    var held = w.Held<BlockSteamHammer>("orientation", "n");

    var placed = (BlockSteamHammer)w.Place(held, from);
    Vec3i face = ExpandedLib.Helpers.ExOrientation.RotateOffset(
      0,
      0,
      -1,
      placed.StructureAngle
    );

    Assert.Equal((from.Normali.X, from.Normali.Z), (face.X, face.Z));
    Assert.Equal(placed.Code, w.PlacedBlockOf(held, from)!.Code);
  }

  // Fails when the mill's Variant call drops its worked face: the mill then puts its drive line along the player's
  // look and a deck at his side.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_rolling_mill_deck_faces_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(BlockRollingMill.Definitions("iiex").ToArray());
    var held = w.Held<BlockRollingMill>("orientation", "n");

    var placed = (BlockRollingMill)w.Place(held, from);
    Vec3i deck = ExpandedLib.Helpers.ExOrientation.RotateOffset(
      0,
      0,
      -1,
      placed.StructureAngle
    );

    Assert.Equal((from.Normali.X, from.Normali.Z), (deck.X, deck.Z));
    Assert.Equal(placed.Code, w.PlacedBlockOf(held, from)!.Code);
  }

  // Fails when the shear's Variant call drops its worked face: the shear then feeds its stock from a side or the
  // back.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_shear_feed_side_faces_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(BlockShear.Definitions("iiex").ToArray());
    var held = w.Held<BlockShear>("orientation", "n");

    var placed = (BlockShear)w.Place(held, from);
    Vec3i face = ExpandedLib.Helpers.ExOrientation.RotateOffset(
      0,
      0,
      -1,
      placed.StructureAngle
    );

    Assert.Equal((from.Normali.X, from.Normali.Z), (face.X, face.Z));
    Assert.Equal(placed.Code, w.PlacedBlockOf(held, from)!.Code);
  }

  // Fails when the riveter's worked face stops deciding: the working face then lies to a side or away.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_riveter_working_face_faces_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(BlockFastenerBench.Definitions("iiex").ToArray());
    BlockFastenerBench held = w
      .Defined.OfType<BlockFastenerBench>()
      .First(b =>
        b.Variant["type"] == BlockFastenerBench.Riveter
        && b.Variant["orientation"] == "w"
      );

    var placed = (BlockFastenerBench)w.Place(held, from);
    Vec3i face = placed.WorkedFaceDirection();

    Assert.Equal((from.Normali.X, from.Normali.Z), (face.X, face.Z));
    Assert.Equal(placed.Code, w.PlacedBlockOf(held, from)!.Code);
  }

  // Fails when the bolt cutter's worked face stops deciding: the bed side then lies away from the player.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_bolt_cutter_working_face_faces_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(BlockFastenerBench.Definitions("iiex").ToArray());
    BlockFastenerBench held = w
      .Defined.OfType<BlockFastenerBench>()
      .First(b =>
        b.Variant["type"] == BlockFastenerBench.BoltCutter
        && b.Variant["orientation"] == "s"
      );

    var placed = (BlockFastenerBench)w.Place(held, from);
    Vec3i face = placed.WorkedFaceDirection();

    Assert.Equal((from.Normali.X, from.Normali.Z), (face.X, face.Z));
    Assert.Equal(placed.Code, w.PlacedBlockOf(held, from)!.Code);
  }

  // Fails when a machine placed from a side leaves its worked face off the player: the lathe, drilling press, workbench and shaper
  // fronts, or the hollow fire's long side, which must lie across the player's look.
  [Theory]
  [InlineData("lathe", "north")]
  [InlineData("lathe", "east")]
  [InlineData("lathe", "south")]
  [InlineData("lathe", "west")]
  [InlineData("shaper", "north")]
  [InlineData("shaper", "east")]
  [InlineData("shaper", "south")]
  [InlineData("shaper", "west")]
  [InlineData("drillingpress", "north")]
  [InlineData("drillingpress", "east")]
  [InlineData("drillingpress", "south")]
  [InlineData("drillingpress", "west")]
  [InlineData("workbench", "north")]
  [InlineData("workbench", "east")]
  [InlineData("workbench", "south")]
  [InlineData("workbench", "west")]
  [InlineData("hollowfire", "north")]
  [InlineData("hollowfire", "east")]
  [InlineData("hollowfire", "south")]
  [InlineData("hollowfire", "west")]
  public void A_one_face_machine_is_placed_with_its_worked_face_to_the_player(
    string machine,
    string stand
  ) {
    BlockFacing from = Side(stand);
    (IEnumerable<ExBlockDef> defs, Vec3i north) = machine switch {
      "lathe" => (BlockLathe.Definitions("iiex"), new Vec3i(0, 0, -1)),
      "shaper" => (
        [
          IiexFileDefs.Block("forming/shaper"),
          IiexFileDefs.Block("forming/shapermirror"),
        ],
        new Vec3i(-1, 0, 0)
      ),
      "drillingpress" => (
        BlockDrillingPress.Definitions("iiex"),
        new Vec3i(0, 0, 1)
      ),
      "workbench" => (BlockWorkbench.Definitions("iiex"), new Vec3i(0, 0, 1)),
      _ => (BlockHollowFire.Definitions("iiex"), new Vec3i(0, 0, 0)),
    };
    var w = new FacingWorld(defs.ToArray());
    var held = w
      .Defined.OfType<BlockFilledMegastructure>()
      .First(b => b.Variant["side"] == "n");

    var placed = (BlockFilledMegastructure)w.Place(held, from);

    if (machine == "hollowfire") {
      var cells = placed.ReservedCellsAt(w.World.World, FacingWorld.Pos);
      int Extent(bool x) =>
        x
          ? cells.Max(c => c.Pos.X) - cells.Min(c => c.Pos.X)
          : cells.Max(c => c.Pos.Z) - cells.Min(c => c.Pos.Z);
      Assert.True(
        Extent(from.Axis == EnumAxis.X) < Extent(from.Axis != EnumAxis.X),
        $"{placed.Code} stands its long side across the look from the {stand}"
      );
    } else {
      Vec3i face = ExpandedLib.Helpers.ExOrientation.RotateOffset(
        north,
        placed.StructureAngle
      );
      Assert.Equal((from.Normali.X, from.Normali.Z), (face.X, face.Z));
    }
    Assert.Equal(placed.Code, w.PlacedBlockOf(held, from)!.Code);
  }
}
