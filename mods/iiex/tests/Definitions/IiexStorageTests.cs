using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Storage;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ground storage of every item variant: the measured table, the law over the goldens, the rule's
/// outcomes and the pile models. <c>IIEX_WRITE_PILES=1</c> rewrites the models.</summary>
public class IiexStorageTests {
  private const string RolledIron = "game:block/metal/sheet-plain/iron5";

  private static readonly Assembly Mod = typeof(IiexStorageRule).Assembly;

  private static readonly IReadOnlyList<ExItemDef> Defs =
  [
    .. DefinitionGoldens.Collect("iiex", Mod).OfType<ExItemDef>(),
  ];

  private static IEnumerable<JObject> Items => Defs.Select(d => d.ToJson());

  private static JObject Item(string code) =>
    Defs.Single(d => d.Code == code).ToJson();

  // The GroundStorable properties of an item whose variants all lay alike, or those of the variants matching
  // wildcard.
  private static JObject Storable(JObject item, string? wildcard = null) {
    JToken? list =
      wildcard == null ? item["behaviors"] : item["behaviorsByType"]?[wildcard];
    return (JObject)
      list!.Single(b => (string?)b["name"] == "GroundStorable")["properties"]!;
  }

  private static string PileDir =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes", "block", "pile");

  // Fails when a shape changes and the table does not (mutant: a row of the table edited).
  [Fact]
  public void The_storage_table_matches_the_shapes() {
    var (ok, message) = StorageEmitter.CheckOrWrite(
      "iiex",
      Items,
      "IiexStorage",
      "IronIndustryExpanded",
      "mods/iiex/src/Generated/IiexStorage.g.cs"
    );

    Assert.True(ok, message);
  }

  // Fails when a variant is neither stored nor exempt (mutant: IiexStorageRule.Decorate returns before Store).
  [Fact]
  public void Every_item_variant_is_stored_or_exempt() {
    BlockLaws.Law law = StorageLaw.Run(Items, "iiex");

    Assert.Empty(law.Findings);
    Assert.True(law.Cases > 400);
  }

  // Fails when a work item is classed by its size (mutant: FactsOf leaves Unplaceable null for a work item).
  [Fact]
  public void A_work_item_is_exempt_with_its_reason() {
    JObject item = Item("pigworkitem");

    Assert.Equal(
      IiexStorageRule.WorkItemReason,
      (string?)item["attributes"]![ExStorage.ExemptKey]
    );
    Assert.Null(item["behaviors"]);
  }

  // Fails when the diagram lies on the ground or leaves the rack (mutants: the exemption dropped from
  // DiagramItemDefinitions.Itemtype; ExStorage.ScrollRack dropped from it).
  [Fact]
  public void The_diagram_is_exempt_on_the_ground_and_rolls_on_the_rack() {
    JObject item = Item("diagram");

    Assert.Equal(
      "scroll rack",
      (string?)item["attributes"]![ExStorage.ExemptKey]
    );
    Assert.True((bool)item["attributes"]!["scrollrackable"]!);
    Assert.NotNull(item["attributes"]!["onscrollrackTransform"]);
    Assert.Contains(
      item["behaviors"]!,
      b => (string?)b["name"] == "exlib.ExRolledSheet"
    );
    Assert.DoesNotContain(
      item["behaviors"]!,
      b => (string?)b["name"] == "GroundStorable"
    );
  }

  // Fails when a stock piece longer than a block is laid by its measured shape (mutant: StockGround.Piece drops the
  // exemption of a spec with no layout).
  [Theory]
  [InlineData("stock-pile4")]
  [InlineData("stock-merchantbar")]
  [InlineData("stock-platebar")]
  public void A_stock_piece_over_one_block_is_left_to_the_rack(string code) {
    JObject item = Item(code);

    Assert.Equal(
      ExStorage.RackReason,
      (string?)item["attributes"]![ExStorage.ExemptKey]
    );
    Assert.DoesNotContain(
      item["behaviors"]!,
      b => (string?)b["name"] == "GroundStorable"
    );
  }

  // Fails when a machine tool is laid by its size (mutant: FactsOf passes UnderTools false).
  [Fact]
  public void A_tool_leans_on_a_wall() {
    Assert.Equal(
      "WallHalves",
      (string?)Storable(Item("machinecutter"))["layout"]
    );
  }

  // Fails when a pile stops short of its block's top (mutant: ExStorage.Classify's UpSolid dropped, or a pig's
  // capacity cut to 64).
  [Fact]
  public void A_full_pile_of_pigs_fills_its_block_and_carries_the_next() {
    JObject props = Storable(Item("pig"));

    Assert.Equal(128, (int)props["stackingCapacity"]!);
    Assert.True((bool)props["upSolid"]!);
    Assert.Equal(0.0625, (double)props["collisionBox"]!["y2"]!, 6);
    JObject model = JObject.Parse(
      File.ReadAllText(Path.Combine(PileDir, "pig.json"))
    );
    Assert.Equal(128, model["elements"]!.Count());
    Assert.Equal(16, model["elements"]!.Max(e => (double)e["to"]![1]!), 3);
  }

  // Fails when a variant group's piles share one model (mutant: Props names PileModel of the item's code, not the
  // variant's path).
  [Fact]
  public void Each_variant_of_a_pile_names_its_own_model() {
    JObject item = Item("anvilface");

    Assert.Equal(
      "iiex:block/pile/anvilface-iron",
      (string?)Storable(item, "*-iron")["stackingModel"]
    );
    Assert.Equal(
      "iiex:block/pile/anvilface-steel",
      (string?)Storable(item, "*-steel")["stackingModel"]
    );
  }

  // Rests: a third of the underside bears on the layer below and the middle lies within that bearing.
  // Fails when a layer is turned across pieces too short (mutant: a layer of turnedrod-iron.json turned).
  [Fact]
  public void Every_piece_of_a_pile_rests_on_the_layer_below() {
    var hanging = new List<string>();
    foreach (string file in Directory.GetFiles(PileDir)) {
      var layers = JObject.Parse(File.ReadAllText(file))["elements"]!
        .Select(e =>
          (
            Name: (string)e["name"]!,
            From: e["from"]!.Select(v => (double)v).ToArray(),
            To: e["to"]!.Select(v => (double)v).ToArray()
          )
        )
        .GroupBy(e => e.From[1])
        .OrderBy(g => g.Key)
        .ToList();
      for (int i = 1; i < layers.Count; i++)
        foreach (var (name, from, to) in layers[i]) {
          var bearing = layers[i - 1]
            .Select(b =>
              (
                X1: Math.Max(from[0], b.From[0]),
                Z1: Math.Max(from[2], b.From[2]),
                X2: Math.Min(to[0], b.To[0]),
                Z2: Math.Min(to[2], b.To[2])
              )
            )
            .Where(r => r.X2 > r.X1 && r.Z2 > r.Z1)
            .ToList();
          double share =
            bearing.Sum(r => (r.X2 - r.X1) * (r.Z2 - r.Z1))
            / ((to[0] - from[0]) * (to[2] - from[2]));
          double x = (from[0] + to[0]) / 2;
          double z = (from[2] + to[2]) / 2;
          if (
            share < 1.0 / 3
            || x < bearing.Min(r => r.X1)
            || x > bearing.Max(r => r.X2)
            || z < bearing.Min(r => r.Z1)
            || z > bearing.Max(r => r.Z2)
          )
            hanging.Add($"{Path.GetFileName(file)} {name}");
        }
    }

    Assert.Empty(hanging);
  }

  // The facts a pile model is drawn from, by model name.
  private static Dictionary<
    string,
    (StorageFacts Facts, string Texture)
  > Piles() {
    var piles = new Dictionary<string, (StorageFacts, string)>();
    foreach (ExItemDef def in Defs) {
      JObject json = def.ToJson();
      var models = json.SelectTokens("$..stackingModel")
        .Select(t => (string)t!)
        .Where(m => m.StartsWith(StockGround.PileFolder))
        .Select(m => m[StockGround.PileFolder.Length..])
        .ToHashSet();
      foreach (var (path, facts) in IiexStorageRule.FactsOf(def))
        if (models.Contains(path))
          piles[path] = RolledItemDefinitions.Sizes.TryGetValue(
            path,
            out var size
          )
            ? (
              new StorageFacts(
                size.Length,
                size.Width,
                size.Height,
                1,
                facts.MaxStack
              ),
              RolledIron
            )
            : (facts, IiexStorageRule.PileTextureOf(path));
    }
    return piles;
  }

  // Fails when a model differs from the one its item draws (mutant: the castiron texture changed) or a model no
  // item names is left (mutant: a stray file in the pile folder).
  [Fact]
  public void The_pile_models_are_drawn_from_the_items() {
    var piles = Piles();
    bool write = Environment.GetEnvironmentVariable("IIEX_WRITE_PILES") == "1";
    foreach (var (name, (facts, texture)) in piles) {
      JObject model = ExStorage.PileModel(
        facts,
        StockGround.PileTexture,
        texture
      );
      string path = Path.Combine(PileDir, name + ".json");
      if (write)
        File.WriteAllText(path, model.ToString().Replace("\r\n", "\n") + "\n");
      Assert.True(
        JToken.DeepEquals(
          JObject.Parse(File.ReadAllText(path)),
          JObject.Parse(model.ToString())
        ),
        path
      );
    }
    string[] stray =
    [
      .. Directory
        .GetFiles(PileDir)
        .Where(f => !piles.ContainsKey(Path.GetFileNameWithoutExtension(f))),
    ];
    if (write)
      foreach (string file in stray)
        File.Delete(file);
    else
      Assert.Empty(stray);
    Assert.True(piles.Count > 15);
  }
}
