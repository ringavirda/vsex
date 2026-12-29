using System;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's castings and smithed parts computed views, dumped for extools' <c>item-views</c> when
/// <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class HelveViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private static readonly string[] Items =
  [
    "iiex:cast-bellyhelve-stock",
    "iiex:cast-bellyhelve-helve",
    "iiex:cast-bellyhelve-standard",
    "iiex:cast-bellyhelve-camring",
    "iiex:cast-bellyhelve-propstand",
    "iiex:cast-bellyhelve-anvil",
    "iiex:helvelifter",
    "iiex:helveface",
    "iiex:helvepad",
    "iiex:helveprop",
  ];

  // Fails when a helve item is undefined, computes no views, or is not written to the dump folder.
  [Fact]
  public void The_helve_items_compute_their_views() {
    foreach (string code in Items) {
      Item item = _world.World.GetItem(new AssetLocation(code));
      Assert.True(item.Id != 0, $"{code} is not defined");
      ItemViewSet? computed = ItemViews.Compute(_world.Api, item);
      Assert.True(computed != null, $"{code} computed no views");
      ItemViewSet views = computed! with {
        Gui = item.GuiTransform,
        TpHand = item.TpHandTransform,
        Ground = item.GroundTransform,
        IdleClip =
          computed.IdleClip
          ?? item.HeldRightTpIdleAnimation
          ?? item.HeldRightReadyAnimation,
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
