using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using IronIndustryExpanded.Patches;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>How many equal pieces lie on the forge's floor, and where: the fit rule over every row of the forge pile
/// table, and the item codes that pile, lie alone or are refused.</summary>
public class ForgePileTests {
  private static ItemStack Item(string code) =>
    new(new Item { Code = new AssetLocation(code), ItemId = 1 });

  private static ItemStack Stock(string form) =>
    new(
      new ItemStockPiece {
        Code = new AssetLocation("iiex:stock-" + form),
        ItemId = 1,
        Attributes = new JsonObject(
          JToken.Parse($$"""{ "stockForm": "{{form}}" }""")
        ),
      }
    );

  // Fails when the grid, the layers, the volume cap or the units check is dropped or changed: each row of the spec's
  // forge table is computed from its drawn size.
  [Theory]
  [InlineData(5, 2, 2, 50, 8)]
  [InlineData(6.667, 2, 1.5, 50, 8)]
  [InlineData(10, 2, 1, 50, 8)]
  [InlineData(13.333, 2, 0.75, 50, 0)]
  [InlineData(20, 2, 0.5, 50, 0)]
  [InlineData(6.06, 2.2, 1.5, 50, 8)]
  [InlineData(7.94, 2.52, 1, 50, 8)]
  [InlineData(9.6, 2.77, 0.75, 50, 8)]
  [InlineData(12.6, 3.175, 0.5, 50, 0)]
  [InlineData(20, 4, 0.25, 50, 0)]
  [InlineData(5, 2, 0.5, 12.5, 33)]
  [InlineData(10, 2, 0.5, 25, 16)]
  [InlineData(20, 2, 0.5, 50, 0)]
  [InlineData(5, 2, 2, 50, 8)]
  [InlineData(8.889, 1.5, 1.5, 50, 8)]
  [InlineData(10, 2, 2, 100, 4)]
  [InlineData(17.8, 1.5, 1.5, 100, 0)]
  [InlineData(20, 2, 2, 200, 0)]
  [InlineData(20, 1, 1, 50, 0)]
  [InlineData(20, 0.5, 0.5, 12.5, 0)]
  [InlineData(10, 2, 2, 0, 4)]
  [InlineData(7, 5, 5, 100, 2)]
  public void Fit_follows_the_forge_pile_table(
    double length,
    double width,
    double thickness,
    double units,
    int expected
  ) =>
    Assert.Equal(
      expected,
      ForgePile.Fit((float)length, (float)width, (float)thickness, units)
    );

  // Fails when the units check is dropped: a 7 x 5 x 5 piece's volume cap of 1 stands against 400 / 100 = 4 and the
  // pile falls from 2 to 1.
  [Fact]
  public void The_units_check_lifts_a_volume_cap_that_is_more_than_one_piece_short() {
    Assert.Equal(1, ForgePile.Fit(7f, 5f, 5f));
    Assert.Equal(2, ForgePile.Fit(7f, 5f, 5f, 100.0));
  }

  // Fails when the units check lifts a cap that is only one piece off: piece5's 33 would fall to 32.
  [Fact]
  public void The_units_check_leaves_a_cap_one_piece_off() =>
    Assert.Equal(33, ForgePile.Fit(5f, 2f, 0.5f, 12.5));

  // Fails when an item's code maps to another pile: each code of the table is read through its stack (mutant: a units
  // of 100.0 on the game:ironbloom size lifts its pile to 2).
  [Theory]
  [InlineData("game:ingot-iron", 4)]
  [InlineData("game:metalplate-iron", 4)]
  [InlineData("game:workitem-iron", 1)]
  [InlineData("iiex:shingleworkitem-iron", 1)]
  [InlineData("iiex:anvilface-iron", 1)]
  [InlineData("iiex:puddled-ironball", 4)]
  [InlineData("game:rod-iron", 4)]
  [InlineData("game:ironbloom", 1)]
  [InlineData("iiex:merchantbar", 0)]
  [InlineData("iiex:platebar", 0)]
  [InlineData("iiex:squarebar", 0)]
  [InlineData("iiex:smallsquare", 0)]
  [InlineData("game:ingot-cast", 4)]
  [InlineData("game:stick", 0)]
  public void An_item_piles_as_its_row(string code, int expected) =>
    Assert.Equal(expected, ForgePile.For(Item(code)));

  // Fails when stock reads its pile from the wrong form or gauge.
  [Theory]
  [InlineData("bloom", 8)]
  [InlineData("pile2", 4)]
  [InlineData("pile4", 0)]
  [InlineData("merchantbar", 0)]
  public void Stock_piles_as_its_form(string form, int expected) =>
    Assert.Equal(expected, ForgePile.For(Stock(form)));

  // Fails when a null stack or a stack with no collectible is given a pile.
  [Fact]
  public void Nothing_piles() {
    Assert.Equal(0, ForgePile.For(null));
    Assert.Equal(0, ForgePile.For(new ItemStack()));
  }

  // Fails when the grid is not centred: the first and last cell of a row mirror about the floor's centre.
  [Fact]
  public void The_grid_is_centred_on_the_floor() {
    var size = new ForgePile.Size(5f, 2f, 2f, 50.0);

    (float x0, _, float z0) = ForgePile.Offset(0, size);
    (float x1, _, float z1) = ForgePile.Offset(1, size);

    Assert.Equal(-2.5f, x0);
    Assert.Equal(2.5f, x1);
    Assert.Equal(-4f, z0);
    Assert.Equal(z0, z1);
  }

  // Fails when a layer is raised by anything but the piece's thickness, or starts before the grid is full.
  [Fact]
  public void A_layer_is_raised_by_the_thickness() {
    var size = new ForgePile.Size(5f, 2f, 2f, 50.0);

    (float x, float y, float z) = ForgePile.Offset(10, size);

    Assert.Equal(2f, y);
    Assert.Equal(ForgePile.Offset(0, size).X, x);
    Assert.Equal(ForgePile.Offset(0, size).Z, z);
    Assert.Equal(0f, ForgePile.Offset(9, size).Y);
  }
}
