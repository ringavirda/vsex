using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A part ordered beside the furnace whose structure stands it, as the ledger reads the order.</summary>
[Collection(SharedIiex.Name)]
public class FurnaceStandingTests(SharedIiex shared) {
  private IWorldAccessor World => shared.World.World;

  private IReadOnlyList<BillLine> Order(
    params (string Code, int Count)[] heads
  ) =>
    BlastFurnaceBill.WithSmelt(
      Bill.Expand(World, [.. heads.Select(h => new BillHead(h.Code, h.Count))])
    );

  private Dictionary<string, double> Stores(
    params (string Code, int Count)[] heads
  ) =>
    Order(heads)
      .Where(l => l.Department == BillDepartment.Stores)
      .GroupBy(l => l.Code)
      .ToDictionary(g => g.Key, g => g.Sum(l => l.Count));

  private double Crafts(string code, params (string Code, int Count)[] heads) =>
    Order(heads)
      .Where(l => l.Kind == BillLineKind.Work && l.Code == code)
      .Sum(l => l.Count);

  // The top or part of each furnace beside the part whose structure stands it, the side the structure names and
  // another.
  public static IEnumerable<object[]> Pairs() =>
    new (string Hearth, string Top)[]
    {
      ("coldblasthearth-n", "coldblasttop-n"),
      ("coldblasthearth-n", "coldblasttop-e"),
      ("coldblasthearth-e", "coldblasttop-e"),
      ("cupolahearth-n", "cupolatop-n"),
      ("cupolahearth-n", "cupolatop-s"),
      ("cupolahearth-w", "cupolatop-w"),
      ("puddlinghearth-n", "puddlingroof-n"),
      ("puddlinghearth-n", "puddlingroof-e"),
      ("puddlinghearth-e", "puddlingroof-e"),
      ("puddlinghearth-n", "puddlingfirebox-n"),
      ("heatingcore-tier1-n", "heatinghearth-n"),
      ("heatingcore-tier1-n", "heatinghearth-e"),
      ("heatingcore-tier1-e", "heatinghearth-e"),
    }.Select(p =>
      new object[] { "iiex:furnace-" + p.Hearth, "iiex:furnace-" + p.Top }
    );

  // Fails when a head standing in another's structure is counted again: a placed block's cell not marked, the
  // standing not taken from the ordered count, a turned head not read as the block the structure names.
  [Theory]
  [MemberData(nameof(Pairs))]
  public void A_top_ordered_beside_its_hearth_is_counted_once(
    string hearth,
    string top
  ) {
    Dictionary<string, double> alone = Stores((hearth, 1));

    Assert.Equal(
      alone.OrderBy(p => p.Key),
      Stores((hearth, 1), (top, 1)).OrderBy(p => p.Key)
    );
  }

  // Fails when the structure's number is taken from the head's count or all of the ordered count is covered: the
  // top is made as often as the hearths stand it, then once for each more.
  [Theory]
  [InlineData(2, 1, 2)]
  [InlineData(2, 3, 3)]
  [InlineData(1, 0, 1)]
  public void Only_the_tops_the_hearths_do_not_stand_are_added(
    int hearths,
    int tops,
    int made
  ) {
    const string Hearth = "iiex:furnace-cupolahearth-n";
    const string Top = "iiex:furnace-cupolatop-n";

    Assert.Equal(made, Crafts(Top, (Hearth, hearths), (Top, tops)));
  }
}
