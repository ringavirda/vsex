using System;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor's bench-crafted shell, brick and timber, computed views dumped for extools'
/// <c>item-views</c> when <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class BeddingFloorViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private static readonly string[] Blocks =
  [
    "iiex:ore-beddingfloor-cream-n",
    "iiex:ore-beddingfloor-oak-n",
  ];

  // Fails when a shell is undefined, computes no views, or is not written to the dump folder.
  [Fact]
  public void The_bench_shells_compute_their_views() {
    foreach (string code in Blocks) {
      Block block = _world.World.GetBlock(new AssetLocation(code));
      Assert.True(block.Id != 0, $"{code} is not defined");
      ItemViewSet? computed = ItemViews.Compute(_world.Api, block);
      Assert.True(computed != null, $"{code} computed no views");
      string? path = ViewDump.Write(_world, "", code, block, computed!);
      Assert.True(
        path != null
          || Environment.GetEnvironmentVariable(ViewDump.DefaultVariable)
            is not { Length: > 0 },
        $"{code} was not written"
      );
    }
  }
}
