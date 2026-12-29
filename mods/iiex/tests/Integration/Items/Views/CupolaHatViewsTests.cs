using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola cap's views, dumped for extools' <c>item-views</c> when <c>EX_ITEM_VIEWS</c> names a
/// folder.</summary>
[Collection(SharedIiex.Name)]
public class CupolaHatViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  // Fails when a view gate or rule finds the cap failing: its grip off the hand (G8) or its rim under the ground (G9).
  [Fact]
  public void The_cupola_cap_passes_every_view_gate() {
    Item item = _world.World.GetItem(new AssetLocation("iiex:cupolahat"));
    Assert.True(item.Id != 0, "iiex:cupolahat is not defined");
    ViewGroup group = ViewGates.GroupOf(_world, item)!;

    ItemViewSet views = ItemViews.Compute(_world.Api, item)! with {
      Gui = item.GuiTransform,
      TpHand = item.TpHandTransform,
      Ground = item.GroundTransform,
    };
    string? path = ViewDump.Write(_world, "", "iiex:cupolahat", item, views);
    Assert.True(
      path != null
        || Environment.GetEnvironmentVariable(ViewDump.DefaultVariable)
          is not { Length: > 0 },
      "iiex:cupolahat was not written"
    );

    IEnumerable<GateReading> readings = ViewGates
      .Readings(ViewBands.Embedded, group, ViewGates.Measure(_world, group))
      .Concat(ViewGates.Rules(_world, group));
    Assert.Empty(
      readings.Where(r => !r.Pass).Select(r => $"{r.Name} {r.Detail}")
    );
  }
}
