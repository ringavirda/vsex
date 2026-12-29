using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's piles: a pile joined in the grid lies whole on its place and comes out as it went in;
/// pieces laid on one another never join into a pile in the fire.</summary>
public class HollowFirePileTests {
  private static HollowFireBlockTests.Rig Open() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    foreach (string pile in new[] { "pile4", "bloompile2", "bloompile4" })
      rig.World.RegisterItem($"iiex:stock-{pile}", 1500f);
    return rig;
  }

  private static ItemStack Piece(
    HollowFireBlockTests.Rig rig,
    string code,
    StockForm form,
    float tempC = 20f
  ) {
    Item item =
      rig.World.GetItem(new AssetLocation(code))
      ?? rig.World.RegisterItem(code, 1500f);
    var stack = new ItemStack(item);
    WorkPiece.Fresh(form).ToStack(stack);
    item.SetTemperature(rig.World.World, stack, tempC);
    return stack;
  }

  private static Refusal Lay(
    HollowFireBlockTests.Rig rig,
    ItemStack piece,
    float x = 0f
  ) => rig.Fire.TryLay(new DummySlot(piece), x, 10f);

  private static ItemStack Take(HollowFireBlockTests.Rig rig, float x = 0f) {
    Assert.Equal(Refusal.None, rig.Fire.TryTake(x, 10f, out ItemStack? taken));
    return taken!;
  }

  private static ItemStack Ball(HollowFireBlockTests.Rig rig, float tempC) {
    Item item =
      rig.World.GetItem(new AssetLocation("iiex:puddled-ironball"))
      ?? rig.World.RegisterItem("iiex:puddled-ironball", 1500f);
    var stack = new ItemStack(item);
    item.SetTemperature(rig.World.World, stack, tempC);
    return stack;
  }

  // Fails when a ball lies alone, stacks, or goes beside the fifth (mutants: the lump grid taken as 1 by 1; its
  // layers 2), or when the rows are not shared out evenly (mutant: the lump pitch dropped from SeatOf).
  [Fact]
  public void Four_balls_lie_two_by_two_on_each_stove() {
    var rig = Open();
    (Place Place, float X, float Z)[] stoves =
    [
      (Place.WestBack, 0f, 10f),
      (Place.WestFront, 0f, 25f),
      (Place.EastBack, 20f, 10f),
      (Place.EastFront, 20f, 25f),
    ];
    foreach (var stove in stoves) {
      for (int i = 0; i < 4; i++)
        Assert.Equal(
          Refusal.None,
          rig.Fire.TryLay(new DummySlot(Ball(rig, 20f)), stove.X, stove.Z)
        );
      Assert.Equal(4, rig.Fire.LayersIn(stove.Place).Count);
    }

    Assert.Equal(
      Refusal.Full,
      rig.Fire.TryLay(new DummySlot(Ball(rig, 20f)), 0f, 10f)
    );

    var heated = new Heated(5f, 3.5f, 3.25f, Lump: true);
    Seat[] seats =
    [
      .. Enumerable.Range(0, 4).Select(i => SeatOf(Kind.Short, heated, i)),
    ];
    Assert.All(seats, s => Assert.Equal(0, s.Layer));
    Assert.Equal(19f / 6f, seats[1].X, 3);
    Assert.Equal(-19f / 6f, seats[0].X, 3);
    Assert.Equal(-23f / 12f, seats[0].Z, 3);
    Assert.Equal(23f / 12f, seats[2].Z, 3);
    for (int a = 0; a < 4; a++)
      for (int b = a + 1; b < 4; b++)
        Assert.False(
          FloorOf(Place.WestBack, heated, a)
            .Overlaps(FloorOf(Place.WestBack, heated, b))
        );
  }

  // Fails when a ball loses its seat at a save (mutant: ToTreeAttributes' seats ignored on load), when the take gives
  // another than the last laid, or when another piece joins the balls (mutant: the sameness check).
  [Fact]
  public void A_ball_taken_back_and_saved_keeps_its_seat() {
    var rig = Open();
    foreach (float heat in new[] { 200f, 300f, 400f, 500f })
      Lay(rig, Ball(rig, heat));
    Assert.Equal(
      Refusal.MixedPile,
      Lay(rig, Piece(rig, "iiex:stock-b", Stock.Bloom))
    );
    var before =
      (List<HollowFireMesh.Laid>)ReflectionHelpers.Invoke(rig.Fire, "Laid")!;

    ItemStack taken = Take(rig);
    Assert.Equal(
      500f,
      taken.Collectible.GetTemperature(rig.World.World, taken),
      0
    );
    Assert.Equal(Refusal.None, Lay(rig, taken));
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);
    rig.Fire.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(
      before,
      (List<HollowFireMesh.Laid>)ReflectionHelpers.Invoke(rig.Fire, "Laid")!
    );

    // The same save with the second and fourth balls alone in it.
    var place = (ITreeAttribute)
      ((ITreeAttribute)tree["stock"]!)["p" + (int)Place.WestBack]!;
    place.SetItemstack("s0", place.GetItemstack("s1"));
    place.SetInt("c0", 1);
    place.SetItemstack("s1", place.GetItemstack("s3"));
    place.SetInt("c1", 3);
    place.SetInt("n", 2);
    rig.Fire.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(
      [before[1].Seat, before[3].Seat],
      (
        (List<HollowFireMesh.Laid>)ReflectionHelpers.Invoke(rig.Fire, "Laid")!
      ).Select(l => l.Seat)
    );
  }

  // Fails when four laid pieces come out joined again: the take gives a four-bar pile, not the top bar.
  [Fact]
  public void Four_bars_come_out_one_at_a_time() {
    var rig = Open();
    for (int i = 0; i < 4; i++)
      Assert.Equal(
        Refusal.None,
        Lay(rig, Piece(rig, "iiex:stock-a", Stock.MerchantBar))
      );

    ItemStack taken = Take(rig);

    Assert.Equal("iiex:stock-a", taken.Collectible.Code.ToString());
    Assert.Equal(3, rig.Fire.LayersIn(Place.LongBack).Count);
  }

  // Fails when the four-bar pile is read as a short piece: it goes to a stove place instead of a long one.
  [Fact]
  public void The_four_bar_pile_lies_on_a_long_place() {
    var rig = Open();
    Assert.Equal(
      Refusal.None,
      Lay(rig, Piece(rig, "iiex:stock-pile4", Stock.Pile4))
    );

    Assert.Single(rig.Fire.LayersIn(Place.LongBack));
    Assert.Equal("iiex:stock-pile4", Take(rig).Collectible.Code.ToString());
  }

  // Fails when the thickness limit for layers is dropped: a second four-bloom pile, 4 thick, shares the stove place.
  [Fact]
  public void Two_bloom_piles_share_a_stove_and_four_bloom_piles_lie_alone() {
    var rig = Open();
    for (int i = 0; i < 2; i++)
      Assert.Equal(
        Refusal.None,
        Lay(rig, Piece(rig, "iiex:stock-bloompile2", Stock.BloomPile2))
      );
    Assert.Equal(2, rig.Fire.LayersIn(Place.WestBack).Count);

    var other = Open();
    for (int i = 0; i < 2; i++)
      Assert.Equal(
        Refusal.None,
        Lay(other, Piece(other, "iiex:stock-bloompile4", Stock.BloomPile4))
      );
    Assert.Single(other.Fire.LayersIn(Place.WestBack));
  }

  // Fails when the thickness limit for layers is dropped: a second thick piece lies on the first.
  [Fact]
  public void Piece_over_three_lies_alone() {
    var thick = new StockForm("hollowfirethick", 4f, 5f, 4f, 10f, 0f);
    Stock.Register(thick);
    try {
      var rig = Open();
      Assert.Equal(Refusal.None, Lay(rig, Piece(rig, "iiex:stock-a", thick)));
      Assert.Equal(Refusal.None, Lay(rig, Piece(rig, "iiex:stock-a", thick)));
      Assert.Single(rig.Fire.LayersIn(Place.WestBack));
      Assert.Equal(
        2,
        Enumerable.Range(0, Places).Sum(i => rig.Fire.LayersIn((Place)i).Count)
      );
    } finally {
      Stock.Unregister(thick.Name);
    }
  }

  // Fails when the mouth limit of 7 is dropped: a piece too thick for the opening is laid.
  [Fact]
  public void Piece_over_seven_is_refused() {
    var thick = new StockForm("hollowfiretoothick", 4f, 7.5f, 4f, 10f, 0f);
    Stock.Register(thick);
    try {
      var rig = Open();
      Assert.Equal(
        Refusal.TooThick,
        Lay(rig, Piece(rig, "iiex:stock-a", thick))
      );
    } finally {
      Stock.Unregister(thick.Name);
    }
  }

  // Fails when the sameness check is gone: a bloom lies on a two-bloom pile.
  [Fact]
  public void Mixed_pieces_refused() {
    var rig = Open();
    Assert.Equal(
      Refusal.None,
      Lay(rig, Piece(rig, "iiex:stock-bloompile2", Stock.BloomPile2))
    );

    Assert.Equal(
      Refusal.MixedPile,
      Lay(rig, Piece(rig, "iiex:stock-b", Stock.Bloom))
    );
    Assert.Single(rig.Fire.LayersIn(Place.WestBack));
  }

  // Fails when the bottom piece comes first: the first piece laid is given back instead of the last, at its own heat.
  [Fact]
  public void Partial_place_gives_top_piece() {
    var rig = Open();
    foreach (float heat in new[] { 200f, 300f, 400f })
      Lay(rig, Piece(rig, "iiex:stock-a", Stock.Bloom, heat));

    ItemStack taken = Take(rig);

    Assert.Equal("iiex:stock-a", taken.Collectible.Code.ToString());
    Assert.Equal(
      400f,
      taken.Collectible.GetTemperature(rig.World.World, taken),
      0
    );
    Assert.Equal(2, rig.Fire.LayersIn(Place.WestBack).Count);
  }
}
