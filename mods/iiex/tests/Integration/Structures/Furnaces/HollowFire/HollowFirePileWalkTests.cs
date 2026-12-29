using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>A hollow fire filled item by item in the harness world, the way a player lays it: by the places' counts, a
/// work item alone, a mixed item refused.</summary>
public class HollowFirePileWalkTests {
  private static HollowFireBlockTests.Rig Open() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    return rig;
  }

  private static ItemStack Held(
    HollowFireBlockTests.Rig rig,
    string code,
    float tempC = 20f
  ) {
    Item item =
      rig.World.GetItem(new AssetLocation(code))
      ?? rig.World.RegisterItem(code, 1500f);
    var stack = new ItemStack(item);
    item.SetTemperature(rig.World.World, stack, tempC);
    return stack;
  }

  private static Refusal Lay(HollowFireBlockTests.Rig rig, ItemStack held) =>
    rig.Fire.TryLay(new DummySlot(held), 0f, 10f);

  private static int Total(HollowFireBlockTests.Rig rig) =>
    Enumerable.Range(0, Places).Sum(i => rig.Fire.LayersIn((Place)i).Count);

  // Fails when an ingot is not 7 by 3 by 2 or the gap is dropped: the short place takes other than two, or the third stays on it.
  [Fact]
  public void Short_place_fills_with_two_ingots() {
    var rig = Open();
    for (int i = 0; i < 2; i++)
      Assert.Equal(Refusal.None, Lay(rig, Held(rig, "game:ingot-iron")));

    Assert.Equal(2, rig.Fire.LayersIn(Place.WestBack).Count);
    Assert.Equal(Refusal.None, Lay(rig, Held(rig, "game:ingot-iron")));
    Assert.Equal(2, rig.Fire.LayersIn(Place.WestBack).Count);
    Assert.Equal(3, Total(rig));
  }

  // Fails when a top ingot comes out at the pile's heat: the last laid is given back at its own.
  [Fact]
  public void Ingot_comes_out_at_its_own_heat() {
    var rig = Open();
    foreach (float heat in new[] { 900f, 700f })
      Lay(rig, Held(rig, "game:ingot-iron", heat));

    Assert.Equal(Refusal.None, rig.Fire.TryTake(0f, 10f, out ItemStack? top));

    Assert.Equal(
      700f,
      top!.Collectible.GetTemperature(rig.World.World, top),
      0
    );
    Assert.Single(rig.Fire.LayersIn(Place.WestBack));
  }

  // Fails when a bloom is not 5 by 2 by 2: the short place takes other than eight.
  [Fact]
  public void Short_place_fills_with_four_stock_blooms() {
    var rig = Open();
    Item item = rig.World.RegisterItem("iiex:stock-bloom", 1500f);
    for (int i = 0; i < 4; i++) {
      var bloom = new ItemStack(item);
      WorkPiece.Fresh(Stock.Bloom).ToStack(bloom);
      Assert.Equal(Refusal.None, Lay(rig, bloom));
    }

    Assert.Equal(4, rig.Fire.LayersIn(Place.WestBack).Count);
    Assert.Equal(4, Total(rig));
  }

  // Fails when a work item shares a place: the second lies on the first's place.
  [Fact]
  public void Work_item_lies_alone() {
    var rig = Open();
    Assert.Equal(
      Refusal.None,
      Lay(
        rig,
        HollowFireFitTests.WorkItem("game:workitem-iron", 2, 4, 1, 2, 3, 6)
      )
    );
    Assert.Equal(
      Refusal.None,
      Lay(
        rig,
        HollowFireFitTests.WorkItem("game:workitem-iron", 2, 4, 1, 2, 3, 6)
      )
    );

    Assert.Single(rig.Fire.LayersIn(Place.WestBack));
    Assert.Equal(2, Total(rig));
  }

  // Fails when the equality check is dropped: a bloom lies on the ingots.
  [Fact]
  public void Mixed_item_is_refused() {
    var rig = Open();
    Assert.Equal(Refusal.None, Lay(rig, Held(rig, "game:ingot-iron")));
    Item item = rig.World.RegisterItem("iiex:stock-bloom", 1500f);
    var bloom = new ItemStack(item);
    WorkPiece.Fresh(Stock.Bloom).ToStack(bloom);

    Assert.Equal(Refusal.MixedPile, Lay(rig, bloom));
    Assert.Equal(Refusal.MixedPile, Lay(rig, Held(rig, "game:ingot-copper")));

    Assert.Single(rig.Fire.LayersIn(Place.WestBack));
    Assert.Equal(1, Total(rig));
  }

  // Fails when the plate place counts 4: vanilla's merge count, not the fit of 12.
  [Fact]
  public void Plate_place_fills_with_twelve_plates() {
    var rig = Open();
    for (int i = 0; i < 12; i++)
      Assert.Equal(Refusal.None, Lay(rig, Held(rig, "game:metalplate-iron")));

    Assert.Equal(12, rig.Fire.LayersIn(Place.Plate).Count);
    Assert.Equal(Refusal.Full, Lay(rig, Held(rig, "game:metalplate-iron")));
    Assert.Equal(12, Total(rig));
  }

  // Fails when the mouth takes a square the heading machine began (mutant: the RefusePartWorked branch dropped from
  // Mouth).
  [Fact]
  public void A_part_worked_square_is_not_laid_through_the_mouth() {
    var rig = Open();
    var square = new ItemStack(
      rig.World.RegisterItem("iiex:stock-smallsquare", 1500f)
    );
    WorkPiece.Fresh(Stock.SmallSquare).ToStack(square);
    square.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);
    BenchDies.Register(rig.World);

    Assert.True(
      HollowFireFireTests.Mouth(rig, square, HollowFireFireTests.WestBack)
    );

    Assert.Equal(0, Total(rig));
    Assert.Equal(1, rig.Player.ActiveSlot.Itemstack!.StackSize);
    Assert.Equal(["iiex-partworked-riveter"], HollowFireFireTests.Errors(rig));
  }

  // Fails when the fire offers room for a square the heading machine began (mutant: the PartWorkedBench condition
  // dropped from HasFreePlaceFor). The unmarked square is the control.
  [Fact]
  public void A_part_worked_square_has_no_place_in_the_fire() {
    var rig = Open();
    BenchDies.Register(rig.World);
    var square = new ItemStack(
      rig.World.RegisterItem("iiex:stock-smallsquare", 1500f)
    );
    WorkPiece.Fresh(Stock.SmallSquare).ToStack(square);
    Assert.True(rig.Fire.HasFreePlaceFor(square));

    square.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);

    Assert.False(rig.Fire.HasFreePlaceFor(square));
  }

  // Fails when the fire hands the piece back without its strokes (mutants: CarryStrokes dropped from Entered, or
  // from WorkPiece.Release).
  [Fact]
  public void A_part_worked_square_laid_in_the_fire_comes_back_marked() {
    var rig = Open();
    rig.World.RegisterItem("iiex:stock-smallsquare", 1500f).Attributes =
      new JsonObject(JToken.Parse("""{ "stockForm": "smallsquare" }"""));
    var square = new ItemStack(
      rig.World.RegisterItem("iiex:smallsquare", 1500f)
    );
    square.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);
    Assert.Equal(Refusal.None, Lay(rig, square));
    int place = Enumerable
      .Range(0, Places)
      .Single(i => rig.Fire.LayersIn((Place)i).Count > 0);
    Assert.Equal(
      2,
      rig.Fire.LayersIn((Place)place)[0]
        .Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );

    Assert.Equal(Refusal.None, rig.Fire.TryTake(0f, 10f, out ItemStack? taken));

    Assert.Equal("iiex:smallsquare", taken!.Collectible.Code.ToString());
    Assert.Equal(
      2,
      taken.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
  }

  // Fails when the lay takes the whole stack from the hand (mutant: from.TakeOut(from.StackSize) in TryLay).
  [Fact]
  public void Laying_a_stock_stack_takes_one_piece() {
    var rig = Open();
    var stack = new ItemStack(
      rig.World.RegisterItem("iiex:stock-smallsquare", 1500f),
      3
    );
    WorkPiece.Fresh(Stock.SmallSquare).ToStack(stack);
    var slot = new DummySlot(stack);

    Assert.Equal(Refusal.None, rig.Fire.TryLay(slot, 0f, 10f));

    Assert.Equal(2, slot.Itemstack.StackSize);
    Assert.Equal(1, Total(rig));
  }
}
