using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a pattern casts is stated by its casting jobs alone: every pattern item has one, and the
/// pattern definitions hold no figure of a cast.</summary>
[Collection(SharedIiex.Name)]
public class PatternJobGuards(SharedIiex shared) {
  private static readonly Regex Figure = new(
    @"\bmold\b|units|pieces|quantity|pourtemp",
    RegexOptions.IgnoreCase
  );

  /// <summary>Whether a line of <paramref name="source"/> other than a comment names a figure of a cast.</summary>
  public static bool StatesACastingFigure(string source) =>
    source
      .Split('\n')
      .Any(line => !line.TrimStart().StartsWith("//") && Figure.IsMatch(line));

  // Fails when a pattern variant has no casting job file.
  [Fact]
  public void Every_pattern_item_has_a_casting_job() {
    var missing = Premise
      .NotEmpty(PatternItemDefinitions.PatternTypes, "pattern types")
      .Where(type => {
        Item pattern = shared.World.World.GetItem(
          new AssetLocation($"iiex:pattern-{type}")
        );
        Assert.NotNull(pattern);
        return !CastingPatterns.IsPattern(pattern);
      })
      .ToList();

    Assert.Empty(missing);
  }

  // Fails when PatternItemDefinitions.cs names a mold attribute, units, pieces or a pour temperature.
  [Fact]
  public void The_pattern_definitions_state_no_casting_figure() =>
    Assert.False(
      StatesACastingFigure(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Mod("iiex"),
            "src",
            "Structures",
            "Casting",
            "Patterns",
            "PatternItemDefinitions.cs"
          )
        )
      )
    );

  // Fails when StatesACastingFigure misses a figure or reads a comment as one.
  [Fact]
  [PlantedDefect(typeof(PatternJobGuards), nameof(StatesACastingFigure))]
  public void A_line_naming_a_casting_figure_is_told() {
    Assert.True(StatesACastingFigure("""["mold"] = new {"""));
    Assert.True(StatesACastingFigure("  units = 100,"));
    Assert.True(StatesACastingFigure("minPourTemp = 1150,"));
    Assert.False(StatesACastingFigure("  // pieces a flask holds"));
    Assert.False(StatesACastingFigure("""["castbeam"] = Views(),"""));
  }
}
