using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola's and the crucible's lines of a bill.</summary>
[Collection(IiexWorldCollection.Name)]
public class CupolaBillTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private BillMeltResult Melt(
    string molten,
    double units,
    params double[] pours
  ) =>
    CupolaBill.Shared.Melt(
      _world.World,
      molten,
      units,
      pours.Length > 0 ? pours : [units]
    );

  private static double[] Figures(BillMeltResult melt, string key) =>
    [.. melt.Lines.SelectMany(l => l.Notes!).Single(n => n.Key == key).Figures];

  // Fails when the metal charged is the metal cast: 1000 u then charge 1000, not 1042.
  [Fact]
  public void A_thousand_units_cast_charge_1042_in_2_boxes_and_14_pigs() {
    BillMeltResult melt = Melt(CupolaBill.CastIron, 1000);

    Assert.Equal([1042d, 2d, 14d], Figures(melt, "iiex:bill-metal"));
    Assert.Equal(
      14,
      Assert.Single(melt.Stores, i => i.Code == "iiex:pig").Quantity
    );
    Assert.Equal(
      ItemChargingBox.ItemMeasure,
      Assert.Single(melt.Stores, i => i.Code == "game:coke").Quantity
    );
    Assert.Equal(1d, Figures(melt, "iiex:bill-coke")[1]);
  }

  // Fails when the coke boxes ignore the bed's call: 50 000 u burn 8.9 items, which 1 box holds
  // alone but the bed's 4 items over it do not.
  [Fact]
  public void A_long_burn_brings_a_box_more_when_it_would_take_the_bed_under_its_call() {
    BillMeltResult melt = Melt(CupolaBill.CastIron, 50000);

    Assert.Equal(2d, Figures(melt, "iiex:bill-coke")[1]);
  }

  // Fails when the pool is not read from the hearth's bands: 5 121 u in one pour flag the ladle and 5 120 u do not, or the flag follows
  // the sum: two pours of 3 000 u beside each other pass the pool together and each alone does not.
  [Fact]
  public void A_pour_over_the_hearth_pool_is_flagged_for_the_ladle() {
    Assert.Equal(8670, CupolaBill.HearthPoolUnits);

    BillMeltResult over = Melt(CupolaBill.CastIron, 8671);
    BillMeltResult within = Melt(CupolaBill.CastIron, 8670);

    Assert.Contains(
      over.Lines.SelectMany(l => l.Notes!),
      n => n.Key == "iiex:bill-overpool"
    );
    Assert.DoesNotContain(
      within.Lines.SelectMany(l => l.Notes!),
      n => n.Key == "iiex:bill-overpool"
    );
    Assert.DoesNotContain(
      Melt(CupolaBill.CastIron, 6000, 3000, 3000)
        .Lines.SelectMany(l => l.Notes!),
      n => n.Key == "iiex:bill-overpool"
    );
  }

  // Fails when the coke a unit is read off another figure than the furnace's own: 0.000171 items a
  // charged unit, the figure the cupola scenario holds the furnace to.
  [Fact]
  public void The_cupola_burns_0_000171_coke_items_a_unit() {
    Assert.Equal(0.000171, CupolaBill.CokeItemsPerUnit(), 6);
  }

  // Fails when another metal is melted in the cupola: the crucible reads its units in ingots of
  // 100 u rounded up and charges no pigs or coke.
  [Fact]
  public void Another_metal_is_melted_in_a_crucible_and_takes_its_ingots() {
    BillMeltResult melt = Melt(CupolaBill.MoltenPrefix + "brass", 250);

    BillInput ingots = Assert.Single(melt.Stores);
    Assert.Equal(("game:ingot-brass", 3d), (ingots.Code, ingots.Quantity));
    Assert.Equal([250d], Figures(melt, "iiex:bill-crucible"));
  }
}
