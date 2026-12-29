using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The Foundry lines of a bill, read from the loaded patterns.</summary>
[Collection(IiexWorldCollection.Name)]
public class CastingBillTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string CanalPlate = "iiex:canalplate";
  private const string BushBlank = "iiex:bushblank-brass";

  private readonly TestWorld _world = shared.World;

  private sealed class Spy : IBillMelt {
    public readonly Dictionary<string, double> Asked = [];

    public BillMeltResult Melt(
      IWorldAccessor world,
      string moltenCode,
      double units,
      IReadOnlyList<double> pours
    ) {
      Asked[moltenCode] = units;
      return new BillMeltResult([], []);
    }
  }

  private (CollectibleObject Pattern, MoldSpec Spec)[] Specs() =>
    [
      .. _world
        .World.Collectibles.Where(c => CastingPatterns.IsPattern(c))
        .SelectMany(c => CastingWork.SpecsOf(c).Select(s => (c, s))),
    ];

  private MoldSpec FirstSpecOf(string output) =>
    Specs().First(p => p.Spec.Output.Code.ToString() == output).Spec;

  private BillEdge[] Edges() =>
    [.. new CastingBillSource().Edges(_world.World)];

  // Fails when an edge yields 1 a pour: 3 canal plates read 3 pours and no left-over where the
  // pattern's pieces make fewer pours and a surplus.
  [Fact]
  public void Canal_plates_are_poured_a_whole_pour_at_a_time() {
    MoldSpec spec = FirstSpecOf(CanalPlate);
    var spy = new Spy();
    _world.Log.Expect(EnumLogType.Warning, "BillSources melts");
    BillSources.RegisterMelt(CupolaBill.CastIron, spy);
    try {
      IReadOnlyList<BillLine> bill = Bill.Expand(_world.World, CanalPlate, 3);

      int pours = (int)System.Math.Ceiling(3d / spec.Pieces);
      BillLine pour = Assert.Single(
        bill,
        l => l.Kind == BillLineKind.Work && l.Code == CanalPlate
      );
      Assert.Equal(pours, pour.Count);
      Assert.Equal(BillDepartment.Foundry, pour.Department);
      Assert.Equal(pours * spec.Pieces, pour.Pieces);
      Assert.Equal(3, pour.Needed);
      Assert.DoesNotContain(
        bill,
        l => l.Kind != BillLineKind.Work && l.Code == CanalPlate
      );
      Assert.Equal(
        pours * (spec.Capacity + spec.Share),
        spy.Asked[CupolaBill.CastIron]
      );
    } finally {
      BillSources.RegisterMelt(CupolaBill.CastIron, CupolaBill.Shared);
    }
  }

  // Fails when the metal is read as cast iron for every casting: the brass bush blank then asks
  // for cast iron and takes no brass ingots.
  [Fact]
  public void A_brass_casting_asks_molten_brass_and_takes_ingots() {
    MoldSpec spec = FirstSpecOf(BushBlank);

    IReadOnlyList<BillLine> bill = Bill.Expand(_world.World, BushBlank, 1);

    Assert.Equal(
      System.Math.Ceiling((spec.Capacity + spec.Share) / 100d),
      Assert.Single(bill, l => l.Code == "game:ingot-brass").Count
    );
    Assert.DoesNotContain(bill, l => l.Code == "iiex:pig");
  }

  // Fails when a pattern lists several stations and the edge of its first is not the one a bill
  // uses: the edge reads the flask of the station listed last.
  [Fact]
  public void A_casting_with_several_stations_uses_the_first_one_listed() {
    (CollectibleObject pattern, MoldSpec first) = Specs()
      .GroupBy(p => p.Pattern)
      .First(g => g.Count() > 1)
      .First();
    string output = first.Output.Code.ToString();

    BillEdge edge = Edges().First(e => e.Output == output);

    Assert.Equal(first.Pieces, edge.Yield);
    Assert.Contains(
      edge.Inputs,
      i => i.Code == pattern.Code.ToString() && i.Use == BillUse.Kept
    );
    Assert.True(CastingWork.TryStation(first.Station, out var kind));
    Assert.True(
      WildcardUtil.Match(
        new AssetLocation(kind!.Block),
        new AssetLocation(edge.Station)
      ),
      $"{output} is poured in {edge.Station}"
    );
  }

  // Fails when a closed station takes no green sand or a cored one takes no core a piece.
  [Fact]
  public void A_closed_pour_takes_sand_and_a_cored_piece_takes_its_core() {
    var specs = Specs();
    var edges = Edges();
    Assert.Equal(specs.Length, edges.Length);
    var pairs = specs.Zip(edges, (p, e) => (p.Spec, Edge: e)).ToArray();

    var closed = pairs.Where(p => p.Spec.Mould == MouldKind.Closed).ToArray();
    var cored = pairs.Where(p => p.Spec.Core != null).ToArray();

    Assert.NotEmpty(closed);
    Assert.NotEmpty(cored);
    Assert.All(
      closed,
      p =>
        Assert.Equal(
          1,
          Assert.Single(p.Edge.Inputs, i => i.Code == "iiex:greensand").Quantity
        )
    );
    Assert.All(
      cored,
      p =>
        Assert.Equal(
          p.Spec.Pieces,
          Assert.Single(p.Edge.Inputs, i => i.Code == p.Spec.Core).Quantity
        )
    );
    Assert.All(
      pairs.Except(closed),
      p => Assert.DoesNotContain(p.Edge.Inputs, i => i.Code == "iiex:greensand")
    );
  }
}
