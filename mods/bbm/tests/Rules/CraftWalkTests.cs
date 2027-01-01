using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>Every part of the blower made from what a player brings in: the kit holds the game's own things and
/// iiex's.</summary>
public class CraftWalkTests : LoadedTest {
  // The kit rows of iiex that no grid recipe or job puts out: a furnace's metal, a table set on another, the
  // moulds laid from a diagram and a smithed tool or key. Sorted.
  private static readonly string[] MadeInTheWorld =
  [
    "iiex:calipers-*",
    "iiex:casting-floorflask-floor-*",
    "iiex:casting-floorflask-pit-*",
    "iiex:casting-longflask-*",
    "iiex:crafting-designtable-*",
    "iiex:hearthmetal-castiron",
    "iiex:shaftkey",
  ];

  private static string Rules =>
    Path.Combine(RepoPaths.Mod("bbm"), "tests", "Rules");

  private static string Kit => Path.Combine(Rules, "craft-kit.json");

  private TestWorld Powered() {
    var power = new MechanicalPowerMod();
    World.Mods.Register(power);
    power.Start(World.Api);
    return World;
  }

  [Fact]
  public void Every_part_of_every_stage_is_made_from_what_a_player_brings() {
    TestWorld world = Powered();

    CraftWalk.Result result = CraftWalk.Run(world, "bbm", Kit, null);

    Assert.True(result.Findings.Count == 0, result.ToString());
  }

  [Fact]
  public void Every_kit_row_of_iiex_is_something_iiex_makes() {
    TestWorld world = Powered();
    AssetLocation[] made =
    [
      .. world
        .World.GridRecipes.Select(r => r.Output?.Code)
        .OfType<AssetLocation>(),
      .. JobRegistry
        .Shared.Machines.SelectMany(m => JobRegistry.Shared.JobsOf(m.Key))
        .SelectMany(j => j.Outputs)
        .Select(o => new AssetLocation(o.Code)),
    ];
    Dictionary<string, JToken?> rows = JObject
      .Parse(File.ReadAllText(Kit))
      .Properties()
      .ToDictionary(p => p.Name, p => (JToken?)p.Value);

    string[] unmade =
    [
      .. rows
        .Keys.Where(row =>
          !row.StartsWith("game:", StringComparison.Ordinal)
          && !made.Any(code => WildcardUtil.Match(new AssetLocation(row), code))
        )
        .Order(StringComparer.Ordinal),
    ];

    Assert.Equal(MadeInTheWorld, unmade);
  }
}
