using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Ties the three sand casting stations' drawn launder spout to the face <c>BlockEntitySandStation.LaunderFaces</c> pulls metal from.
/// </summary>
public class CastingCellFootprintGuards {
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  // Fails when LaunderFaces is pinned to north.
  public void The_small_flask_pulls_from_the_face_its_spout_is_drawn_on(
    string side
  ) {
    string letter = side[0].ToString();
    var entity = new BlockEntitySandCastingCell {
      Block = TestBlocks.Configure(
        new BlockSandCastingSmallFlask(),
        $"iiex:casting-smallflask-{letter}",
        212,
        ("side", letter)
      ),
    };

    AssertSpoutFacesLaunder(
      BlockSandCastingSmallFlask.Definitions("iiex").First(),
      side,
      launder: entity.LaunderFaces[0].Facing
    );
  }

  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  // Fails when LaunderFaces is pinned to north.
  public void The_long_flask_pulls_from_the_face_the_tap_is_drawn_on(
    string side
  ) {
    BlockEntitySandCastingLongFlask entity = LongFlaskEntity(
      side[0].ToString()
    );

    AssertSpoutFacesLaunder(
      BlockSandCastingLongFlask.Definitions("iiex").Single(),
      side,
      "iiex:casting/longflask-filling-base",
      "Tap",
      entity.LaunderFaces[0].Facing
    );
  }

  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  // Fails when the long flask's StructureAngle +180 is dropped: the fillers then stand on the launder face's side.
  public void The_long_flask_fillers_lie_on_the_far_side_of_the_launder_face(
    string side
  ) {
    string letter = side[0].ToString();
    BlockEntitySandCastingLongFlask entity = LongFlaskEntity(letter);
    var block = (BlockSandCastingLongFlask)entity.Block;
    block.Attributes = new JsonObject(
      new JObject {
        ["structureTurn"] = ShippedAttributes.LongFlaskTurn,
        ["fillerOffsets"] = new JArray(
          LongFlaskCells.Drag.Select(c => new JObject {
            ["x"] = c.X,
            ["y"] = c.Y,
            ["z"] = c.Z,
          })
        ),
      }
    );
    var origin = new BlockPos(48, 12, 48, 0);

    int[] offsets = StructureFillers
      .FootprintCells(block, origin, block.StructureAngle)
      .Select(f =>
        entity.LaunderFaces[0].Facing.Normali.X * (f.Pos.X - origin.X)
        + entity.LaunderFaces[0].Facing.Normali.Z * (f.Pos.Z - origin.Z)
      )
      .ToArray();

    Assert.Equal(LongFlaskLayout.DragFillerCount, offsets.Length);
    Assert.All(offsets, o => Assert.True(o <= 0));
    Assert.Equal(-4, offsets.Min());
  }

  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  // Fails when the north face is dropped from the declaration, or declared on a cell that is not the far end.
  public void The_long_flask_declares_a_second_launder_face_on_its_far_end_cell_looking_away(
    string side
  ) {
    BlockEntitySandCastingLongFlask entity = LongFlaskEntity(
      side[0].ToString()
    );
    var block = (BlockSandCastingLongFlask)entity.Block;
    block.Attributes = new JsonObject(
      JObject.FromObject(
        new {
          sandStation = BlockSandCastingLongFlask.SandStationAttribute,
          structureTurn = ShippedAttributes.LongFlaskTurn,
          fillerOffsets = LongFlaskCells.Drag.Select(c => new {
            x = c.X,
            y = c.Y,
            z = c.Z,
          }),
        }
      )
    );
    var origin = new BlockPos(48, 12, 48, 0);

    IReadOnlyList<LaunderFace> faces = entity.LaunderFaces;

    Assert.Equal(2, faces.Count);
    Assert.Equal(faces[0].Facing.Opposite, faces[1].Facing);
    BlockPos far = origin.AddCopy(
      faces[1].Offset.X,
      faces[1].Offset.Y,
      faces[1].Offset.Z
    );
    Assert.Contains(
      far,
      StructureFillers
        .FootprintCells(block, origin, block.StructureAngle)
        .Select(f => f.Pos)
    );
    Assert.Equal(
      -4,
      faces[0].Facing.Normali.X * (far.X - origin.X)
        + faces[0].Facing.Normali.Z * (far.Z - origin.Z)
    );
  }

  private static BlockEntitySandCastingLongFlask LongFlaskEntity(
    string letter
  ) =>
    new() {
      Block = TestBlocks.Configure(
        new BlockSandCastingLongFlask {
          Attributes = new JsonObject(
            new JObject { ["structureTurn"] = ShippedAttributes.LongFlaskTurn }
          ),
        },
        $"iiex:casting-longflask-fire-{letter}",
        213,
        ("brick", "fire"),
        ("side", letter)
      ),
    };

  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  // Fails when LaunderFaces is pinned to north.
  public void The_floor_flask_pulls_from_the_face_the_tap_is_drawn_on(
    string side
  ) {
    string letter = side[0].ToString();
    var entity = new BlockEntitySandCastingFloorFlask {
      Block = TestBlocks.Configure(
        new BlockSandCastingFloorFlask {
          Attributes = new JsonObject(
            new JObject { ["structureTurn"] = ShippedAttributes.FloorFlaskTurn }
          ),
        },
        $"iiex:casting-floorflask-floor-{letter}",
        211,
        ("depth", "floor"),
        ("side", letter)
      ),
    };

    AssertSpoutFacesLaunder(
      BlockSandCastingFloorFlask.Definitions("iiex").Single(),
      side,
      "iiex:casting/floorflask-filling-base",
      "Tap",
      entity.LaunderFaces[0].Facing,
      "floor"
    );
  }

  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  // Fails when LaunderFaces is pinned to north.
  public void The_pit_flask_pulls_from_the_face_the_tap_is_drawn_on(string side) {
    string letter = side[0].ToString();
    var entity = new BlockEntitySandCastingFloorFlask {
      Block = TestBlocks.Configure(
        new BlockSandCastingFloorFlask {
          Attributes = new JsonObject(
            new JObject { ["structureTurn"] = ShippedAttributes.FloorFlaskTurn }
          ),
        },
        $"iiex:casting-floorflask-pit-{letter}",
        211,
        ("depth", "pit"),
        ("side", letter)
      ),
    };

    AssertSpoutFacesLaunder(
      BlockSandCastingFloorFlask.Definitions("iiex").Single(),
      side,
      "iiex:casting/pitflask-filling-base",
      "Tap",
      entity.LaunderFaces[0].Facing,
      "pit"
    );
  }

  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  // Fails when the west face is dropped from the declaration, declared on a cell the pit flask does not hold, or
  // turned the wrong way from the first.
  public void The_pit_flask_declares_a_second_launder_face_a_quarter_turn_clockwise_at_its_second_tap(
    string side
  ) {
    string letter = side[0].ToString();
    var entity = new BlockEntitySandCastingFloorFlask {
      Block = TestBlocks.Configure(
        new BlockSandCastingFloorFlask {
          Attributes = new JsonObject(
            new JObject { ["structureTurn"] = ShippedAttributes.FloorFlaskTurn }
          ),
        },
        $"iiex:casting-floorflask-pit-{letter}",
        211,
        ("depth", "pit"),
        ("side", letter)
      ),
    };
    var block = (BlockSandCastingFloorFlask)entity.Block;
    block.Attributes = new JsonObject(
      JObject.FromObject(
        new {
          sandStation = BlockSandCastingFloorFlask.SandStationOf("pitflask"),
          structureTurn = ShippedAttributes.FloorFlaskTurn,
          fillerOffsets = FloorFlaskCells.Pit.Select(c => new {
            x = c.X,
            y = c.Y,
            z = c.Z,
          }),
        }
      )
    );
    var origin = new BlockPos(48, 12, 48, 0);

    IReadOnlyList<LaunderFace> faces = entity.LaunderFaces;

    Assert.Equal(2, faces.Count);
    Assert.Equal(
      BlockFacing.HORIZONTALS[
        (faces[0].Facing.Index + 1) % BlockFacing.HORIZONTALS.Length
      ],
      faces[1].Facing
    );
    Assert.Contains(
      origin.AddCopy(faces[1].Offset.X, faces[1].Offset.Y, faces[1].Offset.Z),
      StructureFillers
        .FootprintCells(block, origin, block.StructureAngle)
        .Select(f => f.Pos)
        .Append(origin)
    );
    AssertSpoutFacesLaunder(
      BlockSandCastingFloorFlask.Definitions("iiex").Single(),
      side,
      "iiex:casting/pitflask-filling-base",
      "Tap2",
      faces[1].Facing,
      "pit"
    );
  }

  /// <summary>
  /// Rotates the spout's drawn centre by the shipped definition's spin for <paramref name="side"/> and
  /// checks the result falls on the launder face's side of the cell centre. The spout is element
  /// <paramref name="element"/> of <paramref name="shapeRef"/>, the definition's own shape when null.
  /// </summary>
  private static void AssertSpoutFacesLaunder(
    ExBlockDef def,
    string side,
    string? shapeRef = null,
    string element = "Cube8",
    BlockFacing? launder = null,
    string? depth = null
  ) {
    string letter = side[0].ToString();
    JToken shape = depth is null
      ? def.ToJson()["shape"]!
      : def.ToJson()["shapebytype"]![$"*-{depth}-{letter}"]!;
    (float[] min, float[] max) = ShapeExtents.Bounds(
      MegablockFrames.ShapeFile(shapeRef ?? (string)shape["base"]!),
      element
    );
    float x = (min[0] + max[0]) / 2f;
    float z = (min[2] + max[2]) / 2f;

    int spin = depth is null
      ? (int)shape["rotateYByType"]![$"*-{letter}"]!
      : (int)shape["rotateY"]!;
    (double rx, double rz) = ExOrientation.RotateXZ(x - 8, z - 8, spin);

    BlockFacing launderFace =
      launder ?? ExOrientation.FacingFromSide(letter)!.Opposite;

    double offset = launderFace.Normali.X * rx + launderFace.Normali.Z * rz;
    Assert.True(
      offset > 0,
      $"The '{side}' spout rotates to ({rx:0.###}, {rz:0.###}) about the "
        + $"cell centre, which does not lie on the {launderFace.Code} "
        + "launder face."
    );
  }
}
