using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>A blower that differs from another only in its brick has a name of its own.</summary>
public class BrickNameTests : LoadedTest {
  // Fails when two bricks of the blower read the same name (mutant: "block-blower-red-*" in en.json given the black
  // blower's name).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Each_brick_of_a_blower_has_a_name_of_its_own(string language) {
    // The load installs its own lang, so it runs before RealLang.
    TestWorld world = World;
    using var _ = RealLang.Use(language);
    var names = world
      .World.Blocks.Where(b =>
        b?.Code?.Domain == "bbm"
        && b.Variant["brick"] != null
        && b is not BlockStructureFiller
      )
      .Select(b => new {
        Kind = string.Join(
          '-',
          b.Code.Path.Split('-').Where(part => part != b.Variant["brick"])
        ),
        Brick = b.Variant["brick"],
        Name = b.GetHeldItemName(new ItemStack(b)),
      })
      .ToList();

    Assert.NotEmpty(names);
    var shared = names
      .GroupBy(n => (n.Kind, n.Name))
      .Where(g => g.Select(n => n.Brick).Distinct().Count() > 1)
      .Select(g =>
        $"{g.Key.Kind} \"{g.Key.Name}\": {string.Join(", ", g.Select(n => n.Brick))}"
      )
      .ToList();
    Assert.True(shared.Count == 0, string.Join("\n", shared));
    Assert.DoesNotContain(names, n => n.Name.Contains("block-"));
  }
}
