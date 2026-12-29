using System;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The vice set's and the fitter's kit's computed views, dumped for extools' <c>item-views</c> when
/// <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class ViceViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private static readonly string[] Items =
  [
    "iiex:viceleg-fixed",
    "iiex:viceleg-hinged",
    "iiex:vicejaw",
    "iiex:vicescrew",
    "iiex:vicescrewblank",
    "iiex:vicespring",
    "iiex:legvice",
    "iiex:file-iron",
    "iiex:file-steel",
    "iiex:scraper-iron",
    "iiex:scraper-steel",
    "iiex:calipers-iron",
    "iiex:calipers-meteoriciron",
  ];

  private static readonly string[] Tipped =
  [
    "iiex:file-iron",
    "iiex:file-steel",
    "iiex:scraper-iron",
    "iiex:scraper-steel",
    "iiex:calipers-iron",
    "iiex:calipers-meteoriciron",
  ];

  private const string DumpVariable = "IIEX_TEST_VICE_VIEW_DUMP";

  // Fails when a file, scraper or calipers item loses its declared tip, the input of the G14 hand.tip rule, which
  // the dump's banded gates do not carry.
  [Fact]
  public void The_kit_items_declare_the_G14_tip() {
    foreach (string code in Tipped) {
      CollectibleObject item = _world.World.GetItem(new AssetLocation(code));
      Assert.Equal("+x", item.Attributes?["itemViews"]?["tip"]?.AsString());
    }
  }

  // Fails when the leg vice loses its tip at the jaw end (+y of its drawn shape), which holds it by the leg.
  [Fact]
  public void The_leg_vice_declares_its_tip_at_the_jaws() {
    CollectibleObject item = _world.World.GetItem(
      new AssetLocation("iiex:legvice")
    );
    Assert.Equal("+y", item.Attributes?["itemViews"]?["tip"]?.AsString());
  }

  // Fails when a kit item is held with its expected tip end below the G14 bound or its grip outside the handle half (flip the leg vice's tip).
  [Fact]
  public void The_tipped_kit_items_pass_the_G14_reading_of_the_dump() {
    string folder = Path.Combine(
      Path.GetTempPath(),
      "iiex-vice-views-" + Guid.NewGuid().ToString("N")
    );
    Environment.SetEnvironmentVariable(DumpVariable, folder);
    try {
      var failures = new System.Collections.Generic.List<string>();
      foreach (string code in Tipped.Append("iiex:legvice")) {
        CollectibleObject item = _world.World.GetItem(new AssetLocation(code));
        JToken declared = item.Attributes!.Token["itemViews"]!;
        JToken? kept = declared["tip"];
        ItemViewSet views = ItemViews.Compute(_world.Api, item)! with {
          Gui = item.GuiTransform,
          TpHand = item.TpHandTransform,
          Ground = item.GroundTransform,
        };
        string path;
        declared["tip"] = code == "iiex:legvice" ? "+y" : "+x";
        try {
          path = ViewDump.Write(_world, "", code, item, views, DumpVariable)!;
        } finally {
          declared["tip"] = kept;
        }
        JToken? g14 = JObject.Parse(File.ReadAllText(path))[
          "gates"
        ]!.FirstOrDefault(g => (string?)g["gate"] == "G14");
        if (g14 == null)
          failures.Add($"{code} has no G14 reading");
        else if (!(bool)g14["pass"]!)
          failures.Add(
            $"{code} G14 tip at {(double)g14["value"]!:0.0} degrees, bound {(string?)g14["min"]}"
          );
      }
      Assert.True(failures.Count == 0, string.Join("\n", failures));
    } finally {
      Environment.SetEnvironmentVariable(DumpVariable, null);
      if (Directory.Exists(folder))
        Directory.Delete(folder, true);
    }
  }

  // Fails when one of the vice or kit items is undefined, computes no views, or is not written to the dump folder.
  [Fact]
  public void The_vice_and_kit_items_compute_their_views() {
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
