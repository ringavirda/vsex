using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The 1x1 and 1x2 casting stations ship as the small and long flask; no file of the mod
/// carries a name they had as the cell and the long cell. This file and MoldSpecTests, which
/// feeds the parser the retired size tokens, are not read.</summary>
public class RetiredNameGuards {
  private static readonly Regex Retired = new(
    string.Join(
      "|",
      "casting-sandl?o?n?g?cell",
      "casting/sandl?o?n?g?cell",
      "sandcastingl?o?n?g?cell",
      @"BlockSandCastingCell\b",
      "SandCastingLongCell",
      @"MoldSize\.(Cell|LongCell)\b",
      "\"longcell\"",
      "\"cell\" =>",
      "(size|AsString\\()[^\\n\"]{0,4}\"cell\"",
      "\"size\"\\s*:\\s*\"cell\"",
      @"\bcell-filling-",
      "longcell-filling-",
      "molten-sandcell",
      "iiex-(castingcell|longcell)-wrongsize",
      "LongCellPatternTypes",
      "LongCellLayout"
    ),
    RegexOptions.Compiled
  );

  // Fails when a file brings back a name the stations had as cells, e.g. an en.json key
  // block-casting-sandcell-*.
  [Fact]
  public void No_file_carries_a_name_the_stations_had_as_cells() {
    var files = Premise.NotEmpty(Files(), "mod files");

    string[] hits =
    [
      .. files
        .Where(f => Carries(File.ReadAllText(f)))
        .Select(f => Path.GetRelativePath(RepoPaths.Mod("iiex"), f)),
    ];

    Assert.Empty(hits);
  }

  // Fails when the rule stops matching a retired name, e.g. the size token "longcell" left out of
  // the list, or matches a name the stations keep.
  [Fact]
  [PlantedDefect(typeof(RetiredNameGuards), nameof(Carries))]
  public void A_retired_name_is_named_and_a_kept_one_is_not() {
    Assert.True(Carries("\"block-casting-sandcell-*\": \"Sand Casting Cell\""));
    Assert.True(Carries("size: \"cell\""));
    Assert.True(Carries("\"size\": \"cell\""));
    Assert.True(Carries("\"longcell\" => MoldSize.LongFlask"));
    Assert.False(
      Carries("BlockEntitySandCastingCell exlib-sandstation-toohot")
    );
    Assert.False(Carries("\"cell\": 45.5"));
  }

  /// <summary>Whether <paramref name="text"/> carries a name the stations had as cells.</summary>
  public static bool Carries(string text) => Retired.IsMatch(text);

  private static string[] Files() =>
    new[] { "src", "assets", "tests" }
      .SelectMany(d =>
        Directory.EnumerateFiles(
          Path.Combine(RepoPaths.Mod("iiex"), d),
          "*",
          SearchOption.AllDirectories
        )
      )
      .Where(f =>
        Path.GetExtension(f) is ".cs" or ".json" or ".txt" or ".vtml"
        && !f.Contains("/bin/", StringComparison.Ordinal)
        && !f.Contains("/obj/", StringComparison.Ordinal)
        && Path.GetFileName(f)
          is not ("RetiredNameGuards.cs" or "MoldSpecTests.cs")
      )
      .ToArray();
}
