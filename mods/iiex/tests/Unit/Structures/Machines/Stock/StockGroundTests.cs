using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Storage;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ground layout of every stock item, rolled bar and the puddled ball, and the pile models drawn from the
/// bars' sizes. <c>IIEX_WRITE_PILES=1</c> rewrites the models.</summary>
public class StockGroundTests {
  private const string Domain = "iiex";

  private static readonly Dictionary<string, string?> Layouts = new() {
    ["stock-bloom"] = "Halves",
    ["stock-pile2"] = "Halves",
    ["stock-rodpile"] = "Halves",
    ["stock-bloompilerod"] = "Halves",
    ["stock-bloompile2"] = "Quadrants",
    ["stock-bloompile4"] = "Quadrants",
    ["stock-pile4"] = null,
    ["stock-merchantbar"] = null,
    ["stock-platebar"] = null,
    ["stock-squarebar"] = null,
    ["stock-smallsquare"] = null,
    ["merchantbar"] = "SingleCenter",
    ["platebar"] = "SingleCenter",
    ["squarebar"] = "SingleCenter",
    ["smallsquare"] = "SingleCenter",
    ["headingrod"] = "SingleCenter",
    ["merchantbarhalf"] = "Stacking",
    ["squarebarhalf"] = "Stacking",
    ["smallsquarehalf"] = "Messy12",
    ["nailplate"] = "Stacking",
    [WroughtBallItemDefinitions.Code] = "Quadrants",
  };

  private static IEnumerable<JObject> Items() =>
    StockItemDefinitions
      .Definitions(Domain)
      .Concat(RolledItemDefinitions.Definitions(Domain))
      .Concat(
        WroughtBallItemDefinitions
          .Definitions(Domain)
          .Where(d =>
            (string?)d.ToJson()["code"] == WroughtBallItemDefinitions.Code
          )
      )
      .Select(d => d.ToJson());

  private static JToken? Storable(JObject item) =>
    item["behaviors"]
      ?.FirstOrDefault(b => (string?)b["name"] == "GroundStorable")
      ?["properties"];

  // Fails when a stock item is added with no row here or an item loses its layout (mutants: the Lay call dropped from
  // Product; StockGround.Piece dropped from Stock).
  [Fact]
  public void Every_stock_item_has_its_ground_layout() {
    var found = Items()
      .ToDictionary(
        i => (string)i["code"]!,
        i => (string?)Storable(i)?["layout"]
      );

    Assert.Equal(
      Layouts.OrderBy(p => p.Key, StringComparer.Ordinal),
      found.OrderBy(p => p.Key, StringComparer.Ordinal)
    );
    foreach (JObject item in Items()) {
      var names = item["behaviors"]!.Select(b => (string)b["name"]!).ToList();
      if (((string)item["code"]!).StartsWith("stock-"))
        Assert.EndsWith("CollectibleBehaviorStockFits", names[0]);
    }
  }

  // Fails when a gauge the routes reach is too long or wide for the slot its form is classed by (mutant: SpecOf
  // classes a rolled form by its base length, which puts the bloom in quadrants).
  [Fact]
  public void Every_rolled_gauge_up_to_one_block_fits_its_slot() {
    int seen = 0;
    foreach (
      string file in Directory.GetFiles(
        Path.Combine(RepoPaths.Assets(Domain), "config", "processroutes")
      )
    ) {
      JObject route = JObject.Parse(File.ReadAllText(file));
      StockForm form = StockFormRegistry.Shared.All[(string)route["family"]!];
      string? layout = Layouts["stock-" + form.Name];
      foreach (
        var set in route["stages"]!.GroupBy(s => (string)s["acceptedBy"]![0]!)
      ) {
        float[] gauges =
        [
          form.BaseThickness,
          .. set.Select(s => (float)s["thickness"]!),
        ];
        foreach (
          float t in gauges.Concat(
            gauges.Zip(gauges.Skip(1), (a, b) => (a + b) / 2)
          )
        ) {
          var piece = new WorkPiece(form, t, 0f, set.Key);
          double a = Math.Max(piece.Length, piece.Width);
          if (a > ExStorage.OneBlock || layout == null)
            continue;
          seen++;
          double limit = layout == "Quadrants" ? 8 : 16;
          Assert.True(a <= limit + 1e-3, $"{form.Name} at {t} is {a} long");
          Assert.True(Math.Min(piece.Length, piece.Width) <= 8);
        }
      }
    }
    Assert.True(seen > 10);
  }

  // Fails when a piece the refusal sends to the rack is not in the rack's catalogue (mutant: one stock code dropped
  // from storagerack.json).
  [Fact]
  public void Every_piece_the_refusal_names_the_rack_for_is_taken_by_the_rack() {
    var racked = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets(Domain),
          "config",
          "bayoccupancy",
          "storagerack.json"
        )
      )
    )["items"]!
      .Select(i => (string)i["item"]!)
      .ToHashSet();

    var refused = Items()
      .Where(i =>
        i["behaviors"]!.Any(b =>
          ((string)b["name"]!).EndsWith("CollectibleBehaviorStockFits")
        )
      )
      .Select(i => $"{Domain}:{(string)i["code"]!}")
      .ToList();

    Assert.Equal(
      Layouts.Keys.Count(k => k.StartsWith("stock-")),
      refused.Count
    );
    Assert.All(refused, code => Assert.Contains(code, racked));
  }

  public static TheoryData<string, int> Piles() =>
    new()
    {
      { "merchantbarhalf", 8 },
      { "squarebarhalf", 16 },
      { "nailplate", 4 },
    };

  // Fails when a bar's pile stops short of its block (mutant: StockGround.Lay passes a spec with one layer fewer, or
  // the collision box of a whole item's height).
  [Theory]
  [MemberData(nameof(Piles))]
  public void A_bar_pile_fills_its_block(string code, int perLayer) {
    JObject item = Items().Single(i => (string?)i["code"] == code);
    JToken storable = Storable(item)!;
    (double length, double width, double height) = RolledItemDefinitions.Sizes[
      code
    ];
    StorageSpec spec = ExStorage.Classify(
      new StorageFacts(length, width, height, 1, (int)item["maxstacksize"]!)
    );
    Assert.Equal(StorageClass.Pile, spec.Class);
    Assert.Equal(spec.Capacity, (int)storable["stackingCapacity"]!);
    Assert.Equal(spec.Layers * perLayer, spec.Capacity);
    Assert.Equal(1.0 / perLayer, (double)storable["cbScaleYByLayer"]!, 6);
    Assert.Equal(
      1.0 / spec.Layers,
      (double)storable["collisionBox"]!["y2"]!,
      6
    );
    Assert.True((bool)storable["upSolid"]!);
    Assert.Equal(
      StockGround.PileFolder + code,
      (string?)storable["stackingModel"]
    );
  }
}
