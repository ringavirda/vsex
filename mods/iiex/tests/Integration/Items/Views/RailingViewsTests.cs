using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The railing and newel items' computed views, dumped for extools' <c>item-views</c> when
/// <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class RailingViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private static readonly string[] Items =
  [
    "iiex:castiron-railing-straight",
    "iiex:castnewel",
    "iiex:castrailing-raking",
  ];

  // Fails when a railing or newel item is undefined, computes no views, is not written to the dump folder, or its
  // slot view is not turned as the shaft's and the pulley's blocks are (-22.6, -45.3, 180).
  [Fact]
  public void The_railing_items_compute_their_views_turned_as_the_shaft_is() {
    var turned = new List<string>();
    foreach (string code in Items) {
      Item item = _world.World.GetItem(new AssetLocation(code));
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
      var turn = item.GuiTransform.Rotation;
      if (
        Math.Abs(turn.X + 22.6) > 0.001
        || Math.Abs(turn.Y + 45.3) > 0.001
        || Math.Abs(turn.Z - 180) > 0.001
      )
        turned.Add($"{code} {turn.X} {turn.Y} {turn.Z}");
    }
    Assert.Empty(turned);
  }
}
