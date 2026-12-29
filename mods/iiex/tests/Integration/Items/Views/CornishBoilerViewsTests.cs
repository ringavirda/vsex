using System;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The Cornish boiler's northern boiler item as the player holds it, dumped for extools' <c>item-views</c>
/// when <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class CornishBoilerViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  // Fails when the boiler's item is undefined, computes no views, or is not written to the dump folder.
  [Fact]
  public void The_boiler_item_computes_its_views() {
    const string code = "iiex:boilercornish-n";
    CollectibleObject item = _world.World.GetBlock(new AssetLocation(code));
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
