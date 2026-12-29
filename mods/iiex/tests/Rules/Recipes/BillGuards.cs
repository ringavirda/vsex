using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex product a bill can expand reaches leaves: no line of its bill reads that
/// nothing makes something it needs. The findings still awaiting a build are in
/// <c>bill-known.json</c>, each naming the task that clears it.</summary>
[Collection(ItemViewsCollection.Name)]
public class BillGuards(ITestOutputHelper output) {
  private static string Known =>
    Path.Combine(
      RepoPaths.Mod("iiex"),
      "tests",
      "Rules",
      "Lists",
      "bill-known.json"
    );

  /// <summary>The findings that no known row names, and the known rows that match no finding.</summary>
  /// <param name="found">Product code to the codes nothing makes.</param>
  /// <param name="known">The rows of <c>bill-known.json</c>, keyed by product code.</param>
  /// <returns>One line per finding or row; empty when the rows are exactly the findings.</returns>
  public static IReadOnlyList<string> Drift(
    IReadOnlyDictionary<string, string> found,
    JObject known
  ) =>
    [
      .. found
        .Where(f => known[f.Key] == null)
        .Select(f => $"{f.Key}: no way to make {f.Value}"),
      .. known
        .Properties()
        .Where(p => !found.ContainsKey(p.Name))
        .Select(p => $"{p.Name}: known row matches no finding"),
    ];

  private static bool HasWork(IEnumerable<BillLine> bill) =>
    bill.Any(l => l.Kind is BillLineKind.Work or BillLineKind.MadeBy);

  // Fails when a loaded iiex code with an edge lists a code no edge makes, or a row of
  // bill-known.json matches no finding.
  [Fact]
  public void Every_iiex_product_resolves_to_leaves() {
    using TestWorld world = CraftWalkGuards.LoadWithRecipes();
    world.ReceiveRecipes();
    var watch = Stopwatch.StartNew();
    var found = new SortedDictionary<string, string>();
    int products = 0;
    foreach (
      string code in Premise.NotEmpty(
        world
          .World.Collectibles.Where(c =>
            c?.Code?.Domain == "iiex"
            && !IiexReleases.LaterCodes.Any(w =>
              WildcardUtil.Match(w, c.Code.Path)
            )
          )
          .Select(c => c.Code.ToString())
          .Distinct(),
        "iiex collectibles"
      )
    ) {
      IReadOnlyList<BillLine> bill = Bill.Expand(world.World, code, 1);
      if (!HasWork(bill))
        continue;
      products++;
      string[] lost =
      [
        .. bill.Where(l => l.Kind == BillLineKind.NoRoute)
          .Select(l => l.Code)
          .Distinct(),
      ];
      if (lost.Length > 0)
        found[code] = string.Join(", ", lost);
    }
    output.WriteLine(
      $"{products} products expanded in {watch.Elapsed.TotalSeconds:F1} s"
    );

    var known = JObject.Parse(File.ReadAllText(Known));
    IReadOnlyList<string> drift = Drift(found, known);
    Assert.True(drift.Count == 0, string.Join("\n", drift));
  }

  // Fails when a finding no row names, or a row no finding matches, passes (mutant: Drift returns an empty list).
  [Fact]
  [PlantedDefect(typeof(BillGuards), nameof(Drift))]
  public void A_finding_without_a_row_and_a_row_without_a_finding_are_named() {
    var found = new Dictionary<string, string> {
      ["iiex:a"] = "x",
      ["iiex:b"] = "y",
    };
    var known = JObject.Parse("""{"iiex:b":"task","iiex:c":"task"}""");

    Assert.Equal(
      ["iiex:a: no way to make x", "iiex:c: known row matches no finding"],
      Drift(found, known)
    );
  }

  // Fails when a station of a bill line is a bare key no registration names: a text with no domain that is neither the
  // hand, nor a site the game's recipes name, nor a key registered for a block, reads on the page as the key itself.
  [Fact]
  public void Every_station_a_bill_prints_is_a_block_or_a_known_site() {
    string[] sites = ["anvil", "clay forming"];
    using TestWorld world = CraftWalkGuards.LoadWithRecipes();
    world.ReceiveRecipes();
    var bare = new SortedSet<string>();
    foreach (
      string code in world
        .World.Collectibles.Where(c =>
          c?.Code?.Domain == "iiex"
          && !IiexReleases.LaterCodes.Any(w =>
            WildcardUtil.Match(w, c.Code.Path)
          )
        )
        .Select(c => c.Code.ToString())
        .Distinct()
    )
      foreach (
        BillLine line in Bill.Expand(world.World, code, 1)
          .Where(l => l.Kind == BillLineKind.Work)
      )
        if (
          line.Text.Length > 0
          && line.Text != GridBillSource.HandStation
          && !BillSources.BlockOf(line.Text).Contains(':')
          && !sites.Contains(line.Text)
        )
          bare.Add(line.Text);
    Assert.True(
      bare.Count == 0,
      "no block named for: " + string.Join(", ", bare)
    );
  }
}
