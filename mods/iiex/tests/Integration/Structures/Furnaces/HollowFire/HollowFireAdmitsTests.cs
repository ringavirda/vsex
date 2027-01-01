using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>What the hollow fire admits of the rolled products and of every forgable item the mod defines.</summary>
[Collection(IiexWorldCollection.Name)]
public class HollowFireAdmitsTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private const string CastReason =
    "cast iron stock is rolled and is not smithed, so the fire has no box for it";

  // Forgable items the fire leaves out, each with the reason.
  private static readonly Dictionary<string, string> LeftOut = new() {
    ["iiex:shingleworkitem-iron"] =
      "a bare work item has no voxels to box; a shingled one is boxed by its voxels",
    ["iiex:caststock-billet"] = CastReason,
    ["iiex:caststock-bloom"] = CastReason,
    ["iiex:caststock-slab"] = CastReason,
  };

  // Fails when a rolled product is not boxed at its size from RolledItemDefinitions.Sizes (mutant: delete the
  // Sizes lookup in Classify, then the halves are refused as not stock).
  [Theory]
  [InlineData("nailplate")]
  [InlineData("merchantbarhalf")]
  [InlineData("squarebarhalf")]
  [InlineData("smallsquare")]
  [InlineData("smallsquarehalf")]
  [InlineData("headingrod")]
  public void A_rolled_product_is_admitted_at_its_size(string code) {
    var stack = new ItemStack(
      _world.World.GetItem(new AssetLocation($"iiex:{code}"))!
    );

    Refusal refusal = Classify(stack, out Heated heated);

    (double length, double width, double height) = RolledItemDefinitions.Sizes[
      code
    ];
    Assert.Equal(Refusal.None, refusal);
    Assert.Equal(
      ((float)length, (float)width, (float)height),
      (heated.Length, heated.Width, heated.Thickness)
    );
  }

  // Fails when a forgable item of the mod is neither admitted by the fire nor named as left out (mutant: delete the
  // Sizes lookup in Classify).
  [Fact]
  public void Every_forgable_item_is_admitted_or_left_out_by_name() {
    var refused = new List<string>();
    foreach (
      Item item in _world.World.Items.Where(i => i?.Code?.Domain == "iiex")
    ) {
      if (item.Attributes?["forgable"].AsBool(false) != true)
        continue;
      string code = item.Code.ToString();
      ItemStack stack = new(item);
      if (
        StockFormRegistry.Shared.EntersAs(code) is { } entersAs
        && _world.World.GetItem(new AssetLocation(entersAs)) is { } stock
      )
        stack = new ItemStack(stock);
      Refusal refusal = Classify(stack, out _);
      if (refusal != Refusal.None && !LeftOut.ContainsKey(code))
        refused.Add($"{code}: {refusal}");
    }

    Assert.Empty(refused);
  }
}
