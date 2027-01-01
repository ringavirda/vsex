using System;
using ExpandedLib.Testing;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>What the published versions of ppex put into worlds, <c>history/*.json</c> and
/// <c>shipped-codes.txt</c>, is still held by the tree or moved by a registered migration. Run with
/// <c>PPEX_WRITE_RELEASE=&lt;name&gt;</c> to first write <c>history/&lt;name&gt;.json</c> from the tree.</summary>
public class HistoryTests {
  private static readonly Lazy<ModHistory> Tree = new(() =>
    new ModHistory(
      "ppex",
      typeof(PipesAndPowerExpandedModSystem).Assembly,
      [],
      Environment.GetEnvironmentVariable("PPEX_WRITE_RELEASE")
    )
  );

  // Fails when a released block, item, class key, behaviour or tree key leaves the tree unmigrated.
  [Fact]
  public void The_tree_holds_everything_released() {
    Assert.NotEmpty(Tree.Value.Released.Blocks);
    Assert.NotEmpty(Tree.Value.Released.TreeKeys);
    Assert.Empty(Tree.Value.Missing);
  }

  // Fails when a name a packed version had is neither registered nor converted: a code or class renamed.
  [Fact]
  public void Every_name_a_shipped_version_had_is_registered_or_converted() {
    Assert.All(
      (string[])["block", "item", "blockentity"],
      kind => Assert.NotEmpty(Tree.Value.Listed(kind))
    );
    Assert.Empty(Tree.Value.MissingListed);
  }

  // Fails when the derivation counts a block or an item of a mod it depends on as this mod's.
  [Fact]
  public void The_derivation_leaves_out_the_library() {
    Assert.NotEmpty(Tree.Value.Derived.Blocks);
    Assert.DoesNotContain(
      Tree.Value.Derived.Blocks,
      code => code.StartsWith("exlib:", StringComparison.Ordinal)
    );
  }
}
