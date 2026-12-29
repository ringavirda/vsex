using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>The casting station kinds: the first declaration and the sand match.</summary>
public class CastingStationTests {
  // Fails when the wildcard is compared as a plain string.
  [Theory]
  [InlineData("game:sand-granite", true)]
  [InlineData("game:gravel-granite", false)]
  [InlineData("othermod:sand-granite", false)]
  [InlineData("", false)]
  [InlineData(null, false)]
  public void A_sand_item_wildcard_matches_the_family_it_names(
    string? code,
    bool expected
  ) {
    var kind = new CastingStationKind(
      "testflask",
      [MouldKind.Open],
      "a:base",
      "a:half",
      "game:sand-*",
      "a:name",
      "a:block",
      "a:surface"
    );

    Assert.Equal(expected, kind.Matches(code));
  }

  // Fails when the sand item is compared as a raw string: a domainless catalogue item matches no game: item.
  [Theory]
  [InlineData("sand-granite", "game:sand-granite", true)]
  [InlineData("sand-*", "game:sand-granite", true)]
  [InlineData("sand-*", "othermod:sand-granite", false)]
  public void A_sand_item_without_a_domain_is_the_game_domain(
    string sandItem,
    string code,
    bool expected
  ) {
    var kind = new CastingStationKind(
      "testflask",
      [MouldKind.Open],
      "a:base",
      "a:half",
      sandItem,
      "a:name",
      "a:block",
      "a:surface"
    );

    Assert.Equal(expected, kind.Matches(code));
  }

  // Fails when a redeclaration with different sand replaces the held machine.
  [Fact]
  public void A_station_redeclared_is_reported_and_the_first_stands() {
    var registry = new JobRegistry();
    var first = new CastingStationKind(
      "testflask",
      [MouldKind.Open],
      "a:base",
      "a:half",
      "a:sand",
      "a:name",
      "a:block",
      "a:surface"
    );

    Assert.Null(CastingTestData.Define(registry, first));
    string? conflict = CastingTestData.Define(
      registry,
      first with {
        SandBase = "b:base",
      }
    );

    Assert.Contains("testflask", conflict);
    Assert.True(CastingWork.TryStation(registry, "testflask", out var held));
    Assert.Equal("a:base", held!.SandBase);
  }
}
