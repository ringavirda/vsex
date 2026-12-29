using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Structural;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The boxes of the railing, the raking railing and the stairs, read off the placed blocks.</summary>
[Collection(ItemViewsCollection.Name)]
public sealed class RailingBoxesTests : IDisposable {
  private readonly TestWorld _world = Load();

  private static readonly string[] Facings = ["north", "west", "south", "east"];

  private static TestWorld Load() {
    TestWorld world = ItemViewsCollection.LoadIiex();
    foreach (
      Block block in world.World.Blocks.Where(b =>
        b?.Code?.Path.StartsWith("castiron-") == true
      )
    )
      block.OnLoadedNative(world.Api);
    return world;
  }

  public void Dispose() {
    _world.Dispose();
    ItemViewsCollection.Reseed();
  }

  private static float Round(float value) => MathF.Round(value, 5) + 0f;

  private static string Text(IEnumerable<Cuboidf> boxes) =>
    string.Join(
      " ",
      boxes.Select(b =>
        $"[{Round(b.X1)},{Round(b.Y1)},{Round(b.Z1)},{Round(b.X2)},{Round(b.Y2)},{Round(b.Z2)}]"
      )
    );

  private static Cuboidf Turned(Cuboidf box, int degrees) =>
    degrees == 0
      ? box.Clone()
      : box.RotatedCopy(0, degrees, 0, new Vec3d(0.5, 0, 0.5));

  private static Cuboidf RailingBox(RailingCell.PartKind kind, int index) =>
    Turned(
      kind == RailingCell.PartKind.Newel
        ? new(0.5f / 16, 0, 0.5f / 16, 4.5f / 16, 21.5f / 16, 4.5f / 16)
        : new(0, 0, 0.0625f, 1, 1.5f, 0.25f),
      RailingCell.RotationOfCorner(index)
    );

  private static readonly Cuboidf[] Steps =
  [
    new(0, 0, 0, 1, 0.5f, 1),
    new(0, 0.5f, 0.5f, 1, 1, 1),
  ];

  private static readonly Cuboidf[] GratingTreads =
  [
    new(0, 0.375f, 0, 1, 0.5f, 0.5f),
    new(0, 0.875f, 0.5f, 1, 1, 1),
  ];

  // The frame is a stair climbing south: left is the east side, the front is the north edge.
  private static List<Cuboidf> StairBoxes(
    StairRails held,
    string facing,
    int lift
  ) {
    var boxes = new List<Cuboidf>();
    foreach (
      var kind in new[]
      {
        StairRails.PartKind.FrontNewel,
        StairRails.PartKind.BackNewel,
      }
    )
      for (int side = 0; side < 2; side++)
        if (held.Has(kind, side)) {
          bool front = kind == StairRails.PartKind.FrontNewel;
          float x1 = side == 0 ? 11.5f / 16 : 0.5f / 16;
          float z1 = front ? 0.5f / 16 : 11.5f / 16;
          float y1 = (front ? 0.5f : 1f) - (1 - lift);
          boxes.Add(
            new(
              x1,
              Math.Max(y1, 0),
              z1,
              x1 + 4f / 16,
              y1 + 21.5f / 16,
              z1 + 4f / 16
            )
          );
        }
    for (int side = 0; side < 2; side++)
      if (held.Has(StairRails.PartKind.Rail, side)) {
        float x1 = side == 0 ? 0.8125f : 0.125f;
        float x2 = x1 + 0.0625f;
        boxes.Add(new(x1, 0.5f * lift, 0.5f, x2, 1.5f + lift, 1f));
        boxes.Add(new(x1, 0f, 0f, x2, 1f + lift, 0.5f));
      }
    int turn = (StairRails.FacingAngle(facing) + 180) % 360;
    return boxes.ConvertAll(b => Turned(b, turn));
  }

  private List<Cuboidf> Boxes(string code, StairRails held) {
    var pos = new BlockPos(20, 100, 20);
    _world.Accessor.SetBlock(
      _world.World.GetBlock(new AssetLocation(code)).BlockId,
      pos
    );
    _world.Accessor.GetBlockEntity<BlockEntityCastIronStair>(pos)!.Set(held);
    Block block = _world.Accessor.GetBlock(pos);
    return
    [
      .. block
        .GetSelectionBoxes(_world.Accessor, pos)
        .Skip(block is BlockCastIronStairs ? 2 : 0),
    ];
  }

  private static void Check(
    TestWorld world,
    BlockPos pos,
    IEnumerable<Cuboidf> expected,
    IEnumerable<string> ids,
    string state,
    List<string> wrong
  ) {
    Block block = world.Accessor.GetBlock(pos);
    string want = Text(expected);
    string selection = Text(block.GetSelectionBoxes(world.Accessor, pos));
    string collision = Text(block.GetCollisionBoxes(world.Accessor, pos));
    string particles = Text(
      block.GetParticleCollisionBoxes(world.Accessor, pos)
    );
    string pick = want == "" ? "[0,0,0,1,1,1]" : want;
    if (
      selection != pick
      || collision != want
      || particles != want
      || !ids.SequenceEqual(
        block
          .GetSelectionBoxes(world.Accessor, pos)
          .OfType<CuboidfWithId>()
          .Select(b => b.Id)
      )
    )
      wrong.Add($"{state}: {want} / {selection} / {collision}");
  }

  [Fact]
  // Fails when a part's box in a layout file moves, a layout or its stair steps are dropped from a block, a block shows a part it does not hold, or its boxes stand in another order than its parts, an empty railing cell has no selection box or a collision box, or particles land on other boxes than a player.
  public void Every_held_state_gives_the_boxes_of_its_parts() {
    TestWorld world = _world;
    var wrong = new List<string>();
    var pos = new BlockPos(10, 100, 10);
    int states = 0;
    world.Accessor.SetBlock(
      world.World.GetBlock(new AssetLocation("iiex:castiron-railing")).BlockId,
      pos
    );
    var railing = world.Accessor.GetBlockEntity<BlockEntityCastIronRailing>(
      pos
    )!;
    for (int mask = 0; mask < 256; mask++, states++) {
      var cell = new RailingCell(mask & 15, mask >> 4);
      railing.Set(cell);
      Check(
        world,
        pos,
        cell.Parts().Select(p => RailingBox(p.Kind, p.Index)),
        cell.Parts().Select(p => p.Id),
        $"railing {cell}",
        wrong
      );
    }

    foreach (string facing in Facings) {
      foreach (string hand in new[] { "left", "right", "both" })
        for (int mask = 0; mask < 16; mask++, states++)
          Stair(
            $"iiex:castiron-rakingrailing-{hand}-{facing}",
            new StairRails(0, mask & 3, mask >> 2),
            []
          );
      foreach (
        (string code, Cuboidf[] steps) in new[]
        {
          ($"iiex:castiron-stairs-fire-up-{facing}-free", Steps),
          ($"iiex:castiron-gratestairs-{facing}", GratingTreads),
        }
      )
        for (int mask = 0; mask < 64; mask++, states++)
          Stair(
            code,
            new StairRails(mask & 3, (mask >> 2) & 3, mask >> 4),
            steps
          );
    }

    void Stair(string code, StairRails held, Cuboidf[] own) {
      world.Accessor.SetBlock(
        world.World.GetBlock(new AssetLocation(code)).BlockId,
        pos
      );
      var be = world.Accessor.GetBlockEntity<BlockEntityCastIronStair>(pos)!;
      be.Set(held);
      int turn = (StairRails.FacingAngle(be.Facing) + 180) % 360;
      Check(
        world,
        pos,
        [
          .. own.Select(b => Turned(b, turn)),
          .. StairBoxes(be.Held, be.Facing, be.Lift),
        ],
        be.Held.Parts().Select(p => p.Id),
        $"{code} {held}",
        wrong
      );
    }

    Assert.Equal(256 + (4 * 3 * 16) + (4 * 2 * 64), states);
    Assert.True(
      wrong.Count == 0,
      $"{wrong.Count} of {states} differ:\n{string.Join("\n", wrong.Take(6))}"
    );
  }

  [Fact]
  // Fails when a cell holding no part offers no box to aim at, a break by a player leaves it standing, or a cell with no block entity shows every part of the layout.
  public void An_empty_railing_cell_can_be_aimed_at_and_broken() {
    var pos = new BlockPos(20, 100, 20);
    _world.Accessor.SetBlock(
      _world.World.GetBlock(new AssetLocation("iiex:castiron-railing")).BlockId,
      pos
    );
    Block block = _world.Accessor.GetBlock(pos);
    Assert.Single(block.GetSelectionBoxes(_world.Accessor, pos));

    TestPlayer player = _world.Player();
    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = pos, SelectionBoxIndex = 0 }
    );
    block.OnBlockBroken(_world.World, pos, player.Player);

    Assert.Equal(0, _world.Accessor.GetBlock(pos).BlockId);
    Assert.Single(block.GetSelectionBoxes(_world.Accessor, pos));
    Assert.Single(block.GetCollisionBoxes(_world.Accessor, pos));
  }

  [Fact]
  // Fails when the newel's box is not listed first, or is other than 4 x 21.5 x 4 about the axis 2.5 in from both edges of its corner, or a strip rises other than 1.5 over the edge.
  public void A_newels_box_comes_first_and_a_rail_is_a_strip_one_and_a_half_high() {
    var pos = new BlockPos(20, 100, 20);
    _world.Accessor.SetBlock(
      _world.World.GetBlock(new AssetLocation("iiex:castiron-railing")).BlockId,
      pos
    );
    _world
      .Accessor.GetBlockEntity<BlockEntityCastIronRailing>(pos)!
      .Set(new RailingCell(1 << 0, 1 << 2));
    Cuboidf[] boxes = _world
      .Accessor.GetBlock(pos)
      .GetSelectionBoxes(_world.Accessor, pos);

    Assert.Equal(21.5 / 16, boxes[0].Y2, 4);
    Assert.Equal(4.0 / 16, boxes[0].X2 - boxes[0].X1, 4);
    Assert.Equal(2.5 / 16, 1 - (boxes[0].X1 + boxes[0].X2) / 2, 4);
    Assert.Equal(2.5 / 16, 1 - (boxes[0].Z1 + boxes[0].Z2) / 2, 4);
    Assert.Equal(1.5, boxes[1].Y2, 4);
  }

  [Fact]
  // Fails when the front newel stands on the upper tread or the back newel on the lower one, or either is other than 4 x 21.5 x 4 voxels.
  public void A_front_newel_stands_on_the_lower_tread_and_a_back_newel_on_the_upper() {
    const string code = "iiex:castiron-stairs-fire-up-south-free";
    Cuboidf front = Boxes(code, new StairRails(0, 1, 0)).Single();
    Cuboidf back = Boxes(code, new StairRails(0, 0, 1)).Single();

    Assert.Equal(0.5, front.Y1, 4);
    Assert.Equal(1.0, back.Y1, 4);
    Assert.Equal(21.5 / 16, front.Y2 - front.Y1, 4);
    Assert.Equal(4.0 / 16, front.X2 - front.X1, 4);
    Assert.True(
      front.Z1 < 0.5 && back.Z1 > 0.5,
      "front north of back for a stair climbing south"
    );
    Assert.True(
      front.X1 > 0.5,
      "left newel on the east of a stair climbing south"
    );
  }

  [Fact]
  // Fails when a railing above a game stair is drawn as high as one in a stair's own cell.
  public void A_railing_above_a_game_stair_is_one_cell_lower() {
    Assert.Equal(
      Boxes("iiex:castiron-stairs-fire-up-north-free", new StairRails(1, 0, 0))
        .Select(b => b.Y2 - 1),
      Boxes("iiex:castiron-rakingrailing-left-north", new StairRails(0, 0, 0))
        .Select(b => b.Y2)
    );
  }

  [Fact]
  // Fails when a stair railed on both sides leaves its strips less than the player's 0.6 wide apart: the ranges 0.0625..0.25 and 0.75..0.9375 leave 0.5.
  public void A_stair_railed_on_both_sides_leaves_room_for_the_player() {
    var strips = Boxes(
        "iiex:castiron-stairs-fire-up-south-free",
        new StairRails(3, 0, 0)
      )
      .Where(b => b.Y2 > 1.0)
      .ToList();

    double low = strips.Where(b => b.X1 < 0.5).Max(b => b.X2);
    double high = strips.Where(b => b.X1 > 0.5).Min(b => b.X1);

    Assert.True(high - low >= 0.6, $"gap {high - low}");
  }
}
