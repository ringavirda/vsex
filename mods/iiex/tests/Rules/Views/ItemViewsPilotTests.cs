using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The pilot collectibles' computed views, dumped for extools' <c>item-views</c> when
/// <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class ItemViewsPilotTests(SharedIiex shared) {
  private const string Stage = "iiex:stock-bloom@bloom/MerchantBar";

  private readonly TestWorld _world = shared.World;

  private static readonly string[] Items =
  [
    "iiex:tool-paddle",
    "iiex:tool-rabble",
    "iiex:stock-bloom",
    "iiex:stock-pile4",
    "iiex:stock-bloompile2",
    "iiex:stock-bloompilerod",
    "iiex:stock-bloompile4",
    "iiex:rivet",
    "iiex:bolt",
    "iiex:boltblank",
    "iiex:screwplate-iron",
    "iiex:screwplate-meteoriciron",
    "iiex:screwplate-steel",
    "iiex:threaddie-iron",
    "iiex:threaddie-meteoriciron",
    "iiex:threaddie-steel",
    "iiex:trowel-iron",
    "iiex:handdrill-iron",
    "iiex:nailcutters",
    "iiex:linegear-11-main",
    "iiex:lever",
    "iiex:link",
    "iiex:pullhook",
    "iiex:rackbar",
    "iiex:crankhandle",
    "iiex:filebit-iron",
    "iiex:scraperbit-iron",
    "iiex:trowelblade",
    "iiex:rollingmill-screwkey",
    "iiex:cast-drillpress-tie",
    "iiex:cast-drillpress-head",
    "iiex:cast-drillpress-table",
    "iiex:cast-drillpress-headfittings",
    "iiex:cast-drillpress-brackets",
    "iiex:cast-drillpress-sleeve",
    "iiex:cast-drillpress-headcone",
    "iiex:cast-drillpress-basecone",
  ];

  private static readonly string[] Fasteners =
  [
    "iiex:bolt",
    "iiex:rivet",
    "iiex:boltblank",
    "iiex:shaftkey",
    "iiex:linegear-11-main",
    "iiex:screwplate-iron",
    "iiex:screwplate-meteoriciron",
    "iiex:screwplate-steel",
    "iiex:rollingmill-screwblank",
    "iiex:rollingmill-screwkey",
    "iiex:rollingmill-nutplateblank",
    "iiex:rollingmill-nutplate",
    "iiex:rollingmill-screwboxblank",
    "iiex:rollingmill-screwboxblank-threaded",
    "iiex:rollingmill-screwbox",
    "iiex:rollingmill-screw",
    "iiex:rollingmill-chock",
    "iiex:rollingmill-safetycap",
    "iiex:pipecap-cast",
    "iiex:pipecap-riveted",
    "iiex:threaddie-iron",
    "iiex:threaddie-meteoriciron",
    "iiex:threaddie-steel",
    "iiex:trowel-iron",
    "iiex:handdrill-iron",
  ];

  private const string GateVariable = "IIEX_FASTENER_VIEW_GATES";

  private static readonly string[] Blocks =
  [
    "iiex:furnace-puddlinghearth-n",
    "iiex:furnace-puddlingfirebox-n",
    "iiex:furnace-puddlingroof-n",
  ];

  private CollectibleObject Collectible(string code) =>
    Blocks.Contains(code)
      ? _world.World.GetBlock(new AssetLocation(code))
      : _world.World.GetItem(new AssetLocation(code));

  private static CompositeShape StageShape() =>
    new() {
      Base = new AssetLocation("iiex:forming/bloom"),
      SelectiveElements = ["MerchantBar/*"],
    };

  // Fails when ItemViews.Compute's shape resolution returns null for a block: the blocks come back with no views.
  [Fact]
  public void Pilot_collectibles_compute_their_views() {
    foreach (string code in Items.Concat(Blocks)) {
      CollectibleObject collectible = Collectible(code);
      Assert.True(collectible.Id != 0, $"{code} is not defined");
      ItemViewSet? views = ItemViews.Compute(_world.Api, collectible);
      Assert.True(views != null, $"{code} computed no views");
      string? path = ViewDump.Write(_world, "", code, collectible, views!);
      Assert.True(
        path != null
          || Environment.GetEnvironmentVariable(ViewDump.DefaultVariable)
            is not { Length: > 0 },
        $"{code} was not written"
      );
    }

    ItemViewSet stage = ItemViews.Compute(
      _world.Api,
      StageShape(),
      ItemViewKind.Longtool
    );
    var textures = new Dictionary<string, AssetLocation> {
      ["iron5"] = new("game:block/metal/sheet-plain/iron5"),
    };
    ViewDump.Write(_world, "", Stage, StageShape(), textures, stage);
  }

  // Fails when a fastener's shape or kind leaves a view gate failing: a screw plate drawn as a bar, or a bolt or
  // rivet out of its pile band.
  [Fact]
  public void The_fasteners_pass_every_view_gate() {
    string dir = Path.Combine(
      Path.GetTempPath(),
      "iiex_views_" + Guid.NewGuid().ToString("N")
    );
    Environment.SetEnvironmentVariable(GateVariable, dir);
    try {
      var failing = new List<string>();
      foreach (string code in Fasteners) {
        CollectibleObject collectible = Collectible(code);
        ItemViewSet views = ItemViews.Compute(_world.Api, collectible)!;
        string path = ViewDump.Write(
          _world,
          "",
          code,
          collectible,
          views,
          GateVariable
        )!;
        JObject dump = JObject.Parse(File.ReadAllText(path));
        Assert.True(
          ((JArray)dump["computed"]!).Count == 0,
          $"{code} ships a transform the gated views do not carry"
        );
        JArray gates = (JArray)dump["gates"]!;
        Assert.NotEmpty(gates);
        failing.AddRange(
          gates
            .Where(g => (bool?)g["pass"] != true)
            .Where(g =>
              !KnownViewFindings.Lists(
                code.StartsWith("iiex:screwplate-") ? "iiex:screwplate-iron"
                  : code.StartsWith("iiex:threaddie-") ? "iiex:threaddie-iron"
                  : code,
                (string)g["gate"]!,
                (string)g["name"]!
              )
            )
            .Select(g => $"{code} {g["gate"]} {g["name"]} {g["value"]}")
        );
      }

      Assert.Empty(failing);
    } finally {
      Environment.SetEnvironmentVariable(GateVariable, null);
      if (Directory.Exists(dir))
        Directory.Delete(dir, true);
    }
  }
}
