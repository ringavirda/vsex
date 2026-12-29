using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No iiex source tells a fuel by the letters of its code: the fuel is the item's
/// <c>fuelbed</c> attribute.</summary>
public class NoFuelByLettersGuards {
  private static readonly Regex ByLetters = new(
    """Contains\(\s*"(bituminous|anthracite|charcoal|lignite)""",
    RegexOptions.IgnoreCase
  );

  /// <summary>Whether <paramref name="source"/> asks a string for the name of a fuel.</summary>
  public static bool TellsAFuelByLetters(string source) =>
    ByLetters.IsMatch(source);

  [Fact]
  public void No_source_tells_a_fuel_by_its_letters() {
    string root = Path.Combine(RepoPaths.Mod("iiex"), "src");

    Assert.Empty(
      Premise
        .NotEmpty(
          Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories),
          "iiex sources"
        )
        .Where(f => TellsAFuelByLetters(File.ReadAllText(f)))
        .Select(f => Path.GetRelativePath(root, f))
    );
  }

  // Fails when TellsAFuelByLetters misses a fuel name or takes another word for one.
  [Fact]
  [PlantedDefect(typeof(NoFuelByLettersGuards), nameof(TellsAFuelByLetters))]
  public void A_contains_of_a_fuel_name_is_told() {
    Assert.True(TellsAFuelByLetters("""code.Contains("lignite", x)"""));
    Assert.True(TellsAFuelByLetters("""path.Contains("Charcoal")"""));
    Assert.False(TellsAFuelByLetters("""code.Contains("ore-")"""));
  }
}
