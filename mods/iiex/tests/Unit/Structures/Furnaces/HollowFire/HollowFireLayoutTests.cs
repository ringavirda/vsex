using System;
using System.Linq;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Stock;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's seven places, admission by size, leaves, soak and leaks, as pure numbers.</summary>
public class HollowFireLayoutTests {
  private static readonly Heated Bloom = new(5f, 2f, 2f),
    Bar = new(20f, 2f, 0.5f),
    WideBar = new(20f, 8f, 1f),
    LongBar = new(40f, 8f, 1f),
    Sheet = new(40f, 20f, 3f);

  private static Floor[] Laid(params (Place Place, Heated Heated)[] pieces) =>
    [.. pieces.Select(p => FloorOf(p.Place, p.Heated, 0))];

  // Fails when the short limit of 14 is set to 10 (the 12 long rod is long).
  [Fact]
  public void Kind_by_size() {
    WorkPiece bar = new(StockFormRegistry.Shared.All["platebar"], 0.25f, 0f);

    Assert.Equal(Kind.Short, KindOf(12f, 1f));
    Assert.Equal(20f, bar.Length, 2);
    Assert.Equal(Kind.Long, KindOf(bar));
    Assert.Equal(Kind.Plate, KindOf(10f, 12f));
  }

  // Fails when any one of the three checks is removed: each piece breaks only that limit.
  [Fact]
  public void Refuses_past_the_fire() {
    Assert.Equal(Refusal.TooLong, Admit(41f, 2f, 1f));
    Assert.Equal(Refusal.TooWide, Admit(10f, 21f, 1f));
    Assert.Equal(Refusal.TooThick, Admit(10f, 2f, 7.5f));
    Assert.Equal(Refusal.None, Admit(10f, 2f, 7f));
    Assert.Equal(Refusal.NotStock, Admit(null));
    Assert.Equal(Refusal.None, Admit(40f, 20f, 3f));
  }

  // Fails when a long bar shuts both stove places of its row whatever its length (Overlaps reads true in one row).
  [Fact]
  public void A_bar_of_20_leaves_the_stove_end_it_does_not_reach() {
    Floor[] front = Laid((Place.LongFront, WideBar));

    Assert.Null(FreeSlot(Place.WestFront, Bloom, [], front));
    Assert.Equal(0, FreeSlot(Place.EastFront, Bloom, [], front));
  }

  // Fails when Overlaps leaves out the z test: the narrow bar then shuts the whole west stove of its row.
  [Fact]
  public void A_bloom_lies_beside_a_narrow_bar() =>
    Assert.Equal(
      1,
      FreeSlot(Place.WestFront, Bloom, [], Laid((Place.LongFront, Bar)))
    );

  // Fails when Overlaps leaves out the x test for the far stove's end.
  [Fact]
  public void A_bar_the_hollows_length_shuts_its_row_and_no_other() {
    Floor[] back = Laid((Place.LongBack, LongBar));

    Assert.Null(FreeSlot(Place.WestBack, Bloom, [], back));
    Assert.Null(FreeSlot(Place.EastBack, Bloom, [], back));
    Assert.Equal(0, FreeSlot(Place.WestFront, Bloom, [], back));
    Assert.Equal(0, FreeSlot(Place.LongFront, LongBar, [], back));
  }

  // Fails when the plate is passed over as a piece of another row.
  [Fact]
  public void A_full_plate_shuts_all_six() {
    Floor[] plate = Laid((Place.Plate, Sheet));

    foreach (Place place in Enum.GetValues<Place>().Where(p => p < Place.Plate)) {
      Heated heated = place < Place.LongBack ? Bloom : Bar;
      Assert.Null(FreeSlot(place, heated, [], plate));
      Assert.Null(FreeSlot(Place.Plate, Sheet, [], Laid((place, heated))));
    }
  }

  // Fails when the floor test is dropped: seat 0 is under the bloom, and seat 4 above it has the same floor.
  [Fact]
  public void A_bar_takes_the_seats_a_bloom_leaves_and_hangs_over_none() {
    Floor[] bloom = Laid((Place.WestFront, Bloom));

    Assert.Equal(1, FreeSlot(Place.LongFront, Bar, [], bloom));
    Assert.Equal(5, FreeSlot(Place.LongFront, Bar, [1, 2, 3], bloom));
  }

  // Fails when a bar needs both leaves whatever its length, or a stove place the far side's.
  [Fact]
  public void Leaves_a_piece_needs_are_those_its_floor_lies_behind() {
    Assert.Equal(Leaves.West, LeavesFor(Place.WestBack, Bloom, 0));
    Assert.Equal(Leaves.West, LeavesFor(Place.WestFront, Bloom, 3));
    Assert.Equal(Leaves.East, LeavesFor(Place.EastBack, Bloom, 0));
    Assert.Equal(Leaves.East, LeavesFor(Place.EastFront, Bloom, 3));
    Assert.Equal(Leaves.West, LeavesFor(Place.LongBack, Bar, 0));
    Assert.Equal(Leaves.Both, LeavesFor(Place.LongFront, LongBar, 0));
    Assert.Equal(Leaves.Both, LeavesFor(Place.Plate, Sheet, 0));
  }

  // Fails when the row is ignored (the hit at z 25 picks the back place).
  [Fact]
  public void Pick_under_cursor() {
    Assert.Equal((Place.WestFront, 0), Pick(Bloom, -6f, 25f, []));
    Assert.Equal((Place.EastBack, 0), Pick(Bloom, 20f, 12f, []));
    Assert.Equal((Place.LongFront, 0), Pick(Bar, 0f, 25f, []));
    Assert.Equal((Place.Plate, 0), Pick(Sheet, 0f, 25f, []));
    Assert.Equal(
      (Place.WestBack, 0),
      Pick(Bloom, -6f, 25f, Laid((Place.WestFront, Bloom)))
    );
    Assert.Null(
      Pick(Bar, 0f, 25f, Laid((Place.LongBack, Bar), (Place.LongFront, Bar)))
    );
    Assert.Null(Pick(Sheet, 0f, 25f, Laid((Place.WestBack, Bloom))));
  }

  // Fails when the long bar of the row always comes before a short piece: the bloom on the far stove is not reached.
  [Fact]
  public void Take_the_nearest_under_the_cursor() {
    Floor[] laid = Laid((Place.LongFront, Bar), (Place.EastFront, Bloom));

    Assert.Equal(Place.EastFront, TakeAt(20f, 22f, laid));
    Assert.Equal(Place.LongFront, TakeAt(-2f, 22f, laid));
    Assert.Equal(Place.EastFront, TakeAt(20f, 12f, laid));
    Assert.Null(TakeAt(-2f, 12f, laid));
    Assert.Equal(Place.Plate, TakeAt(20f, 25f, Laid((Place.Plate, Sheet))));
    Assert.Null(TakeAt(0f, 12f, []));
  }

  // Fails when a place reads the leaves of the other side: the east leaf then leaves a west piece at 1.
  [Fact]
  public void Lifted_leaf_halves_the_soak() {
    Assert.Equal(1f, SoakFactor(Leaves.West, false, true));
    Assert.Equal(1f, SoakFactor(Leaves.Both, false, false));
    Assert.Equal(
      IiexValues.HollowFireOpenDoorSoak,
      SoakFactor(Leaves.Both, false, true)
    );
    Assert.Equal(0.5f, SoakFactor(Leaves.Both, true, false));
    Assert.Equal(0.5f, SoakFactor(Leaves.East, false, true));
  }

  // Fails when coke's gain is dropped from the fire's temperature.
  [Fact]
  public void Fire_on_coke_800_and_1314() {
    Assert.Equal(800f, FireTempC(0f, false), 1);
    Assert.Equal(1314f, FireTempC(MaxBlast, false), 0);
  }

  // Fails when the burn loses its (1 + x) factor.
  [Fact]
  public void Coke_burns_by_blast() {
    Assert.Equal(0.5f, CokeBurnPerHour(0f, false), 3);
    Assert.Equal(0.5f * (1f + MaxBlast), CokeBurnPerHour(MaxBlast, false), 3);
  }

  // Fails when the tongues have a base of one at no blast.
  [Fact]
  public void Unblown_fire_shows_thin_smoke_only() {
    Assert.Equal(new Leak(1, 0), LeakCounts(0f));
    Assert.Equal(new Leak(3, 3), LeakCounts(MaxBlast));
    Assert.Equal(1, LeakCounts(0.01f).Tongues);
  }

  // Fails when the stroke's blast is not held at the vanilla ceiling.
  [Fact]
  public void Stroke_holds_at_the_ceiling_and_dies_away() {
    Assert.Equal(MaxBlast, Stroked(MaxBlast), 4);
    Assert.Equal(0.2f, Stroked(0f), 4);
    Assert.Equal(0f, Decayed(0.2f, 0.1), 4);
  }

  // Fails when the hit point is turned the wrong way back: a quarter turn puts the point on the wrong side.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void A_hit_point_turns_back_by_the_structure(int angle) {
    (double X, double Z) world = ExpandedLib.Helpers.ExOrientation.RotateXZ(
      20f / 16f - 0.5,
      10f / 16f - 0.5,
      angle
    );

    var (x, y, z) = ToPrincipalVoxels(world.X + 0.5, 1.5, world.Z + 0.5, angle);

    Assert.Equal(20f, x, 3);
    Assert.Equal(24f, y, 3);
    Assert.Equal(10f, z, 3);
  }

  // Fails when any one edge of the hollow moves: each face has a point just outside it that only that face refuses.
  [Fact]
  public void The_hollow_is_x_minus_12_to_28_y_20_to_27_z_8_to_32() {
    Assert.True(InHollow(-12f, 20f, 8f));
    Assert.True(InHollow(28f, 27f, 32f));
    Assert.False(InHollow(-12.1f, 22f, 20f));
    Assert.False(InHollow(28.1f, 22f, 20f));
    Assert.False(InHollow(0f, 19.9f, 20f));
    Assert.False(InHollow(0f, 27.1f, 20f));
    Assert.False(InHollow(0f, 22f, 7.9f));
    Assert.False(InHollow(0f, 22f, 32.1f));
  }
}
