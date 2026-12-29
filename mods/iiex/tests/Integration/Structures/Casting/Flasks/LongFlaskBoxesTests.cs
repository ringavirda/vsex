using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The long flask's placed cells: the sunk course collides and selects as the full cube up to the rim, the
/// principal's course over it holds no box, at all four facings.</summary>
public class LongFlaskBoxesTests {
  private const float Tolerance = 1e-4f;

  private static readonly BlockPos Origin = new(64, 64, 64);

  private static bool IsFull(Cuboidf[]? boxes) =>
    boxes is { Length: 1 }
    && Math.Abs(boxes[0].X1) < Tolerance
    && Math.Abs(boxes[0].Y1) < Tolerance
    && Math.Abs(boxes[0].Z1) < Tolerance
    && Math.Abs(boxes[0].X2 - 1) < Tolerance
    && Math.Abs(boxes[0].Y2 - 1) < Tolerance
    && Math.Abs(boxes[0].Z2 - 1) < Tolerance;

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
        BlockSandCastingLongFlask.Definitions("iiex").Single(),
        BlockSandCastingFloorFlask.Definitions("iiex").Single(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  internal static BlockSandCastingLongFlask Place(
    TestWorld world,
    int dx,
    int dz
  ) {
    var block = (BlockSandCastingLongFlask)
      world.World.GetBlock(new AssetLocation("iiex:casting-longflask-fire-n"));
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      Origin.X + 0.5 + dx,
      Origin.Y + 0.5,
      Origin.Z + 0.5 + dz
    );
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
    return (BlockSandCastingLongFlask)world.GetBlock(Origin);
  }

  // The north station spans x 0..1, z -3..0 about the principal; the other facings turn it by the side alone.
  private static IEnumerable<BlockPos> FillerPositions(string side) =>
    LongFlaskCells.Drag.Select(c => {
      var at = ExOrientation.RotateOffset(
        -c.X,
        c.Y,
        -c.Z,
        ExOrientation.AngleFromSide(side)
      );
      return Origin.AddCopy(at.X, at.Y, at.Z);
    });

  private static Cuboidf[] Selection(TestWorld world, BlockPos pos) =>
    world.Accessor.GetBlock(pos).GetSelectionBoxes(world.Accessor, pos);

  private static Cuboidf[] Collision(TestWorld world, BlockPos pos) =>
    world.Accessor.GetBlock(pos).GetCollisionBoxes(world.Accessor, pos);

  [Theory]
  [InlineData("n", 0, 4)]
  [InlineData("e", -4, 0)]
  [InlineData("s", 0, -4)]
  [InlineData("w", 4, 0)]
  // Fails when the sunk course keeps boxes other than the full cube up to the rim, or the principal's course one.
  public void The_sunk_course_is_the_full_cube_and_the_principals_course_is_empty(
    string side,
    int dx,
    int dz
  ) {
    TestWorld world = StandPlaced();
    BlockSandCastingLongFlask block = Place(world, dx, dz);
    Assert.Equal(side, block.Variant["side"]);

    BlockPos[] cells = [.. FillerPositions(side)];
    Assert.Equal(LongFlaskLayout.DragFillerCount, cells.Distinct().Count());
    BlockPos[] sunk = [.. cells.Where(p => p.Y == Origin.Y - 1)];
    Assert.Equal(LongFlaskLayout.PitCellCount, sunk.Length);
    Assert.All(
      sunk,
      pos => {
        Assert.True(IsFull(Collision(world, pos)), $"{side} {pos} collision");
        Assert.True(IsFull(Selection(world, pos)), $"{side} {pos} selection");
      }
    );
    Assert.All(
      cells.Where(p => p.Y == Origin.Y).Append(Origin),
      pos => {
        Assert.Empty(Collision(world, pos));
        Assert.Empty(Selection(world, pos));
      }
    );
  }

  private sealed class Sight(TestWorld world) : IWorldIntersectionSupplier {
    public Block GetBlock(BlockPos pos) => world.Accessor.GetBlock(pos);

    public Cuboidf[] GetBlockIntersectionBoxes(BlockPos pos) =>
      GetBlock(pos).GetSelectionBoxes(world.Accessor, pos);

    public Entity[] GetEntitiesAround(
      Vec3d position,
      float horRange,
      float vertRange,
      ActionConsumable<Entity>? matches = null
    ) => [];

    public bool IsValidPos(BlockPos pos) => true;

    public Vec3i MapSize => new(1024, 256, 1024);

    public IBlockAccessor blockAccessor => world.Accessor;
  }

  /// <summary>What the game's own picking ray hits from <paramref name="eye"/> towards <paramref name="at"/>, both in
  /// blocks from the principal's corner; null for nothing.</summary>
  internal static BlockSelection? Look(TestWorld world, Vec3d eye, Vec3d at) {
    Vec3d corner = Origin.ToVec3d();
    Vec3d from = corner.AddCopy(eye.X, eye.Y, eye.Z);
    Vec3d to = corner.AddCopy(
      at.X + (at.X - eye.X) * 0.5,
      at.Y + (at.Y - eye.Y) * 0.5,
      at.Z + (at.Z - eye.Z) * 0.5
    );
    return new AABBIntersectionTest(new Sight(world)).GetSelectedBlock(
      from,
      to
    );
  }

  [Fact]
  // Fails when the principal's empty cell stops the ray or throws, or the outline is not the sunk cell's top.
  public void A_look_through_the_principals_cell_outlines_the_sunk_cell() {
    TestWorld world = StandPlaced();
    Place(world, 0, 4);

    BlockSelection hit = Look(
      world,
      new Vec3d(0.5, 1.7, 2.1),
      new Vec3d(0.5, 0, 0.5)
    )!;

    Assert.Equal(Origin.DownCopy(), hit.Position);
    Assert.Equal(BlockFacing.UP, hit.Face);
    Assert.Equal(BlockSandCastingLongFlask.SandControl, hit.SelectionBoxId);
    Cuboidf[] outline = ControlOutline.Boxes(
      world.Accessor,
      hit.Position,
      hit.SelectionBoxId,
      hit.SelectionBoxIndex
    )!;
    Cuboidf whole = Assert.Single(outline);
    Assert.Equal(1f, whole.Y2, Tolerance);
    Assert.Equal(LongFlaskLayout.Columns, whole.X2 - whole.X1, Tolerance);
    Assert.Equal(LongFlaskLayout.Rows, whole.Z2 - whole.Z1, Tolerance);
    Assert.Empty(ControlOutline.Boxes(world.Accessor, Origin, null, 0) ?? []);
  }

  [Theory]
  [InlineData("n", 0, 4)]
  [InlineData("e", -4, 0)]
  [InlineData("s", 0, -4)]
  [InlineData("w", 4, 0)]
  // Fails when the break of a sunk cell is not handed to the principal, or leaves a cell of either course standing.
  public void A_break_of_a_sunk_cell_takes_the_whole_flask(
    string side,
    int dx,
    int dz
  ) {
    TestWorld world = StandPlaced();
    Place(world, dx, dz);
    BlockPos[] cells = [.. FillerPositions(side)];
    BlockPos struck = cells.Last(p => p.Y == Origin.Y - 1);

    world
      .Accessor.GetBlock(struck)
      .OnBlockBroken(world.World, struck, world.Player().Player);

    Assert.All(
      cells.Append(Origin),
      pos => Assert.Equal(0, world.Accessor.GetBlock(pos).Id)
    );
  }

  [Theory]
  [InlineData("Tap")]
  [InlineData("Tap2")]
  // Fails when the cup of a tap ends under the rim, where the ray meets the sunk cell: no ladle pours into it.
  public void A_ladle_aimed_at_a_tap_from_any_side_lands_in_its_cup(string tap) {
    TestWorld world = StandPlaced();
    Place(world, 0, 4);
    float[] box = DrawnTap(tap);
    CastingCellScenes rig = CastingCellScenes.RammedFullLongFlask();
    FlaskTapTests.ServeDrawn(rig, TappedFilling);
    var at = new Vec3d(
      (box[0] + box[3]) / 32.0,
      LongFlaskLayout.Rim / 16.0,
      (box[2] + box[5]) / 32.0
    );

    for (int i = 0; i < 200; i++) {
      double turn = i * 0.731;
      double off = 0.3 + i % 17 * 0.1;
      var eye = new Vec3d(
        at.X + Math.Cos(turn) * off,
        1.7 - i % 7 * 0.0613,
        at.Z + Math.Sin(turn) * off
      );
      BlockSelection hit = Look(world, eye, at)!;
      Assert.Equal(Origin.Y - 1, hit.Position.Y);
      Vec3d aimed = hit.HitPosition.AddCopy(
        hit.Position.X - Origin.X,
        hit.Position.Y - Origin.Y,
        hit.Position.Z - Origin.Z
      );
      Assert.True(rig.Cell.InCup(aimed), $"{tap} from {eye}: {aimed}");
    }
    Assert.False(rig.Cell.InCup(new Vec3d(at.X, at.Y, -2)));
  }

  [Theory]
  [InlineData("floor", "floorflask-filling-castchequerplates")]
  [InlineData("pit", "pitflask-filling-castgratebars")]
  // Fails when the cup of a tap ends under the flask's click box, where the ray meets it: no ladle pours into it.
  public void A_ladle_aimed_at_a_floor_or_pit_tap_lands_in_its_cup(
    string depth,
    string filling
  ) {
    TestWorld world = StandPlaced();
    world.Place(
      Origin,
      world.World.GetBlock(
        new AssetLocation($"iiex:casting-floorflask-{depth}-n")
      )
    );
    CastingCellScenes rig =
      depth == "pit"
        ? CastingCellScenes.RammedFullPitFlask()
        : CastingCellScenes.RammedFullFloorFlask();
    FlaskTapTests.ServeDrawn(rig, filling);
    ShapeElement tap = FlaskTapTests
      .Drawn(filling)
      .Elements.Single(e => e.Name == "Tap");
    var at = new Vec3d(
      (tap.From[0] + tap.To[0]) / 32,
      Selection(world, Origin).Max(b => b.Y2),
      (tap.From[2] + tap.To[2]) / 32
    );

    for (int i = 0; i < 200; i++) {
      double turn = i * 0.731;
      double off = 0.3 + i % 17 * 0.1;
      var eye = new Vec3d(
        at.X + Math.Cos(turn) * off,
        at.Y + 1.7 - i % 7 * 0.0613,
        at.Z + Math.Sin(turn) * off
      );
      BlockSelection hit = Look(world, eye, at)!;
      Assert.Equal(Origin, hit.Position);
      Assert.True(rig.Cell.InCup(hit.HitPosition), $"{eye}: {hit.HitPosition}");
    }
  }

  [Theory]
  [InlineData("longflask-fire-n", "longflask-filling-castbillets")]
  [InlineData("floorflask-floor-n", "floorflask-filling-castchequerplates")]
  [InlineData("floorflask-pit-n", "pitflask-filling-castgratebars")]
  // Fails when the spout a flask declares falls anywhere but at the middle of its drawn tap, onto the tap's floor.
  public void The_declared_spout_falls_into_the_drawn_tap(
    string flask,
    string filling
  ) {
    MoltenSpout spout = MoltenSpout.Of(
      StandPlaced().World.GetBlock(new AssetLocation($"iiex:casting-{flask}"))
    )!;
    ShapeElement[] drawn = FlaskTapTests.Drawn(filling).Elements;
    ShapeElement tap = drawn.Single(e => e.Name == "Tap");
    double sand = drawn.Where(e => e.Name.StartsWith("Sand")).Max(e => e.To[1]);

    Assert.Equal((tap.From[0] + tap.To[0]) / 2, spout.Lip.X, 1e-3);
    Assert.Equal((tap.From[2] + tap.To[2]) / 2, spout.Lip.Z, 1e-3);
    Assert.Equal(sand + 1, spout.Lip.Y, 1e-3);
    Assert.Equal(tap.To[1], spout.Landing, 1e-3);
  }

  private const string TappedFilling = "longflask-filling-castbillets";

  private static float[] DrawnTap(string name) {
    ShapeElement tap = FlaskTapTests
      .Drawn(TappedFilling)
      .Elements.Single(e => e.Name == name);
    return [.. tap.From.Select(v => (float)v), .. tap.To.Select(v => (float)v)];
  }
}
