using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A block a player holds that differs from another only in its brick has a name of its own.</summary>
[Collection(ItemViewsCollection.Name)]
public class BrickNameTests {
  /// <summary>One line for each name that two bricks of one kind read.</summary>
  /// <param name="names">A block's kind without its brick, its brick and its held name.</param>
  public static List<string> Shared(
    IEnumerable<(string Kind, string Brick, string Name)> names
  ) =>
    names
      .GroupBy(n => (n.Kind, n.Name))
      .Where(g => g.Select(n => n.Brick).Distinct().Count() > 1)
      .Select(g =>
        $"{g.Key.Kind} \"{g.Key.Name}\": {string.Join(", ", g.Select(n => n.Brick))}"
      )
      .ToList();

  // Fails when two bricks of one block read the same name (mutant: "block-flue-straight-red-*" in en.json given the
  // black flue's name).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Each_brick_of_a_block_has_a_name_of_its_own(string language) {
    using var world = ItemViewsCollection.LoadIiex();
    using var _ = RealLang.Use(language);
    var names = world
      .World.Blocks.Where(b =>
        b?.Code?.Domain == "iiex"
        && b.Variant["brick"] != null
        && b is not BlockStructureFiller
      )
      .Select(b =>
        (
          Kind: string.Join(
            '-',
            b.Code.Path.Split('-').Where(part => part != b.Variant["brick"])
          ),
          Brick: b.Variant["brick"],
          Name: b.GetHeldItemName(new ItemStack(b))
        )
      )
      .ToList();

    Premise.NotEmpty(names, "iiex blocks of a brick");
    List<string> shared = Shared(names);
    Assert.True(shared.Count == 0, string.Join("\n", shared));
    Assert.DoesNotContain(names, n => n.Name.Contains("block-"));
  }

  // Fails when Shared misses a name two bricks read, or names one that only one brick reads.
  [Fact]
  [PlantedDefect(typeof(BrickNameTests), nameof(Shared))]
  public void A_name_two_bricks_read_is_named() =>
    Assert.Equal(
      ["flue \"Flue\": red, tan"],
      Shared([
        ("flue", "red", "Flue"),
        ("flue", "tan", "Flue"),
        ("wall", "red", "Red wall"),
        ("wall", "red", "Red wall"),
      ])
    );
}
