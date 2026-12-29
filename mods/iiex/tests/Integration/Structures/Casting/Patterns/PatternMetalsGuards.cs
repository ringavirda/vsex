using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex pattern names the metals that give its casting.</summary>
[Collection(SharedIiex.Name)]
public class PatternMetalsGuards(SharedIiex shared) {
  private const string Pig = "iiex:ingot-pigiron";
  private const string Cast = "iiex:ingot-castiron";

  private static readonly string[] Millwork =
  [
    "castshaft",
    "castgearblankpinion",
    "castgearblankspur",
    "castgearblankbevel",
    "castlinegearblank16",
    "castlinegearblank21",
    "castlinegearblank11",
    "castcouplingbox",
    "castpulley1",
    "castpulley2half",
    "castrollerblanks",
  ];

  private static IReadOnlyList<string> MetalsOf(TestWorld world, string type) {
    Item pattern = world.World.GetItem(
      new AssetLocation($"iiex:pattern-{type}")
    );
    Assert.NotNull(pattern);
    IReadOnlyList<MoldSpec> specs = CastingWork.SpecsOf(pattern);
    Assert.True(specs.Count > 0, $"{type}: no casting job builds a mould");
    return specs[0].Metals;
  }

  private static bool Pourable(TestWorld world, string code) =>
    world.World.GetItem(new AssetLocation(code))?.CombustibleProps
      is { MeltingPoint: > 0 };

  // Fails when a pattern names no metal, or a code that is no item that melts.
  [Fact]
  public void Every_pattern_names_metals_the_game_can_pour() {
    TestWorld world = shared.World;
    var faults = new List<string>();

    foreach (string type in PatternItemDefinitions.PatternTypes) {
      IReadOnlyList<string> metals = MetalsOf(world, type);
      if (metals.Count == 0)
        faults.Add($"{type} names no metal");
      faults.AddRange(
        metals
          .Where(m => !Pourable(world, m))
          .Select(m => $"{type} names {m}, which the game cannot pour")
      );
    }

    Assert.NotEmpty(PatternItemDefinitions.PatternTypes);
    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  // Fails when a millwork pattern takes pig iron, or another iron pattern drops either iron.
  [Fact]
  public void Millwork_takes_cast_iron_the_bush_blank_brass_and_the_rest_both_irons() {
    TestWorld world = shared.World;

    foreach (string type in PatternItemDefinitions.PatternTypes) {
      string[] expected =
        type == "bushblankbrass" ? ["game:ingot-brass"]
        : Millwork.Contains(type) ? [Cast]
        : [Pig, Cast];
      Assert.Equal(
        $"{type}: {string.Join(" ", expected)}",
        $"{type}: {string.Join(" ", MetalsOf(world, type))}"
      );
    }
    Assert.Subset(
      PatternItemDefinitions.PatternTypes.ToHashSet(),
      Millwork.ToHashSet()
    );
  }
}
