using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The stock forms iiex ships, read from the shared registry.</summary>
public class StockFormRegistryTests {
  // Job outputs that are live items but not rolled products, so UnitsOf has no row for them.
  private static readonly HashSet<string> LiveJobOutputs =
  [
    IronIndustryExpanded.Items.Fasteners.FastenerItemDefinitions.ShaftKeyCode,
  ];

  [Fact]
  public void The_forms_we_ship_are_registered_rather_than_hard_coded() {
    Assert.Contains("bloom", StockFormRegistry.Shared.All.Keys);
    Assert.Contains("merchantbar", StockFormRegistry.Shared.All.Keys);
    Assert.Contains("pile4", StockFormRegistry.Shared.All.Keys);
  }

  [Fact]
  public void The_tree_registers_only_its_forms() {
    Assert.Equal(
      [
        "bloom",
        "bloompile2",
        "bloompile4",
        "bloompilerod",
        "merchantbar",
        "pile2",
        "pile4",
        "platebar",
        "rodpile",
        "smallsquare",
        "squarebar",
      ],
      IiexStockForms.Shipped.Forms.Select(f => f.Name).Order().ToArray()
    );
  }

  [Fact]
  public void Every_stock_item_selects_an_element_its_shape_has() {
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");

    var missing = new List<string>();
    foreach (
      StockForm form in StockFormRegistry.Shared.All.Values.Where(f =>
        StockItemDefinitions.UnitsOf(f.Name) > 0
      )
    ) {
      string file = Path.Combine(
        shapes,
        (form.Shape ?? "").Replace("iiex:", "") + ".json"
      );
      if (!File.Exists(file)) {
        missing.Add($"{form.Name}: no shape file {form.Shape}");
        continue;
      }
      IEnumerable<string> names = JObject
        .Parse(File.ReadAllText(file))
        .SelectTokens("$.elements[*].name")
        .Select(t => (string)t!);
      if (!names.Contains(form.BaseElement))
        missing.Add(
          $"{form.Name}: {form.Shape} has no element {form.BaseElement}"
        );
    }

    Assert.Empty(missing);
  }

  [Fact]
  public void No_shipped_route_or_job_names_a_retired_form() {
    string config = Path.Combine(RepoPaths.Assets("iiex"), "config");

    string[] files =
    [
      .. Directory.GetFiles(Path.Combine(config, "processroutes"), "*.json"),
      .. Directory.GetFiles(Path.Combine(config, "jobs", "shear"), "*.json"),
    ];
    Assert.NotEmpty(files);

    var named = new List<string>();
    foreach (string file in files)
      foreach (
        JToken token in JToken.Parse(File.ReadAllText(file)).SelectTokens("$..*")
      ) {
        if (token is not JValue { Value: string text })
          continue;
        bool family =
          file.Contains("processroutes")
          && token.Parent is JProperty { Name: "family" };
        bool stock =
          text.StartsWith("iiex:stock-")
          && !StockFormRegistry.Shared.All.ContainsKey(
            text["iiex:stock-".Length..]
          );
        bool product =
          text.StartsWith("iiex:")
          && !text.Contains('/')
          && !text.StartsWith("iiex:stock-")
          && !LiveJobOutputs.Contains(text["iiex:".Length..])
          && RolledItemDefinitions.UnitsOf(text["iiex:".Length..]) == 0
          && token.Parent is JProperty { Name: "code" or "input" or "output" };
        if (
          (family && !StockFormRegistry.Shared.All.ContainsKey(text))
          || stock
          || product
        )
          named.Add($"{Path.GetFileName(file)}: {text}");
      }

    Assert.Empty(named);
  }

  [Fact]
  public void The_bloom_keeps_its_width_on_the_flat_set_narrows_on_the_grooved_and_spreads_a_third_on_the_wide_one() {
    StockForm bloom = Stock.Bloom;

    Assert.Equal(0f, bloom.ExponentOn("flat"));
    Assert.Equal(-1f, bloom.ExponentOn("grooved"));
    Assert.Equal(1f / 3f, bloom.ExponentOn("flatwide"));
  }

  [Fact]
  public void The_mill_admits_a_vanilla_rod_and_it_enters_as_our_stock() {
    // The re-rollable rod stays vanilla's; the mill converts it, not mints a second.
    Assert.Equal(
      "iiex:stock-pile2",
      StockFormRegistry.Shared.EntersAs("game:rod-iron")
    );
    Assert.True(StockFormRegistry.Shared.TryGet("pile2", out StockForm? pile));
    Assert.True(pile!.IsPile);
  }

  // Fails when the rod pile is registered as the rod's feedstock: an unrolled one would leave the deck as a rod.
  [Fact]
  public void The_rod_pile_is_nobodys_feedstock() {
    Assert.Null(StockFormRegistry.Shared.LeavesAs("iiex:stock-rodpile"));
    Assert.Null(StockFormRegistry.Shared.EntersAs("iiex:stock-rodpile"));
  }

  [Fact]
  public void Stock_is_never_feedstock_for_itself() {
    // Admission is only for pieces that are not yet work pieces.
    foreach (string entersAs in StockFormRegistry.Shared.Feedstock.Values)
      Assert.Null(StockFormRegistry.Shared.EntersAs(entersAs));
  }

  // Fails when a stock item goes back to one to a stack (mutant: the form's MaxStackSize written as 1).
  [Fact]
  public void Every_stock_item_stacks_by_the_metal_rule() {
    foreach (ExItemDef def in StockItemDefinitions.Definitions("iiex")) {
      JToken json = def.ToJson();
      string form = ((string)json["code"]!)["stock-".Length..];
      int expected = StackRule.Of(64, 100, StockItemDefinitions.UnitsOf(form));

      Assert.True(expected > 1, form);
      Assert.Equal(expected, (int)json["maxstacksize"]!);
    }
  }

  // Fails when a gauge no longer parts two stacks (mutant: WorkPiece.ToStack skips the thickness) or heat does.
  [Fact]
  public void Stock_of_another_gauge_stays_apart_and_heat_alone_does_not_part_it() {
    var world = new TestWorld();
    Item item = world.RegisterItem("iiex:stock-pile2", 1500f);
    ItemStack Piece(float thickness, float heat) {
      var stack = new ItemStack(item);
      new WorkPiece(Stock.Pile2, thickness, 0f, "grooved").ToStack(stack);
      item.SetTemperature(world.World, stack, heat);
      return stack;
    }

    Assert.True(
      Piece(1f, 900f)
        .Equals(
          world.World,
          Piece(1f, 300f),
          GlobalConstants.IgnoredStackAttributes
        )
    );
    Assert.False(
      Piece(1f, 900f)
        .Equals(
          world.World,
          Piece(0.8f, 900f),
          GlobalConstants.IgnoredStackAttributes
        )
    );
  }

  // Fails when a piece in progress stacks with a fresh one (mutant: WorkPiece.ToStack skips the CroppedKey write, or
  // the WeldedKey write).
  [Fact]
  public void Stock_apart_in_progress_stays_apart() {
    var world = new TestWorld();
    Item item = world.RegisterItem("iiex:stock-pile2", 1500f);
    ItemStack Piece(WorkPiece piece) {
      var stack = new ItemStack(item);
      piece.ToStack(stack);
      return stack;
    }
    WorkPiece fresh = new(Stock.Pile2, 1f, 0f, "grooved");

    bool Stacks(WorkPiece other) =>
      Piece(fresh)
        .Equals(
          world.World,
          Piece(other),
          GlobalConstants.IgnoredStackAttributes
        );

    Assert.True(Stacks(fresh));
    Assert.False(Stacks(fresh with { Cropped = 1 }));
    Assert.False(Stacks(fresh with { Welded = !fresh.Welded }));
  }
}
