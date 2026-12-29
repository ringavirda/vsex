using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the furnaces may charge: a stock piece carries its item type's metal whatever has been cut off it.</summary>
public class StockScrapGuardTests {
  // Fails when a stock piece is put on the scrap list, where a worked-out one would pay its full metal (mutant: one
  // iiex:stock-* code added to materialroles.json with the scrap role).
  [Fact]
  public void No_stock_piece_has_the_scrap_role() {
    string[] scrap =
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
        )
      )["materials"]!
        .Where(m => (string?)m["role"] == "scrap")
        .Select(m => (string)m["code"]!),
    ];

    Assert.NotEmpty(scrap);
    Assert.DoesNotContain(
      scrap,
      code => code.StartsWith("iiex:stock-", System.StringComparison.Ordinal)
    );
  }
}
