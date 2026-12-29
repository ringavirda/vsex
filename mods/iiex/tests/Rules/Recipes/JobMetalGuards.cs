using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No iiex job gives back more metal than it takes: every file under
/// <c>config/jobs</c>.</summary>
[Collection(IiexWorldCollection.Name)]
public class JobMetalGuards(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const int IngotUnits = 100;

  /// <summary>One thing a job takes or gives: its code and count. A <paramref name="Metal"/> entry is molten metal,
  /// its count the units; a <paramref name="Code"/> with several readings is a wildcard's allowed items.</summary>
  private sealed record Part(IReadOnlyList<string> Code, int Count, bool Metal);

  private sealed record Job(
    string Name,
    IReadOnlyList<Part> In,
    IReadOnlyList<Part> Out
  );

  // Cast parts whose materialUnits lies above their cupola units, with both. For a cast part the attribute feeds the
  // cutting energy only, so no player gets the difference.
  private static readonly (string Code, int Declared, int Pays)[] AboveCupola =
  [
    ("iiex:bellyhelve-anvil", 3008, 3003),
    ("iiex:bellyhelve-camring", 583, 578),
    ("iiex:bellyhelve-helve", 2302, 2297),
    ("iiex:bored-flywheellarge-boss", 4879, 4874),
    ("iiex:breastwheel-ringshroud", 1036, 1031),
    ("iiex:breastwheel-shuttle", 282, 277),
    ("iiex:breastwheellarge-ringshroud", 1534, 1529),
    ("iiex:breastwheellarge-shuttle", 694, 689),
    ("iiex:drillpress-basecone", 438, 433),
    ("iiex:drillpress-brackets", 101, 96),
    ("iiex:drillpress-column", 2283, 2278),
    ("iiex:drillpress-head", 1470, 1465),
    ("iiex:drillpress-headcone", 633, 628),
    ("iiex:drillpress-headfittings", 1370, 1365),
    ("iiex:drillpress-sleeve", 490, 485),
    ("iiex:drillpress-table", 1016, 1011),
    ("iiex:flywheel-boss", 1162, 1157),
    ("iiex:flywheellarge-boss", 4879, 4869),
    ("iiex:handwheel", 35, 30),
    ("iiex:lathe-bedsection", 2650, 2645),
    ("iiex:lathe-brackets", 205, 200),
    ("iiex:lathe-crossslide", 310, 305),
    ("iiex:lathe-faceplate", 340, 335),
    ("iiex:lathe-headstock", 1415, 1410),
    ("iiex:lathe-poppet", 710, 705),
    ("iiex:lathe-saddle", 840, 835),
    ("iiex:linegearblank-21-drilled", 3654, 3649),
    ("iiex:rollingmill-chock", 305, 300),
    ("iiex:rollingmill-pinionstand", 945, 940),
    ("iiex:rollingmill-safetycap", 305, 295),
    ("iiex:rollingmill-standard", 2580, 2575),
    ("iiex:shaped-rollingmill-chock", 330, 325),
    ("iiex:shaped-rollingmill-standard", 2580, 2575),
    ("iiex:shaper-ram", 1515, 1510),
    ("iiex:shaper-saddle", 310, 305),
    ("iiex:shaper-toolhead", 374, 369),
    ("iiex:shaper-ways", 743, 738),
  ];

  private const string BitReason =
    "the piece keeps its units and sheds a bit; only the bit is metal a furnace takes";
  private const string ForgedReason = "a forged part declares no units";
  private const string ScaleReason = "mill scale has no units";

  // Job to why it may break the law.
  private static readonly Dictionary<string, string> Known = new() {
    ["iiex:shear/smallsquare-shaftkey"] =
      "a 12 u square shears into two keys of 12 u each; no furnace takes either",
    ["iiex:workbench-vice/rolling-mill-nut-plate"] = BitReason,
    ["iiex:workbench-vice/rolling-mill-screw-box"] = BitReason,
    ["iiex:castanvil-horn/band"] = ForgedReason,
    ["iiex:castanvil-horn/cupola-hat-cone"] = ForgedReason,
    ["iiex:castanvil-horn/shank-ladle-bowl"] = ForgedReason,
    ["iiex:workbench-vice/riveted-pipe-cap"] = ForgedReason,
    ["iiex:lathe/rollingmill-screw"] = ScaleReason,
    ["iiex:workbench-vice/turned-rod"] = ScaleReason,
  };

  // Vanilla's items, which the test world does not load: what each smelts back to.
  private static readonly Dictionary<string, int> Vanilla = new() {
    ["game:ingot-iron"] = IngotUnits,
    ["game:ingot-blistersteel"] = IngotUnits,
    ["game:rod-iron"] = IngotUnits,
    ["game:metalplate-iron"] = 2 * IngotUnits,
    ["game:metalnailsandstrips-iron"] = IngotUnits / 4,
  };

  private CollectibleObject? Find(string code) {
    var at = new AssetLocation(code);
    return (CollectibleObject?)shared.World.World.GetItem(at)
      ?? shared.World.World.GetBlock(at);
  }

  private static int Declared(CollectibleObject? item) =>
    item?.Attributes?["materialUnits"].AsInt(0) ?? 0;

  // The units the game gives back for one item: a bit's or cutting's, else in the cupola's order its cast part's, its
  // materialUnits, its share of the ingots it smelts to; null when it has none of them.
  private int? Units(string code) {
    if (CastIronParts.LostTo(code, 1) is > 0 and var loose)
      return loose;
    if (CastIronParts.UnitsOf(code) is > 0 and var cast)
      return cast;
    if (Vanilla.TryGetValue(code, out int vanilla))
      return vanilla;
    CollectibleObject? item = Find(code);
    if (item is null)
      return null;
    if (Declared(item) is > 0 and var declared)
      return declared;
    return
      item.CombustibleProps is { SmeltedRatio: > 0 } melt
      && melt.SmeltedStack?.ResolvedItemstack is { } made
      ? IngotUnits * made.StackSize / melt.SmeltedRatio
      : null;
  }

  // Null when any part has no units. A wildcard counts as its smallest item.
  private int? Total(IReadOnlyList<Part> parts, List<string> unread) {
    int total = 0;
    bool whole = true;
    foreach (Part part in parts) {
      if (part.Metal) {
        total += part.Count;
        continue;
      }
      var units = part.Code.Select(c => (Code: c, Units: Units(c))).ToList();
      unread.AddRange(units.Where(u => u.Units is null).Select(u => u.Code));
      if (units.Any(u => u.Units is null))
        whole = false;
      else
        total += part.Count * units.Min(u => u.Units!.Value);
    }
    return whole ? total : null;
  }

  private static Part Read(JToken entry) {
    string code = (string)entry["code"]!;
    int count = (int?)entry["quantity"] ?? (int?)entry["count"] ?? 1;
    IReadOnlyList<string> codes = entry["allowedVariants"] is { } variants
      ? [.. variants.Select(v => code.Replace("*", (string)v!))]
      : [code];
    return new Part(codes, count, (string?)entry["type"] == "metal");
  }

  private static IEnumerable<Job> Jobs() {
    string config = Path.Combine(RepoPaths.Assets("iiex"), "config");
    foreach (
      string path in Premise.NotEmpty(
        Directory.GetFiles(
          Path.Combine(config, "jobs"),
          "*.json",
          SearchOption.AllDirectories
        ),
        "iiex jobs"
      )
    ) {
      var job = JObject.Parse(File.ReadAllText(path));
      yield return new Job(
        (string)job["id"]!,
        [.. job["inputs"]!.Select(Read)],
        [
          .. job["outputs"]!.Select(Read),
          .. (job["byproducts"] ?? new JArray()).Select(Read),
        ]
      );
    }
  }

  /// <summary>The jobs that give back more metal than they take, and those with units nothing can read.</summary>
  /// <param name="jobs">Each job's name and its units in and out, null where one of them cannot be read.</param>
  /// <returns>One line per failing job, in the order given; empty when none fails.</returns>
  public static IReadOnlyList<string> Findings(
    IEnumerable<(string Name, int? In, int? Out)> jobs
  ) =>
    [
      .. jobs.Where(j => j.In is null || j.Out is null || j.Out > j.In)
        .Select(j =>
          $"{j.Name}: {j.In?.ToString() ?? "?"} u in, {j.Out?.ToString() ?? "?"} u out"
        ),
    ];

  // Fails when a job outside the known list gives back more than it takes or holds an item without units, or a
  // listed job no longer does.
  [Fact]
  public void No_job_gives_back_more_metal_than_it_takes() {
    var unread = new List<string>();
    var judged = Jobs()
      .Select(j => (j.Name, Total(j.In, unread), Total(j.Out, unread)))
      .ToList();
    var found = Findings(judged);

    var fresh = found.Where(f => !Known.ContainsKey(f.Split(": ")[0])).ToList();
    var stale = Known
      .Keys.Where(k =>
        !found.Any(f => f.StartsWith(k + ": ", StringComparison.Ordinal))
      )
      .ToList();

    Assert.True(
      fresh.Count == 0 && stale.Count == 0,
      $"over or unread: {string.Join(" | ", fresh)} || listed and clean: {string.Join(", ", stale)}"
        + $" || no units: {string.Join(", ", unread.Distinct().Order(StringComparer.Ordinal))}"
    );
  }

  // Fails when a parted shaft pays its blank's units (615) in place of what the planed shaft holds.
  [Fact]
  public void A_parted_main_shaft_pays_what_the_cupola_pays_for_it() =>
    Assert.Equal(
      CastIronParts.UnitsOf("iiex:mpenergy-shaft-main-ns"),
      CastBlankItemDefinitions.MainShaftUnits
    );

  // Fails when a job that gives back more than it takes, or one with units nothing can read, is not named.
  [Fact]
  [PlantedDefect(typeof(JobMetalGuards), nameof(Findings))]
  public void A_job_that_gives_back_too_much_is_named() =>
    Assert.Equal(
      ["bevel drill: 860 u in, 985 u out", "no units: ? u in, 0 u out"],
      Findings([
        ("even", 860, 860),
        ("bevel drill", 860, 860 + 5 * 25),
        ("no units", null, 0),
      ])
    );

  /// <summary>The cast parts that declare more units than the cupola pays for them.</summary>
  /// <param name="parts">Each part's code, its <c>materialUnits</c> and its cupola units.</param>
  /// <returns>One line per such part, in the order given; empty when none declares more.</returns>
  public static IReadOnlyList<string> Excess(
    IEnumerable<(string Code, int Declared, int Pays)> parts
  ) =>
    [
      .. parts
        .Where(p => p.Declared > p.Pays)
        .Select(p => $"{p.Code}: {p.Declared} u declared, {p.Pays} u paid"),
    ];

  // Fails when a cast part outside the list declares more than the cupola pays, or a listed one has other numbers.
  [Fact]
  public void No_cast_part_declares_more_than_the_cupola_pays() {
    var found = Excess(
      Premise
        .NotEmpty(CastIronParts.All.ToList(), "cast iron parts")
        .OrderBy(p => p.Key, StringComparer.Ordinal)
        .Select(p => (p.Key, Declared(Find(p.Key)), p.Value))
    );
    var listed = Excess(AboveCupola);
    var fresh = found.Except(listed).ToList();
    var stale = listed.Except(found).ToList();

    Assert.True(
      fresh.Count == 0 && stale.Count == 0,
      $"declares more: {string.Join(" | ", fresh)} || listed and not: {string.Join(" | ", stale)}"
    );
  }

  // Fails when a part declaring more than the cupola pays is not named.
  [Fact]
  [PlantedDefect(typeof(JobMetalGuards), nameof(Excess))]
  public void A_part_declaring_too_much_is_named() =>
    Assert.Equal(
      ["filed: 500 u declared, 495 u paid"],
      Excess([("even", 500, 500), ("filed", 500, 495), ("bare", 0, 500)])
    );
}
