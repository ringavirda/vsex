using System;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

[Collection(SharedIiex.Name)]
public class IiexHoldableTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  // Fails when the census leaves out an iiex block or item, or lists a code twice.
  [Fact]
  public void Every_iiex_collectible_has_one_census_row() {
    string[] expected =
    [
      .. _world
        .World.Items.Where(i => i?.Code is { Domain: "iiex" })
        .Select(i => i.Code.ToString())
        .Concat(
          _world
            .World.Blocks.Where(b => b is { Id: not 0, Code.Domain: "iiex" })
            .Select(b => b.Code.ToString())
        )
        .Order(StringComparer.Ordinal),
    ];

    Assert.NotEmpty(expected);
    Assert.Equal(
      expected,
      IiexHoldable.Census.Entries.Select(e => e.Code).ToArray()
    );
  }

  // Fails when iiex:binder-e, which nothing yields but its own default drop, is not held through
  // that drop, or the gates would skip it.
  [Fact]
  public void A_side_of_a_crafted_binder_is_held_by_its_drop() {
    Holdable.Entry entry = IiexHoldable.Census.Entries.Single(e =>
      e.Code == "iiex:binder-e"
    );

    Assert.Equal(Holdable.State.Yes, entry.State);
    Assert.Equal("drop of iiex:binder-e", entry.Why);
    Assert.Null(IiexHoldable.Census.SkipOf("iiex:binder-e"));
  }

  // Fails when a snowed slab nothing yields is not skipped, or its reason is not "not holdable".
  [Fact]
  public void A_snowed_slab_nothing_yields_is_skipped() {
    Holdable.Entry entry = IiexHoldable.Census.Entries.Single(e =>
      e.Code == "iiex:slag-brickslab-down-snow"
    );

    Assert.Equal(Holdable.State.No, entry.State);
    Assert.False(entry.Creative);
    Assert.Equal(
      "not holdable",
      IiexHoldable.Census.SkipOf("iiex:slag-brickslab-down-snow")
    );
  }
}
