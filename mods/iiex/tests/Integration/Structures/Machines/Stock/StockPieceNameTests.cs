using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a piece of rolling stock is called in hand and what it leaves a deck as: the rolled bar name on
/// <see cref="ItemStockPiece.GetHeldItemName"/> and <see cref="WorkPiece.Release"/>.</summary>
public class StockPieceNameTests {
  private const string RolledKey = "iiex:item-rolledbar";

  private static ItemStack Stock(string form, WorkPiece? piece = null) {
    var item = new ItemStockPiece {
      Code = new AssetLocation("iiex:stock-" + form),
      ItemId = 1,
      Attributes = new JsonObject(
        JToken.Parse($$"""{ "stockForm": "{{form}}" }""")
      ),
    };
    var stack = new ItemStack(item);
    piece?.ToStack(stack);
    return stack;
  }

  // Fails when the family is not read: a piece the mill has rolled keeps its item's own name.
  [Fact]
  public void Rolled_once_reads_rolled_bar() {
    ItemStack rolled = Stock(
      "platebar",
      new WorkPiece(Tests.Stock.PlateBar, 1.75f, 1.5f, "flatwide")
    );

    Assert.Contains(RolledKey, rolled.GetName());
  }

  // Fails when the name is given to every stock stack: an unrolled piece keeps its item's name.
  [Fact]
  public void Bloom_keeps_its_name_unrolled() {
    ItemStack bloom = Stock("bloom", WorkPiece.Fresh(Tests.Stock.Bloom));

    Assert.DoesNotContain(RolledKey, bloom.GetName());
    Assert.Contains("item-stock-bloom", bloom.GetName());
  }

  // Fails when the way back is skipped: a bar the mill admitted and never rolled leaves as the stock item.
  [Fact]
  public void Unrolled_piece_leaves_as_its_item() {
    var world = new TestWorld();
    Item bar = world.RegisterItem("iiex:merchantbar");
    ItemStack admitted = Stock(
      "merchantbar",
      WorkPiece.Fresh(Tests.Stock.MerchantBar)
    );
    admitted.Collectible.SetTemperature(world.World, admitted, 900f);

    ItemStack left = WorkPiece.Release(world.World, admitted);

    Assert.Same(bar, left.Collectible);
    Assert.Equal(900f, left.Collectible.GetTemperature(world.World, left), 0);
  }

  // Fails when a square the mill or the shear admits or hands back loses its bench strokes (mutants: CarryStrokes
  // dropped from Admit, or from Release).
  [Fact]
  public void A_part_worked_square_keeps_its_strokes_in_and_out_of_a_deck() {
    var world = new TestWorld();
    Item square = world.RegisterItem("iiex:smallsquare");
    world.RegisterItem("iiex:stock-smallsquare").Attributes = new JsonObject(
      JToken.Parse("""{ "stockForm": "smallsquare" }""")
    );
    var held = new ItemStack(square);
    held.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);

    ItemStack admitted = WorkPiece.Admit(world.World, held)!;
    ItemStack left = WorkPiece.Release(world.World, admitted);

    Assert.Equal(
      "iiex:stock-smallsquare",
      admitted.Collectible.Code.ToString()
    );
    Assert.Equal(
      2,
      admitted.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
    Assert.Same(square, left.Collectible);
    Assert.Equal(
      2,
      left.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
  }

  // Fails when the family is not read: a rolled piece leaves as it is.
  [Fact]
  public void Rolled_piece_leaves_as_stock() {
    var world = new TestWorld();
    world.RegisterItem("iiex:merchantbar");
    ItemStack rolled = Stock(
      "merchantbar",
      new WorkPiece(Tests.Stock.MerchantBar, 1.75f, 1.5f, "flat")
    );

    Assert.Same(rolled, WorkPiece.Release(world.World, rolled));
  }

  // Fails when the crop count is not read: a piece with a crop taken out leaves as it is.
  [Fact]
  public void Cropped_piece_leaves_as_stock() {
    var world = new TestWorld();
    world.RegisterItem("iiex:merchantbar");
    ItemStack cropped = Stock(
      "merchantbar",
      WorkPiece.Fresh(Tests.Stock.MerchantBar).Crop(2)
    );

    Assert.Same(cropped, WorkPiece.Release(world.World, cropped));
  }

  // Fails when the bloom is given a way back: nothing enters as it.
  [Fact]
  public void Bloom_leaves_as_itself() {
    var world = new TestWorld();
    ItemStack bloom = Stock("bloom", WorkPiece.Fresh(Tests.Stock.Bloom));

    Assert.Same(bloom, WorkPiece.Release(world.World, bloom));
    Assert.Null(StockFormRegistry.Shared.LeavesAs("iiex:stock-bloom"));
  }

  [Fact]
  public void The_rod_is_the_way_back_of_the_two_bar_pile() =>
    Assert.Equal(
      "game:rod-iron",
      StockFormRegistry.Shared.LeavesAs("iiex:stock-pile2")
    );
}
