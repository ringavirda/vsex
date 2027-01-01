using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The open upper jaw stands in the cell above the nest, which has no box of its own: a look at it there
/// picks the blades.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShearAimTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Set in from the corner so every facing stays at positive coordinates: the ray walk truncates its start to int.
  private readonly BlockPos _pos = shared.Cell(8).AddCopy(6, 0, 6);

  // Fails when a box reaching out of its cell is not served in the cell above (mutant: the reaches are not
  // indexed).
  [Theory]
  [InlineData("n", "shear")]
  [InlineData("w", "shear")]
  [InlineData("s", "shear")]
  [InlineData("e", "shear")]
  [InlineData("n", "shearmirror")]
  [InlineData("w", "shearmirror")]
  [InlineData("s", "shearmirror")]
  [InlineData("e", "shearmirror")]
  public void A_look_at_the_upper_jaw_above_the_nest_cell_picks_the_blades(
    string orientation,
    string hand
  ) {
    using var fixture = new HarmonyFixture(
      "iiex.shearaim",
      typeof(FreeCellReach).Assembly
    );
    var block = (BlockShear)
      _world.World.GetBlock(
        new AssetLocation($"iiex:forming-{hand}-{orientation}")
      );
    block.OnLoaded(_world.Api);
    var drawn = new BlockEntityShear();
    _world.Place(_pos, block, drawn);
    _world.Initialize(drawn);
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        _pos,
        block.StructureAngle
      )
    )
      _world.PlaceFiller(cell.Pos, principal: _pos);
    BlockPos nest = block.NestCell(_pos);
    // Voxel 7 of the nest cell along x (9 mirrored), 2 above its top, seen along the shaft from either side.
    double x = (hand == BlockShear.Mirror ? 9 : 7) / 16.0;
    BlockSelection? sel = null;
    try {
      FreeCellReach.Track(_world.Accessor, _pos);
      foreach (double from in new[] { -1.5, 1.5 }) {
        Vec3d eye = Turned(nest, x, 4 / 16.0 + from, block);
        Vec3d jaw = Turned(nest, x, 4 / 16.0, block);
        sel = new AABBIntersectionTest(
          new BellyHelveAimTests.Sight(_world)
        ).GetSelectedBlock(eye, eye.AddCopy(jaw.SubCopy(eye).Mul(2)));

        Assert.NotNull(sel);
        Assert.Equal(nest, sel.Position);
        Assert.Equal("blades", sel.SelectionBoxId);
        Assert.True(sel.HitPosition.Y > 1, $"hit at {sel.HitPosition}");
      }
    } finally {
      FreeCellReach.Forget(_pos);
    }
  }

  // Fails when the lower blade's block or the feed table is not a box of the nest (mutant: the lower blade's "nest"
  // control taken out of the layouts and its box back in the cell's selection list).
  [Theory]
  [InlineData("shear", true)]
  [InlineData("shear", false)]
  [InlineData("shearmirror", true)]
  [InlineData("shearmirror", false)]
  public void The_lower_blades_block_takes_clicks_as_the_feed_table_does(
    string hand,
    bool underBlade
  ) {
    var block = (BlockShear)
      _world.World.GetBlock(new AssetLocation($"iiex:forming-{hand}-n"));
    block.OnLoaded(_world.Api);
    var drawn = new BlockEntityShear();
    _world.Place(_pos, block, drawn);
    _world.Initialize(drawn);
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        _pos,
        block.StructureAngle
      )
    )
      _world.PlaceFiller(cell.Pos, principal: _pos);
    BlockPos nest = block.NestCell(_pos);
    bool mirrored = hand == BlockShear.Mirror;
    double x = (mirrored ? 9 : 7) / 16.0;
    // The lower blade's block is at the north face of the cell, the feed table at the south.
    double z = (underBlade ? 4 : 14) / 16.0;
    Vec3d at = new(nest.X + x, nest.Y + 6 / 16.0, nest.Z + z);
    Vec3d eye = at.AddCopy(0.0, 0.0, underBlade ? -1.5 : 1.5);

    BlockSelection? sel = new AABBIntersectionTest(
      new BellyHelveAimTests.Sight(_world)
    ).GetSelectedBlock(eye, eye.AddCopy(at.SubCopy(eye).Mul(2)));

    Assert.NotNull(sel);
    Assert.Equal(nest, sel.Position);
    Assert.Equal("nest", sel.SelectionBoxId);
    Assert.Equal(
      2,
      _world
        .Accessor.GetBlock(nest)
        .GetSelectionBoxes(_world.Accessor, nest)
        .Count(b => b is CuboidfWithId { Id: "nest" })
    );

    (TestWorld world, BlockEntityShear shear, BlockPos pos) =
      ShearStationTests.Shear(ShearStationTests.Registry(), hand: hand);
    using (world) {
      shear.TryFitBlades(ShearStationTests.Blades(world, 1), out _);
      ShearStationTests.Turning(world, pos);
      TestPlayer player = world.Player();
      BlockPos clicked = pos.AddCopy(
        sel.Position.X - _pos.X,
        0,
        sel.Position.Z - _pos.Z
      );
      string box = sel.SelectionBoxId;
      bool Click() =>
        ((IFillerInteractionTarget)world.GetBlock(pos)).OnFillerInteractStart(
          world.World,
          player.Player,
          new BlockSelection {
            Position = pos,
            SelectionBoxId = box,
            SelectionBoxIndex = sel.SelectionBoxIndex,
          },
          clicked
        );

      player.Hold(ShearStationTests.Stock(world));
      Assert.True(Click());
      Assert.True(shear.IsResting);
      shear.PullLever();
      Assert.True(shear.IsCutting);

      player.Hold(new ItemStack(world.RegisterItem("game:wrench-iron")));
      Assert.True(Click());
      Assert.False(shear.IsStroking);

      player.Player.InventoryManager.ActiveHotbarSlot.Itemstack = null;
      player.Player.Entity.Controls.ShiftKey = true;
      box = "blades";
      Assert.True(Click());
      Assert.False(shear.HasBlades);
    }
  }

  // Fails when a collision box of a cell lets particles through, the hand lever's among them (mutant: a particle list
  // on the cell that leaves one of its boxes out).
  [Theory]
  [InlineData("shear", 1)]
  [InlineData("shearmirror", -1)]
  public void Particles_stop_at_every_box_of_a_cell(string hand, int side) {
    var block = (BlockShear)
      _world.World.GetBlock(new AssetLocation($"iiex:forming-{hand}-n"));
    block.OnLoaded(_world.Api);
    var drawn = new BlockEntityShear();
    _world.Place(_pos, block, drawn);
    _world.Initialize(drawn);
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        _pos,
        block.StructureAngle
      )
    )
      _world.PlaceFiller(cell.Pos, principal: _pos);

    foreach (
      (int along, int up, int boxes) in new[]
      {
        (-2, 0, 3),
        (1, 0, 3),
        (-1, 1, 2),
      }
    ) {
      BlockPos at = _pos.AddCopy(along * side, up, 0);
      Block filler = _world.Accessor.GetBlock(at);
      Assert.Equal(boxes, filler.GetCollisionBoxes(_world.Accessor, at).Length);
      Assert.Equal(
        boxes,
        filler.GetParticleCollisionBoxes(_world.Accessor, at).Length
      );
    }
  }

  // The point 18 voxels above `nest`'s floor at (x, z) of its north frame, turned with the block.
  private static Vec3d Turned(
    BlockPos nest,
    double x,
    double z,
    BlockShear block
  ) {
    var point = new Cuboidf((float)x, 0f, (float)z, (float)x, 0f, (float)z);
    Cuboidf at = ExOrientation.RotateBoxes([point], block.StructureAngle)[0];
    return new Vec3d(nest.X + at.X1, nest.Y + 18 / 16.0, nest.Z + at.Z1);
  }
}

/// <summary>The clutch's hand lever, a bar standing from the rock shaft to a grip over the blade lever.</summary>
public abstract class ShearGripStand(IiexWorld shared) {
  protected readonly TestWorld _world = shared.World;

  // Set in from the corner so every facing stays at positive coordinates: the ray walk truncates its start to int.
  protected readonly BlockPos _pos = shared.Cell(8).AddCopy(6, 0, 6);

  // Voxels from the floor.
  protected const double EyeY = 1.7 * 16;

  protected BlockShear Stand(string hand, string orientation) {
    var block = (BlockShear)
      _world.World.GetBlock(
        new AssetLocation($"iiex:forming-{hand}-{orientation}")
      );
    block.OnLoaded(_world.Api);
    var drawn = new BlockEntityShear();
    _world.Place(_pos, block, drawn);
    _world.Initialize(drawn);
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        _pos,
        block.StructureAngle
      )
    )
      _world.PlaceFiller(cell.Pos, principal: _pos);
    return block;
  }

  // A point of the drawn hand's frame, voxels from the principal cell's corner.
  protected Vec3d Point(BlockShear block, double x, double y, double z) {
    bool mirrored = block.Code.Path.Contains($"-{BlockShear.Mirror}-");
    float across = (float)(mirrored ? 16 - x : x) / 16f;
    var point = new Cuboidf(
      across,
      0f,
      (float)z / 16f,
      across,
      0f,
      (float)z / 16f
    );
    Cuboidf at = ExOrientation.RotateBoxes([point], block.StructureAngle)[0];
    return new Vec3d(_pos.X + at.X1, _pos.Y + y / 16.0, _pos.Z + at.Z1);
  }

  protected string? Picked(Vec3d eye, Vec3d at) =>
    new AABBIntersectionTest(new BellyHelveAimTests.Sight(_world))
      .GetSelectedBlock(eye, eye.AddCopy(at.SubCopy(eye).Mul(2)))
      ?.SelectionBoxId;

  // Before the lever, behind it and where the stock is fed.
  protected Vec3d[] Eyes(BlockShear block) =>
    [
      Point(block, -8.6, EyeY, -14),
      Point(block, -8.6, EyeY, 32),
      Point(block, -26, EyeY, -10),
    ];

  // The middle of the grip, 18.5 up the lever from the rock shaft at (5.6, 13.4).
  protected Vec3d Grip(BlockShear block, float lean) {
    double rad = lean * GameMath.DEG2RAD;
    return Point(
      block,
      -8.6,
      5.6 + 18.5 * Math.Cos(rad),
      13.4 + 18.5 * Math.Sin(rad)
    );
  }
}

/// <summary>The hand lever at rest under a player's look and in his way.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShearGripAimTests(IiexWorld shared)
  : ShearGripStand(shared),
    IClassFixture<IiexWorld> {
  // Fails when the grip cannot be picked at rest, or a look at the pulled grip works the piece or the blades (mutants: the
  // clutch's box left at the fork; a "blades" box where the pulled grip leans; the box 8 voxels across).
  [Theory]
  [InlineData("shear", "n")]
  [InlineData("shear", "w")]
  [InlineData("shear", "s")]
  [InlineData("shear", "e")]
  [InlineData("shearmirror", "n")]
  [InlineData("shearmirror", "w")]
  [InlineData("shearmirror", "s")]
  [InlineData("shearmirror", "e")]
  public void The_grip_is_picked_from_every_side(
    string hand,
    string orientation
  ) {
    using var fixture = new HarmonyFixture(
      "iiex.shearlever",
      typeof(FreeCellReach).Assembly
    );
    BlockShear block = Stand(hand, orientation);
    Vec3d[] eyes = Eyes(block);
    try {
      FreeCellReach.Track(_world.Accessor, _pos);
      foreach (Vec3d eye in eyes) {
        Assert.Equal("clutch", Picked(eye, Grip(block, 0f)));
        string? pulled = Picked(
          eye,
          Grip(block, BlockEntityShear.LeverThrowDeg)
        );
        Assert.NotEqual("nest", pulled);
        Assert.NotEqual("blades", pulled);
      }
      Assert.NotEqual("clutch", Picked(eyes[0], Point(block, -8.6, 18, 2)));
      Assert.NotEqual("clutch", Picked(eyes[1], Point(block, -3, 16.5, 6)));
    } finally {
      FreeCellReach.Forget(_pos);
    }
  }

  // Fails when a collision box stands in the way to a working place, or the lever's box takes a look meant for the nest or
  // the blades (mutants: the clutch's collision out in front; a voxel wider; its box across the nest).
  [Theory]
  [InlineData("shear", "n")]
  [InlineData("shear", "w")]
  [InlineData("shear", "s")]
  [InlineData("shear", "e")]
  [InlineData("shearmirror", "n")]
  [InlineData("shearmirror", "w")]
  [InlineData("shearmirror", "s")]
  [InlineData("shearmirror", "e")]
  public void A_player_walks_to_the_feed_stand_and_reaches_what_it_works(
    string hand,
    string orientation
  ) {
    using var fixture = new HarmonyFixture(
      "iiex.shearfeed",
      typeof(FreeCellReach).Assembly
    );
    BlockShear block = Stand(hand, orientation);
    Cuboidd[] solid =
    [
      .. StructureFillers
        .FootprintCells(block, _pos, block.StructureAngle)
        .Select(cell => cell.Pos)
        .Append(_pos)
        .SelectMany(cell =>
          (
            _world
              .Accessor.GetBlock(cell)
              .GetCollisionBoxes(_world.Accessor, cell)
            ?? []
          ).Select(box => box.ToDouble().Translate(cell.X, cell.Y, cell.Z))
        ),
    ];

    // Each stand's x and z, walked to from three blocks further out in quarter voxels.
    foreach (
      var (x, z) in new[]
      {
        (-8.6, -14.0),
        (-8.6, 32.0),
        (-26.0, -10.0),
        (-26.0, 32.0),
      }
    )
      for (double out_ = 48; out_ >= 0; out_ -= 0.25) {
        Vec3d feet = Point(block, x, 0, z < 0 ? z - out_ : z + out_);
        var body = new Cuboidd(
          feet.X - 0.3,
          feet.Y,
          feet.Z - 0.3,
          feet.X + 0.3,
          feet.Y + 1.85,
          feet.Z + 0.3
        );
        Assert.DoesNotContain(solid, box => box.Intersects(body));
      }

    bool Blocked(double x, double y, double z) {
      Vec3d at = Point(block, x, y, z);
      return solid.Any(box => box.Contains(at.X, at.Y, at.Z));
    }
    // Half way up the bar, and half a voxel off each of its four sides.
    Assert.True(Blocked(-8.5, 10, 13));
    Assert.False(Blocked(-10.5, 10, 13));
    Assert.False(Blocked(-6.5, 10, 13));
    Assert.False(Blocked(-8.5, 10, 10.5));
    Assert.False(Blocked(-8.5, 10, 15.5));

    Vec3d front = Eyes(block)[2];
    Vec3d table = Point(block, -26, EyeY, 32);
    try {
      FreeCellReach.Track(_world.Accessor, _pos);
      foreach (Vec3d eye in new[] { front, table }) {
        Assert.Equal("clutch", Picked(eye, Grip(block, 0f)));
        Assert.Equal("blades", Picked(eye, Point(block, -26, 18, 2)));
      }
      // The lower blade's block from its own side, the feed table from its own side, at its middle and nearest the lever.
      Assert.Equal("nest", Picked(front, Point(block, -26, 6, 2)));
      Assert.Equal("nest", Picked(table, Point(block, -26, 6, 14)));
      Assert.Equal("nest", Picked(table, Point(block, -14, 10, 14)));
    } finally {
      FreeCellReach.Forget(_pos);
    }
  }
}

/// <summary>The hand lever from its pull to the end of the stroke.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShearPulledLeverTests(IiexWorld shared)
  : ShearGripStand(shared),
    IClassFixture<IiexWorld> {
  // Fails when the pulled lever keeps a box before the stroke ends or lacks one after it, live or read from its tree
  // (mutants: StateOf always null; Hidden only once the tooth is caught; Hidden only while the shaft turns).
  [Theory]
  [InlineData("shear", true)]
  [InlineData("shear", false)]
  [InlineData("shearmirror", true)]
  [InlineData("shearmirror", false)]
  public void The_pulled_lever_has_no_box_until_the_stroke_ends(
    string hand,
    bool turns
  ) {
    using var fixture = new HarmonyFixture(
      "iiex.shearpulled",
      typeof(FreeCellReach).Assembly
    );
    BlockShear block = Stand(hand, "n");
    var shear = (BlockEntityShear)_world.Accessor.GetBlockEntity(_pos);
    Complete(shear);
    Vec3d eye = Eyes(block)[1];
    Vec3d back = Point(block, -8.6, 16.5, 6);
    Vec3d bar = Point(block, -8.5, 10, 13);

    (string? Id, bool Hit, bool Solid) Look() {
      BlockSelection? hit = new AABBIntersectionTest(
        new BellyHelveAimTests.Sight(_world)
      ).GetSelectedBlock(eye, eye.AddCopy(back.SubCopy(eye).Mul(2)));
      bool solid = StructureFillers
        .FootprintCells(block, _pos, block.StructureAngle)
        .Select(cell => cell.Pos)
        .Append(_pos)
        .Any(cell =>
          (
            _world
              .Accessor.GetBlock(cell)
              .GetCollisionBoxes(_world.Accessor, cell)
            ?? []
          ).Any(box =>
            box.ToDouble()
              .Translate(cell.X, cell.Y, cell.Z)
              .Contains(bar.X, bar.Y, bar.Z)
          )
        );
      return (hit?.SelectionBoxId, hit != null, solid);
    }
    // What the entity shows, and what a copy read from its saved tree shows in its place.
    void Shows((string?, bool, bool) expected) {
      Assert.Equal(expected, Look());
      var tree = new TreeAttribute();
      shear.ToTreeAttributes(tree);
      var copy = new BlockEntityShear { Pos = _pos, Block = block };
      copy.FromTreeAttributes(tree, _world.World);
      Complete(copy);
      _world.Place(_pos, block, copy);
      try {
        Assert.Equal(expected, Look());
      } finally {
        _world.Place(_pos, block, shear);
      }
    }

    try {
      FreeCellReach.Track(_world.Accessor, _pos);
      double angle = 0.5;
      void Turn(float speed) =>
        ShearStationTests.Turning(_world, _pos, speed, angle: angle);
      Turn(turns ? 1f : 0f);
      Assert.True(
        shear.TryFitBlades(
          _world
            .World.Collectibles.Where(c => c?.Code != null)
            .Select(c => new ItemStack(c))
            .First(ShearBladeItemDefinitions.IsBladeSet),
          out _
        )
      );
      Shows(("clutch", true, true));

      Assert.Equal(ShearVerdict.Ok, shear.PullLever());
      Shows((null, true, false));
      if (!turns) {
        for (int i = 0; i < 20; i++)
          shear.AdvanceStroke(0.25f);
        Shows((null, true, false));
      }
      int ticks = 0;
      while (shear.ClutchIn && ticks++ < 800) {
        Shows((null, true, false));
        angle += 0.25;
        Turn(1f);
        shear.AdvanceStroke(0.25f);
      }

      Assert.InRange(ticks, 50, 799);
      Shows(("clutch", true, true));
    } finally {
      FreeCellReach.Forget(_pos);
    }
  }

  private static void Complete(BlockEntityShear shear) {
    var rcc = new ExRightClickConstructable(shear);
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages =
        [
          .. DefinitionStages
            .Names(BlockShear.Definitions)
            .Select(name => new ExConstructionStage { Name = name! }),
        ],
        CurrentCompletedStage = 2,
      }
    );
    shear.Behaviors.RemoveAll(b => b is ExRightClickConstructable);
    shear.Behaviors.Add(rcc);
  }
}
