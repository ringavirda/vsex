using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The sand casting bed's placed cells against its def: the principal a full cube, each
/// filler sunk sand, each filler's selection frame and its slot control, at all four facings.</summary>
public class SandBedBoxesTests {
  private const float Tolerance = 1e-4f;

  internal static readonly BlockPos Origin = new(64, 64, 64);

  private static JToken Attributes() =>
    DefinitionLayouts.Resolved(
      BlockSandCastingBed.Definitions("iiex").Single()
    )["attributes"]!;

  private static Cuboidf[] Boxes(JToken? row) =>
    [
      .. ((JArray)row!).Select(b => new Cuboidf(
        (float)b["x1"]!,
        (float)b["y1"]!,
        (float)b["z1"]!,
        (float)b["x2"]!,
        (float)b["y2"]!,
        (float)b["z2"]!
      )),
    ];

  private static Cuboidf[] Collision(JToken row) =>
    row["collisionBoxes"] is { } boxes
      ? Boxes(boxes)
      : [new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f)];

  private static bool Near(Cuboidf a, Cuboidf b) =>
    Math.Abs(a.X1 - b.X1) < Tolerance
    && Math.Abs(a.Y1 - b.Y1) < Tolerance
    && Math.Abs(a.Z1 - b.Z1) < Tolerance
    && Math.Abs(a.X2 - b.X2) < Tolerance
    && Math.Abs(a.Y2 - b.Y2) < Tolerance
    && Math.Abs(a.Z2 - b.Z2) < Tolerance;

  private static void SameBoxes(
    Cuboidf[] expected,
    Cuboidf[] actual,
    string what
  ) {
    Assert.True(
      expected.Length == actual.Length,
      $"{what}: expected {expected.Length} boxes, got {actual.Length}"
    );
    foreach (Cuboidf box in expected)
      Assert.True(
        actual.Any(a => Near(box, a)),
        $"{what}: no box matches {box}"
      );
  }

  internal static TestWorld StandPlaced() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
        BlockSandCastingBed.Definitions("iiex").Single(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  internal static BlockSandCastingBed PlaceBed(
    TestWorld world,
    int dx,
    int dz,
    int completed = 0
  ) {
    var block = (BlockSandCastingBed)
      world.World.GetBlock(new AssetLocation("iiex:casting-sandbed-n"));
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      Origin.X + 0.5 + dx,
      Origin.Y + 0.5,
      Origin.Z + 0.5 + dz
    );
    SandBedPit.Dig(world, SandBedPit.SideOf(dx, dz), Origin);
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = Origin.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    var placed = (BlockSandCastingBed)world.GetBlock(Origin);
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          world
            .GetBlockEntity(Origin)!
            .GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).CurrentCompletedStage = completed;
    return placed;
  }

  private static IEnumerable<JToken> Fillers() =>
    Attributes()["fillerOffsets"]!;

  // Fails when a filler cell is missing from the placed bed, or it or the principal collides as other boxes than the def's.
  [Theory]
  [InlineData("n", 0, 3)]
  [InlineData("e", -3, 0)]
  [InlineData("s", 0, -3)]
  [InlineData("w", 3, 0)]
  public void The_principal_and_each_filler_collide_as_the_layout(
    string side,
    int dx,
    int dz
  ) {
    TestWorld world = StandPlaced();
    BlockSandCastingBed block = PlaceBed(world, dx, dz);
    Assert.Equal(side, block.Variant["side"]);

    SameBoxes(
      ExOrientation.RotateBoxes(
        Collision(Attributes()["principalCell"]!),
        block.StructureAngle
      ),
      block.GetCollisionBoxes(world.Accessor, Origin),
      $"{side} principal collision"
    );
    foreach (JToken row in Fillers()) {
      var at = ExOrientation.RotateOffset(
        (int)row["x"]!,
        (int)row["y"]!,
        (int)row["z"]!,
        block.StructureAngle
      );
      BlockPos pos = Origin.AddCopy(at.X, at.Y, at.Z);
      SameBoxes(
        ExOrientation.RotateBoxes(
          Boxes(row["collisionBoxes"]),
          block.StructureAngle
        ),
        world.Accessor.GetBlock(pos).GetCollisionBoxes(world.Accessor, pos),
        $"{side} ({row["x"]},{row["y"]},{row["z"]}) collision"
      );
    }
  }

  // Fails when one slot's selection boxes are dropped or changed, or are not turned with the facing.
  [Theory]
  [InlineData("n", 0, 3)]
  [InlineData("e", -3, 0)]
  [InlineData("s", 0, -3)]
  [InlineData("w", 3, 0)]
  public void Each_filler_selects_as_the_frame_and_slot(
    string side,
    int dx,
    int dz
  ) {
    TestWorld world = StandPlaced();
    BlockSandCastingBed block = PlaceBed(world, dx, dz);
    Assert.Equal(side, block.Variant["side"]);

    foreach (JToken row in Fillers()) {
      var at = ExOrientation.RotateOffset(
        (int)row["x"]!,
        (int)row["y"]!,
        (int)row["z"]!,
        block.StructureAngle
      );
      BlockPos pos = Origin.AddCopy(at.X, at.Y, at.Z);
      SameBoxes(
        ExOrientation.RotateBoxes(
          Boxes(row["selectionBoxes"]),
          block.StructureAngle
        ),
        world.Accessor.GetBlock(pos).GetSelectionBoxes(world.Accessor, pos),
        $"{side} ({row["x"]},{row["z"]}) selection"
      );

      foreach (JToken control in (JArray)row["controls"]!) {
        Cuboidf want = ExOrientation.RotateBoxes(
          Boxes(new JArray(control["box"]!)),
          block.StructureAngle
        )[0];
        Cuboidf placed = world
          .Accessor.GetBlock(pos)
          .GetSelectionBoxes(world.Accessor, pos)
          .Single(b => Near(b, want));
        Assert.Equal((string?)control["id"], (placed as CuboidfWithId)?.Id);
      }
    }
  }

  // Fails when the basin's selection leaves the principal, or is not turned with the facing.
  [Theory]
  [InlineData("n", 0, 3)]
  [InlineData("e", -3, 0)]
  [InlineData("s", 0, -3)]
  [InlineData("w", 3, 0)]
  public void The_principal_selects_as_the_basin(string side, int dx, int dz) {
    TestWorld world = StandPlaced();
    BlockSandCastingBed block = PlaceBed(world, dx, dz);
    Assert.Equal(side, block.Variant["side"]);
    JToken principal = Attributes()["principalCell"]!;

    SameBoxes(
      ExOrientation.RotateBoxes(
        Boxes(principal["selectionBoxes"]),
        block.StructureAngle
      ),
      block.GetSelectionBoxes(world.Accessor, Origin),
      $"{side} basin selection"
    );
    foreach (JToken control in (JArray)principal["controls"]!) {
      Cuboidf want = ExOrientation.RotateBoxes(
        Boxes(new JArray(control["box"]!)),
        block.StructureAngle
      )[0];
      Assert.Equal(
        (string?)control["id"],
        (
          block
            .GetSelectionBoxes(world.Accessor, Origin)
            .Single(b => Near(b, want)) as CuboidfWithId
        )?.Id
      );
    }
  }

  // Fails when a ray straight down through any point of a cell's top misses its selection boxes (a body pin dropped).
  [Theory]
  [InlineData("n", 0, 3)]
  [InlineData("e", -3, 0)]
  [InlineData("s", 0, -3)]
  [InlineData("w", 3, 0)]
  public void Every_cell_selects_over_its_whole_top(string side, int dx, int dz) {
    TestWorld world = StandPlaced();
    BlockSandCastingBed block = PlaceBed(world, dx, dz);
    Assert.Equal(side, block.Variant["side"]);

    var cells = new List<BlockPos> { Origin };
    foreach (JToken row in Fillers()) {
      var at = ExOrientation.RotateOffset(
        (int)row["x"]!,
        (int)row["y"]!,
        (int)row["z"]!,
        block.StructureAngle
      );
      cells.Add(Origin.AddCopy(at.X, at.Y, at.Z));
    }
    Assert.Equal(24, cells.Count);
    foreach (BlockPos pos in cells) {
      Cuboidf[] boxes = world
        .Accessor.GetBlock(pos)
        .GetSelectionBoxes(world.Accessor, pos);
      for (int i = 0; i <= 32; i++)
        for (int j = 0; j <= 32; j++) {
          float x = i / 32f,
            z = j / 32f;
          Assert.True(
            boxes.Any(b =>
              x >= b.X1 - Tolerance
              && x <= b.X2 + Tolerance
              && z >= b.Z1 - Tolerance
              && z <= b.Z2 + Tolerance
            ),
            $"{side} {pos}: no selection box over ({x}, {z})"
          );
        }
    }
  }
}
