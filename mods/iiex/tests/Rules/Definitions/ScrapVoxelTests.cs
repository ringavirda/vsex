using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A smithed item that a furnace takes as scrap, or that a chisel takes apart into bits, gives back no more
/// metal than the voxels of its smithing pattern hold.</summary>
public class ScrapVoxelTests {
  private const int BitUnits = 5;

  private static readonly IReadOnlyList<IExDef> Defs =
    DefinitionGoldens.Collect(
      "iiex",
      typeof(FurnaceRecipeDefinitions).Assembly
    );

  private static IEnumerable<JObject> Recipes(string kind) =>
    Defs.Where(d => d.Location.ToString().StartsWith($"iiex:recipes/{kind}/"))
      .SelectMany(d =>
        d.ToJson() is JArray many ? many.Cast<JObject>() : [(JObject)d.ToJson()]
      );

  // Smithed item code to the units one of it holds: its pattern's voxels over its output count, at 100 u to an
  // ingot's 42 voxels or at the pig's own rate, in whole bits.
  private static Dictionary<string, int> Held() {
    var held = new Dictionary<string, int>();
    foreach (JObject recipe in Recipes("smithing")) {
      string from = (string)recipe["ingredient"]!["code"]!;
      double perVoxel;
      if (from.Contains(":ingot-"))
        perVoxel = 100d / 42;
      else if (from == "iiex:pig")
        perVoxel = PigBreaking.UnitsPerVoxel;
      else
        continue;
      int voxels = recipe["pattern"]!
        .SelectMany(layer => layer)
        .Sum(row => ((string)row!).Count(c => c == '#'));
      int count = (int?)recipe["output"]!["quantity"] ?? 1;
      int units =
        (int)Math.Floor(voxels * perVoxel / count / BitUnits + 1e-6) * BitUnits;
      string code = (string)recipe["output"]!["code"]!;
      IEnumerable<string> codes = code.Contains("{metal}")
        ? recipe["ingredient"]!["allowedVariants"]!.Select(v =>
          code.Replace("{metal}", (string)v!)
        )
        : [code];
      foreach (string one in codes)
        held[one] = units;
    }
    return held;
  }

  private static int Declared(string code) =>
    Defs.OfType<ExItemDef>()
      .Select(d => (JObject)d.ToJson())
      .Where(j =>
        code == $"iiex:{j["code"]}" || code.StartsWith($"iiex:{j["code"]}-")
      )
      .OrderByDescending(j => ((string)j["code"]!).Length)
      .Select(j => (int)j["attributes"]!["materialUnits"]!)
      .First();

  // Fails when a smithed item in the scrap role declares more units than its voxels hold.
  [Fact]
  public void Smithed_scrap_gives_no_more_than_its_voxels_hold() {
    Dictionary<string, int> held = Held();
    string[] smithed =
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
        )
      )["materials"]!
        .Where(m => (string?)m["role"] == "scrap")
        .Select(m => (string)m["code"]!)
        .Where(held.ContainsKey)
        .Order(StringComparer.Ordinal),
    ];

    Assert.Equal(
      [
        "iiex:anvilface-iron",
        "iiex:anvilface-meteoriciron",
        "iiex:anvilface-steel",
        "iiex:anvilkey",
        "iiex:metalchunk-pigiron",
      ],
      smithed
    );
    Assert.All(
      smithed,
      code =>
        Assert.True(
          Declared(code) <= held[code],
          $"{code} gives {Declared(code)} u from {held[code]} u"
        )
    );
  }

  // Grid recipes that turn an item into metal bits.
  private static IEnumerable<JObject> ToBits() =>
    Recipes("grid")
      .Where(r => ((string)r["output"]!["code"]!).Contains(":metalbit-"));

  private static IEnumerable<JObject> Ingredients(JObject recipe) =>
    ((JObject)recipe["ingredients"]!)
      .Properties()
      .Select(p => (JObject)p.Value);

  // Fails when a chisel takes more bits from a smithed or spent item than the voxels it was smithed from hold, or a
  // spent item declares more. A spent metal with no smithing pattern is held to the steel one.
  [Fact]
  public void A_chiselled_item_gives_no_more_than_its_voxels_hold() {
    Dictionary<string, int> held = Held();
    var tools = new HashSet<string>();
    foreach (JObject recipe in ToBits()) {
      foreach (JObject ingredient in Ingredients(recipe)) {
        string code = (string?)ingredient["code"] ?? "";
        string? tool = code.StartsWith("iiex:spent")
          ? code["iiex:spent".Length..code.LastIndexOf('-')]
          : null;
        if (tool == null && !held.ContainsKey(code))
          continue;
        int limit = held[tool == null ? code : $"iiex:{tool}-steel"];
        int back = (int)recipe["output"]!["quantity"]! * BitUnits;
        Assert.True(back <= limit, $"{code} gives {back} u from {limit} u");
        if (tool == null)
          continue;
        if (tool == SpentToolItemDefinitions.ThreadDieCode["spent".Length..])
          Assert.True(Declared(code) <= limit, $"{code} declares too much");
        tools.Add(tool);
      }
    }

    Assert.Equal(
      ["machinecutter", "machinedrill", "threaddie"],
      tools.Order(StringComparer.Ordinal)
    );
  }

  // Fails when a recipe that turns an item into bits hands a stack back beside them.
  [Fact]
  public void Taking_an_item_apart_into_bits_returns_no_other_stack() {
    Assert.NotEmpty(ToBits());
    Assert.All(
      ToBits(),
      recipe =>
        Assert.All(
          Ingredients(recipe),
          ingredient =>
            Assert.True(
              ingredient["returnedStack"] == null,
              $"{ingredient["code"]} returns {ingredient["returnedStack"]?["code"]}"
            )
        )
    );
  }
}
