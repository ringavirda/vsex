using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.CastIron.Railings;
using NSubstitute;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The railing cell's rules, read without a world: the aim, the refusals and the joins.</summary>
public class RailingCellTests {
  private const int N = 0,
    E = 1,
    S = 2,
    W = 3;

  private static RailingCell Of(int straight = 0, int newels = 0) =>
    new(straight, newels);

  private static int Bit(int index) => 1 << index;

  [Theory]
  [InlineData(0.5, 0.1, N)]
  [InlineData(0.9, 0.5, E)]
  [InlineData(0.5, 0.9, S)]
  [InlineData(0.1, 0.5, W)]
  [InlineData(0.5, 0.5, N)]
  [InlineData(0.3, 0.3, N)]
  [InlineData(0.7, 0.7, E)]
  [InlineData(0.2, 0.8, S)]
  // Fails when the edge is taken by a different measure than the least of z, 1 - x, 1 - z and x, or a tie goes to a later edge than the first met in n, e, s, w.
  public void A_straight_railing_takes_the_nearest_edge_and_ties_go_to_the_first_met(
    double x,
    double z,
    int edge
  ) => Assert.Equal(edge, RailingCell.EdgeAt(x, z));

  [Theory]
  [InlineData(0.2, 0.2, 0)]
  [InlineData(0.5, 0.2, 1)]
  [InlineData(0.8, 0.5, 2)]
  [InlineData(0.2, 0.5, 3)]
  [InlineData(0.5, 0.5, 2)]
  // Fails when the middle of a quadrant boundary falls on the west or north side instead of east and south.
  public void A_corner_part_takes_the_quadrant_hit_with_the_half_going_east_and_south(
    double x,
    double z,
    int corner
  ) => Assert.Equal(corner, RailingCell.CornerAt(x, z));

  [Fact]
  // Fails when a second railing on the same edge is let in, or one on the far edge is refused.
  public void An_edge_belongs_to_one_part() {
    RailingCell cell = Of(Bit(N));

    Assert.Equal(
      RailingCell.TakenCode,
      cell.TryAdd(RailingCell.PartKind.Straight, N, out _)
    );
    Assert.Null(
      cell.TryAdd(RailingCell.PartKind.Straight, S, out RailingCell both)
    );
    Assert.Equal(Bit(N) | Bit(S), both.Straight);
  }

  [Fact]
  // Fails when an L of two straight railings is let in with no newel at its corner, or the refusal leaves the cell changed.
  public void Two_straight_railings_meeting_at_a_corner_need_a_newel() {
    RailingCell north = Of(Bit(N));

    string? refusal = north.TryAdd(
      RailingCell.PartKind.Straight,
      W,
      out RailingCell after
    );

    Assert.Equal(RailingCell.NeedsNewelCode, refusal);
    Assert.Equal(north, after);
    Assert.Null(
      Of(Bit(N), Bit(0)).TryAdd(RailingCell.PartKind.Straight, W, out _)
    );
  }

  [Fact]
  // Fails when a newel is let out from between two railings that meet at its corner, or held when only one stands.
  public void A_newel_between_two_railings_cannot_be_taken_while_both_stand() {
    RailingCell l = Of(Bit(N) | Bit(W), Bit(0));

    Assert.Equal(
      RailingCell.NeedsNewelCode,
      l.TryRemove(RailingCell.PartKind.Newel, 0, out RailingCell kept)
    );
    Assert.Equal(l, kept);
    Assert.Null(
      Of(Bit(N), Bit(0))
        .TryRemove(RailingCell.PartKind.Newel, 0, out RailingCell gone)
    );
    Assert.Equal(0, gone.Newels);
  }

  [Fact]
  // Fails when a newel is let in twice at one corner.
  public void A_corner_holds_one_newel() =>
    Assert.Equal(
      RailingCell.TakenCode,
      Of(0, Bit(2)).TryAdd(RailingCell.PartKind.Newel, 2, out _)
    );

  [Fact]
  // Fails when a lone straight railing loses its stanchion, or keeps one once a newel stands at an end.
  public void A_straight_railing_with_faces_at_both_ends_keeps_its_stanchion_and_a_newel_replaces_it() {
    Assert.Equal(
      [
        new RailingCell.Piece("rail-face-face", 0),
        new RailingCell.Piece("stanchion", 0),
      ],
      Of(Bit(N)).Pieces(0, 0)
    );

    RailingCell newelled = Of(Bit(N), Bit(0));
    Assert.DoesNotContain(newelled.Pieces(0, 0), p => p.Name == "stanchion");
    Assert.Contains(newelled.Pieces(0, 0), p => p.Name == "rail-newel-face");
  }

  [Fact]
  // Fails when a newel with a rail ending at the next cell's face draws no stub, a stub on the wrong edge, or a stub with no newel to take it.
  public void A_newel_draws_the_last_length_of_a_run_that_ends_at_its_face() {
    RailingCell lone = Of(0, Bit(0));

    Assert.Equal([new RailingCell.Piece("newel", 0)], lone.Pieces(0, 0));
    Assert.Equal(
      [
        new RailingCell.Piece("newel", 0),
        new RailingCell.Piece("stub-leave", 0),
        new RailingCell.Piece("stub-arrive", 90),
      ],
      lone.Pieces(Bit(N), Bit(W))
    );
    Assert.Empty(Of().Pieces(Bit(N), Bit(W)));
  }

  [Fact]
  // Fails when a part's turn differs from n 0, w 90, s 180, e 270, or a corner's from nw 0, sw 90, se 180, ne 270.
  public void Parts_turn_about_the_cells_middle_by_edge_and_corner() {
    Assert.Equal(
      [0, 270, 180, 90],
      Enumerable
        .Range(0, 4)
        .Select(e => Of(Bit(e), 0).Pieces(0, 0)[0].RotationY)
    );
    Assert.Equal(
      [0, 270, 180, 90],
      Enumerable
        .Range(0, 4)
        .Select(k => Of(0, Bit(k)).Pieces(0, 0)[0].RotationY)
    );
  }

  [Theory]
  [InlineData(0, N, W)]
  [InlineData(1, E, N)]
  [InlineData(2, S, E)]
  [InlineData(3, W, S)]
  // Fails when a saved corner railing loses the railing on either edge it ran along, its newel, or a part saved beside it.
  public void A_saved_corner_railing_becomes_its_two_railings_and_a_newel_at_its_corner(
    int corner,
    int leaving,
    int arriving
  ) {
    int across = (corner + 2) % 4;
    RailingCell cell = RailingCell.FromSaved(0, Bit(corner), Bit(across));

    Assert.Equal(Bit(leaving) | Bit(arriving), cell.Straight);
    Assert.Equal(Bit(corner) | Bit(across), cell.Newels);
    Assert.Equal(0, cell.Unmet);
  }

  [Fact]
  // Fails when a cell saved with no corner railing is read as anything but its saved parts.
  public void A_cell_saved_without_a_corner_railing_reads_as_saved() =>
    Assert.Equal(
      Of(Bit(N) | Bit(S), Bit(1)),
      RailingCell.FromSaved(Bit(N) | Bit(S), 0, Bit(1))
    );

  [Fact]
  // Fails when the corner railing item is not remapped, or is remapped to anything but the straight railing.
  public void A_corner_railing_item_in_an_inventory_becomes_a_straight_railing() =>
    Assert.Equal(
      [("iiex:castiron-railing-corner", "iiex:castiron-railing-straight")],
      new RailingCornerMigration()
        .GetRemaps(Substitute.For<ICoreServerAPI>())
        .Select(r => (r.oldCode.ToString(), r.newCode.ToString()))
        .ToArray()
    );
}
