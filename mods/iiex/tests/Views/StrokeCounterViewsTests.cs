using System;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The stroke counter items' computed views, dumped for extools' <c>item-views</c> when
/// <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class StrokeCounterViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private static readonly string[] Items =
  [
    "iiex:strokecounter",
    "iiex:castcountercase",
    "iiex:countermovement",
    "iiex:pattern-castcountercase",
  ];

  // Fails when the counter's ground transform is not turned 90 degrees on its side, or the computed ground view matches it.
  [Fact]
  public void The_counter_lies_on_its_side_on_the_ground() {
    CollectibleObject counter = _world.World.GetItem(
      new AssetLocation("iiex:strokecounter")
    );
    ItemViewSet computed = ItemViews.Compute(_world.Api, counter)!;

    Assert.Equal(90, Math.Abs(counter.GroundTransform.Rotation.Z));
    Assert.NotEqual(computed.Ground.Rotation, counter.GroundTransform.Rotation);
  }

  // Fails when one of the four counter items is undefined, computes no views, or is not written to the dump folder.
  [Fact]
  public void The_counter_items_compute_their_views() {
    foreach (string code in Items) {
      CollectibleObject item = _world.World.GetItem(new AssetLocation(code));
      Assert.True(item.Id != 0, $"{code} is not defined");
      ItemViewSet? computed = ItemViews.Compute(_world.Api, item);
      Assert.True(computed != null, $"{code} computed no views");
      ItemViewSet views = computed! with {
        Gui = item.GuiTransform,
        TpHand = item.TpHandTransform,
        Ground = item.GroundTransform,
      };
      string? path = ViewDump.Write(_world, "", code, item, views);
      Assert.True(
        path != null
          || Environment.GetEnvironmentVariable(ViewDump.DefaultVariable)
            is not { Length: > 0 },
        $"{code} was not written"
      );
    }
  }
}
