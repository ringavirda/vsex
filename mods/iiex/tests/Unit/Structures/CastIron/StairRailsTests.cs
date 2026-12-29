using System;
using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.CastIron.Railings;
using IronIndustryExpanded.Structures.CastIron.Stairs;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a railed stair holds, read without a world: the parts, the half of the climb aimed at and the shapes drawn.</summary>
public class StairRailsTests {
  private static readonly Func<int, (int Leave, int Arrive)> NoStubs = _ =>
    (0, 0);

  private static List<StairRails.Piece> Drawn(
    StairRails held,
    string facing = "north",
    int lift = 1,
    int lowerStub = 0,
    Func<int, (int Leave, int Arrive)>? levelStubs = null
  ) => held.Pieces(facing, lift, lowerStub, levelStubs ?? NoStubs);

  [Theory]
  [InlineData("north", 0.5, 0.9, true)]
  [InlineData("north", 0.5, 0.1, false)]
  [InlineData("south", 0.5, 0.1, true)]
  [InlineData("south", 0.5, 0.9, false)]
  [InlineData("east", 0.1, 0.5, true)]
  [InlineData("east", 0.9, 0.5, false)]
  [InlineData("west", 0.9, 0.5, true)]
  [InlineData("west", 0.1, 0.5, false)]
  // Fails when the front half of a climb is taken on the wrong end for a facing, or the other axis decides it.
  public void The_front_half_is_the_lower_tread_of_the_flight(
    string facing,
    double x,
    double z,
    bool front
  ) => Assert.Equal(front, StairRails.FrontHalf(facing, new Vec3d(x, 1, z)));

  [Fact]
  // Fails when a part is added to or taken from the mask of another kind or side, or an empty stair reads as holding a part.
  public void A_part_is_added_and_taken_in_its_own_kind_and_side() {
    StairRails held = new StairRails(0, 0, 0)
      .With(StairRails.PartKind.Rail, 1)
      .With(StairRails.PartKind.FrontNewel, 0)
      .With(StairRails.PartKind.BackNewel, 1);

    Assert.Equal(new StairRails(2, 1, 2), held);
    Assert.True(held.Has(StairRails.PartKind.Rail, 1));
    Assert.False(held.Has(StairRails.PartKind.Rail, 0));
    Assert.False(held.IsEmpty);
    Assert.Equal(
      new StairRails(0, 1, 2),
      held.Without(StairRails.PartKind.Rail, 1)
    );
    Assert.True(
      held.Without(StairRails.PartKind.Rail, 1)
        .Without(StairRails.PartKind.FrontNewel, 0)
        .Without(StairRails.PartKind.BackNewel, 1)
        .IsEmpty
    );
  }

  [Fact]
  // Fails when a held part is dropped from the kinds a broken stair returns, or counted twice.
  public void Each_part_is_one_placed_kind() =>
    Assert.Equal(
      [
        StairRails.PartKind.Rail,
        StairRails.PartKind.Rail,
        StairRails.PartKind.FrontNewel,
        StairRails.PartKind.BackNewel,
      ],
      new StairRails(3, 1, 2).PlacedKinds().OrderBy(k => k)
    );

  [Fact]
  // Fails when a newel's box is not listed ahead of the railings, the front newel is not listed before the back one, or a railing is other than two strips.
  public void The_newels_come_first_then_each_railing_as_two_strips() {
    List<StairRails.Part> parts = new StairRails(3, 1, 2).Parts();

    Assert.Equal(
      [
        StairRails.PartKind.FrontNewel,
        StairRails.PartKind.BackNewel,
        StairRails.PartKind.Rail,
        StairRails.PartKind.Rail,
        StairRails.PartKind.Rail,
        StairRails.PartKind.Rail,
      ],
      parts.Select(p => p.Kind)
    );
    Assert.Equal([0, 1, 0, 0, 1, 1], parts.Select(p => p.Side));
  }

  [Fact]
  // Fails when a railing draws no stanchion on its own, or keeps the stanchion under a newel that replaces it.
  public void A_railing_with_no_newel_keeps_its_stanchion_and_a_newel_replaces_it() {
    Assert.Equal(
      [
        new StairRails.Piece("raker-face-face", 90, 16),
        new StairRails.Piece("raker-stanchion", 90, 16),
      ],
      Drawn(new StairRails(1, 0, 0))
    );
    Assert.Equal(
      [
        new StairRails.Piece("rakel-face-face", 270, 16),
        new StairRails.Piece("rakel-stanchion", 270, 16),
      ],
      Drawn(new StairRails(2, 0, 0))
    );
    Assert.DoesNotContain(
      Drawn(new StairRails(1, 1, 0)),
      p => p.Name.EndsWith("stanchion")
    );
    Assert.DoesNotContain(
      Drawn(new StairRails(1, 0, 1)),
      p => p.Name.EndsWith("stanchion")
    );
  }

  [Fact]
  // Fails when a railing ends in a face where a newel stands at that end, or at a newel where none stands.
  public void A_railing_ends_in_a_newel_at_each_end_that_holds_one() {
    Assert.Contains(
      Drawn(new StairRails(1, 1, 0)),
      p => p.Name == "raker-newel-face"
    );
    Assert.Contains(
      Drawn(new StairRails(1, 0, 1)),
      p => p.Name == "raker-face-newel"
    );
    Assert.Contains(
      Drawn(new StairRails(2, 2, 2)),
      p => p.Name == "rakel-newel-newel"
    );
  }

  [Theory]
  [InlineData("north", 90)]
  [InlineData("west", 180)]
  [InlineData("south", 270)]
  [InlineData("east", 0)]
  // Fails when the shapes of a flight are turned other than by its facing from the north they are drawn for.
  public void The_shapes_turn_with_the_facing(string facing, int turn) =>
    Assert.Equal(
      turn,
      Drawn(new StairRails(1, 0, 0), facing).First().RotationY
    );

  [Fact]
  // Fails when a railing in a stair's own cell is not lifted a cell, or one above a game stair is, or a front newel is not set 8 voxels below its cell's tread.
  public void The_lift_follows_the_cell_the_parts_stand_in() {
    Assert.All(
      Drawn(new StairRails(1, 1, 0), lift: 1),
      p => Assert.Equal(p.Name == "newel" ? 8 : 16, p.Lift)
    );
    Assert.All(
      Drawn(new StairRails(1, 1, 0), lift: 0),
      p => Assert.Equal(p.Name == "newel" ? -8 : 0, p.Lift)
    );
  }

  [Fact]
  // Fails when a front newel takes the last length of a run that ends at the stair below's face on the side with no railing there, or drops it where there is one.
  public void A_front_newel_takes_the_stub_of_the_stair_below_on_its_side() {
    StairRails held = new(3, 1, 0);

    Assert.DoesNotContain(Drawn(held), p => p.Name.EndsWith("stub"));
    Assert.Equal(
      ["raker-stub"],
      Drawn(held, lowerStub: 1)
        .Where(p => p.Name.EndsWith("stub"))
        .Select(p => p.Name)
    );
    Assert.DoesNotContain(
      Drawn(new StairRails(3, 0, 1), lowerStub: 3),
      p => p.Name.EndsWith("stub")
    );
  }

  [Fact]
  // Fails when a level railing at the foot of a flight is joined to the front newel, which asks for the stubs of the level cell above.
  public void A_front_newel_never_asks_the_level_railing_beside_it() {
    int asked = 0;

    List<StairRails.Piece> drawn = Drawn(
      new StairRails(0, 3, 0),
      levelStubs: _ => {
        asked++;
        return (15, 15);
      }
    );

    Assert.Equal(0, asked);
    Assert.DoesNotContain(drawn, p => p.Name.StartsWith("stub"));
  }

  [Fact]
  // Fails when a back newel draws the stubs of the level railing of the cell above for the wrong corner, or none.
  public void A_back_newel_takes_the_stubs_of_the_level_railing_at_its_corner() {
    var corners = new List<int>();

    List<StairRails.Piece> drawn = Drawn(
      new StairRails(0, 0, 1),
      levelStubs: corner => {
        corners.Add(corner);
        return (1, 8);
      }
    );

    Assert.Equal([RailingCell.TurnedCorner(0, 0)], corners);
    Assert.Contains(drawn, p => p.Name == "stub-leave");
    Assert.Contains(drawn, p => p.Name == "stub-arrive");
  }
}
