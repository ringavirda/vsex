using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The nail machine's own cutters, and the per-machine wording the benches read beside them.</summary>
public class NailCuttersTests {
  private static ExItemDef Def(string code) =>
    BenchDieItemDefinitions
      .Definitions("iiex")
      .Single(d => d.ToJson()["code"]!.ToString() == code);

  private static JObject Shape(string path) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", path + ".json")
      )
    );

  private static JObject Lang(string locale) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    );

  private static IEnumerable<JObject> Elements(JToken node) {
    foreach (JObject e in node["elements"] ?? node["children"] ?? new JArray()) {
      yield return e;
      foreach (JObject child in Elements(e))
        yield return child;
    }
  }

  private static float[] Size(JObject e) =>
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i => (float)e["to"]![i]! - (float)e["from"]![i]!),
    ];

  // Fails when the cutters become a die variant, or the shipped nail job changes machine, stock, product, cut or the
  // tool it needs.
  [Fact]
  public void Nail_cutters_are_an_item_of_their_own_that_the_nail_job_needs() {
    JObject cutters = Def(BenchDieItemDefinitions.NailCuttersCode).ToJson();
    StrokeJob job = StrokeJob.Of(
      BenchJobs.Shipped().Find("iiex:nailcutter/nailplate-nails")!
    );

    Assert.Null(cutters["variantgroups"]);
    Assert.Equal(
      $"iiex:{BenchDieItemDefinitions.NailMachine}",
      job.Job.Machine
    );
    Assert.Equal(
      $"iiex:{BenchDieItemDefinitions.NailCuttersCode}",
      job.Job.Needs.Tool
    );
    Assert.Equal("iiex:nailplate", job.Input);
    Assert.Equal("game:metalnailsandstrips-iron", job.Output);
    Assert.Equal(BenchCut.CutKind, job.Cut!.Kind);
    Assert.Equal(
      ["rivet", "bolt"],
      Def("die").ToJson()["variantgroups"]![0]!["states"]!.Select(s =>
        (string)s!
      )
    );
  }

  // Fails when the cutters' shape stops being the machine's bed knife, cutter blade and edge at the drawing's size, or gains a part.
  [Fact]
  public void The_cutters_shape_has_the_drawn_knife_and_cutter() {
    JObject machine = Shape("forming/nailcutter");
    JObject item = Shape("item/nailcutters");

    (string Machine, string Item)[] pairs =
    [
      ("BedKnife", "BedKnife"),
      ("CutterBlade", "Cutter"),
      ("CutterEdge", "CutterEdge"),
    ];
    foreach ((string machineName, string itemName) in pairs)
      Assert.Equal(
        Size(Elements(machine).First(e => (string?)e["name"] == machineName)),
        Size(Elements(item).First(e => (string?)e["name"] == itemName))
      );
    Assert.Equal(
      ["BedKnife", "CutterPile", "CutterRoll", "Cutter", "CutterEdge"],
      Elements(item).Select(e => (string)e["name"]!)
    );
  }

  // Fails when a locale keeps the shared die wording, or a bench's refusal leaves out its own tool or stock.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Each_bench_names_its_own_tool_and_stock_in_every_locale(
    string locale
  ) {
    JObject lang = Lang(locale);
    string[] shared =
    [
      "iiex:bench-help-fit",
      "iiex:bench-help-takedie",
      "iiex:bench-die-fitted",
      "iiex:bench-die-none",
      "game:ingameerror-iiex-bench-nodie",
      "game:ingameerror-iiex-bench-nojob",
    ];

    Assert.All(shared, key => Assert.Null(lang[key]));
    Assert.All(
      new[] { "nailcutter", "riveter", "boltcutter" },
      machine => {
        string[] lines =
        [
          .. shared.Select(key => (string?)lang[$"{key}-{machine}"] ?? ""),
        ];
        Assert.All(lines, l => Assert.NotEmpty(l));
        Assert.Equal(lines.Length, lines.Distinct().Count());
      }
    );
    Assert.Null(lang["item-die-nail"]);
    Assert.NotNull(lang["item-nailcutters"]);
  }

  // Fails when the English refusals stop naming the machine's stock: nail plate, heading rod and small square, blank
  // bundles.
  [Theory]
  [InlineData("nailcutter", "nail plate")]
  [InlineData("riveter", "heading rod")]
  [InlineData("riveter", "small square")]
  [InlineData("boltcutter", "blank bundles")]
  public void The_english_refusals_name_the_machines_stock(
    string machine,
    string stock
  ) {
    JObject lang = Lang("en");

    Assert.Contains(
      stock,
      (string)lang[$"game:ingameerror-iiex-bench-nojob-{machine}"]!
    );
  }
}
