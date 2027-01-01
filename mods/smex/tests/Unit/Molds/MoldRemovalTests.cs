using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Migrations;
using ExpandedLib.Testing;
using NSubstitute;
using SteelmakingExpanded.Molds;
using Vintagestory.API.Common;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>What the load sweep takes out of a world with a switched-off mold type: none of its
/// molds.</summary>
public class MoldRemovalTests {
  // Red with an IBlockRemoval in the mod that lists the switched-off type.
  [Fact]
  public void No_removal_names_a_switched_off_mold() {
    var world = new TestWorld();
    Block mold = TestBlocks.Configure(
      new Block(),
      "smex:toolmold-blue-fired-plate",
      60
    );
    world.World.Blocks.Returns(new List<Block> { mold });
    IBlockRemoval[] removals =
    [
      .. typeof(MoldGating)
        .Assembly.GetTypes()
        .Where(t => !t.IsAbstract && typeof(IBlockRemoval).IsAssignableFrom(t))
        .Select(t => (IBlockRemoval)Activator.CreateInstance(t)!),
    ];

    MoldGating.SetEnabled("plate", false);
    try {
      Assert.NotEmpty(removals);
      Assert.DoesNotContain(
        mold.Code,
        removals.SelectMany(r => r.GetRemovals(world.Api))
      );
    } finally {
      MoldGating.SetEnabled("plate", true);
    }
  }
}
