using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace ExpandedLib.Testing;

/// <summary>What of a domain shows in the hand and what is hidden: each law gives its breaches, one line each, none
/// when it holds. A table is a code, <c>*</c> for any run of characters, to a reason in words; a row of a table that
/// excuses nothing is a breach too.</summary>
internal sealed class HandLaws {
  private static readonly string[] Machining =
  [
    "boringmachine",
    "drillpress",
    "horizontalboring",
    "lathe",
    "planer",
    "shaper",
    "workbench",
    "workbench-vice",
  ];

  private sealed record Row(
    string Code,
    bool Hidden,
    int Cells,
    HandCover? Cover,
    bool Kit
  );

  private readonly string _domain;
  private readonly IReadOnlyList<Row> _rows;

  /// <summary>Measures every collectible of a domain that has a drawn box.</summary>
  /// <param name="world">A world from <see cref="TestWorld.LoadAsGame"/>.</param>
  /// <param name="domain">The domain of the collectible codes, which is the mod's id.</param>
  /// <exception cref="InvalidOperationException">The domain has no such collectible.</exception>
  internal HandLaws(TestWorld world, string domain) {
    _domain = domain;
    _rows = Premise.NotEmpty(
      ViewGates
        .Groups(world, domain)
        .SelectMany(g => {
          HandCover? cover = g.IsBlock ? null : HandCover.Of(world, g);
          return g.Codes.Select(code => new Row(
            code,
            g.Hidden,
            g.IsBlock ? Cells(world, code) : 1,
            cover,
            !g.IsBlock && ViewKit.IsKit(g.Box, IsCoreBox(code))
          ));
        }),
      $"held collectible of {domain}"
    );
  }

  private static bool IsCoreBox(string code) =>
    new AssetLocation(code).Path.StartsWith(
      "corebox-",
      StringComparison.Ordinal
    );

  /// <summary>The blocks of more than one cell that show in the hand.</summary>
  /// <param name="excused">The blocks that may.</param>
  internal IReadOnlyList<string> VisibleBlocks(
    IReadOnlyDictionary<string, string> excused
  ) =>
    Unexcused(
      Premise
        .NotEmpty(_rows.Where(r => r.Cells > 1), "block of many cells")
        .Where(r => !r.Hidden),
      excused,
      r => $"{r.Code} shows and fills {r.Cells} cells"
    );

  /// <summary>The items over a limit of <see cref="HandCover"/> that show in the hand.</summary>
  /// <param name="excused">The items that may.</param>
  internal IReadOnlyList<string> VisibleItems(
    IReadOnlyDictionary<string, string> excused
  ) =>
    Unexcused(
      Premise
        .NotEmpty(
          _rows.Where(r => r.Cover is { Over: true }),
          "item over a limit"
        )
        .Where(r => !r.Hidden),
      excused,
      r => $"{r.Code} shows and covers {Words(r.Cover!.Value)}"
    );

  /// <summary>The kits of <see cref="ViewKit.IsKit"/> that show in the hand, whatever their size.</summary>
  /// <param name="excused">The kits that may.</param>
  internal IReadOnlyList<string> VisibleKits(
    IReadOnlyDictionary<string, string> excused
  ) =>
    Unexcused(
      Premise.NotEmpty(_rows.Where(r => r.Kit), "kit").Where(r => !r.Hidden),
      excused,
      r => $"{r.Code} shows and is several loose pieces"
    );

  /// <summary>The hidden items that are over no limit and are no kit.</summary>
  /// <param name="excused">The items hidden for another reason.</param>
  internal IReadOnlyList<string> NeedlesslyHidden(
    IReadOnlyDictionary<string, string> excused
  ) =>
    Unexcused(
      Premise
        .NotEmpty(
          _rows.Where(r => r is { Hidden: true, Cover: not null }),
          "hidden item"
        )
        .Where(r => r is { Kit: false, Cover.Over: false }),
      excused,
      r => $"{r.Code} is hidden and covers only {Words(r.Cover!.Value)}"
    );

  /// <summary>The machining jobs whose work shows in the hand and whose product does not, or the other way round. A
  /// code that names no single collectible of the domain is passed over, as is a job that makes a kit of a whole
  /// part or a whole part of a kit.</summary>
  /// <param name="excused">The work that may differ from its product.</param>
  internal IReadOnlyList<string> UnlikeMachined(
    IReadOnlyDictionary<string, string> excused
  ) {
    var rows = _rows.ToDictionary(r => r.Code);
    var pairs =
      from machine in Machining
      let folder = Path.Combine(
        RepoPaths.Assets(_domain),
        "config",
        "jobs",
        machine
      )
      where Directory.Exists(folder)
      from file in Directory.GetFiles(folder, "*.json")
      let job = JObject.Parse(File.ReadAllText(file))
      from work in Codes(job["inputs"])
      from product in Codes(job["outputs"])
      where rows.ContainsKey(work) && rows.ContainsKey(product)
      select (Work: rows[work], Product: rows[product]);
    return Unexcused(
      Premise
        .NotEmpty(pairs.Distinct(), "machining job of one item")
        .Where(p =>
          p.Work.Kit == p.Product.Kit && p.Work.Hidden != p.Product.Hidden
        )
        .ToLookup(p => p.Work, p => p.Product.Code),
      excused,
      p => p.Key.Code,
      p =>
        $"{p.Key.Code} {(p.Key.Hidden ? "is hidden" : "shows")}, unlike {string.Join(", ", p)}"
    );
  }

  private static IEnumerable<string> Codes(JToken? entries) =>
    (entries as JArray ?? []).Select(e => (string?)e["code"]).OfType<string>();

  private static int Cells(TestWorld world, string code) =>
    world.World.GetBlock(new AssetLocation(code)) is IFillerHost host
      ? StructureFillers.ReadOffsets(host.FillerOffsets).Count + 1
      : 1;

  private static string Words(HandCover cover) =>
    $"{cover.Screen:F1} % of the screen and {cover.Centre:F1} % round the crosshair";

  private static IReadOnlyList<string> Unexcused(
    IEnumerable<Row> breaches,
    IReadOnlyDictionary<string, string> excused,
    System.Func<Row, string> words
  ) => Unexcused(breaches, excused, r => r.Code, words);

  private static IReadOnlyList<string> Unexcused<T>(
    IEnumerable<T> breaches,
    IReadOnlyDictionary<string, string> excused,
    System.Func<T, string> code,
    System.Func<T, string> words
  ) {
    List<T> all = [.. breaches];
    return
    [
      .. all.Where(b => !excused.Keys.Any(k => WildcardUtil.Match(k, code(b))))
        .Select(words),
      .. excused
        .Keys.Where(k => !all.Any(b => WildcardUtil.Match(k, code(b))))
        .Select(k => $"{k} excuses nothing"),
    ];
  }
}
