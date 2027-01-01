using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The wiki's route and value files are what the tree writes, with no way that goes through a station iiex
/// has not released and none that makes an iiex thing, whose ways are on iiex's pages.</summary>
public class WikiRoutesGuards : LoadedTest {
  private const string Mod = "bbm";

  // Fails when a file the wiki reads differs from what the tree writes (mutant: a drive constant of the machine
  // changed).
  [Fact]
  public void The_committed_files_are_what_the_tree_writes() {
    Assert.Null(
      WikiRoutesExport.Check(
        WikiRoutesExport.PathOf(Mod, "routes.json"),
        Routes()
      )
    );
    Assert.Null(
      WikiRoutesExport.Check(
        WikiRoutesExport.PathOf(Mod, "values.json"),
        Values()
      )
    );
  }

  private JObject Routes() {
    World.ReceiveRecipes();
    Dictionary<string, string> lang = Lang();
    JObject routes = WikiRoutesExport.Build(
      World.World,
      Mod,
      code =>
        World
          .World.GetBlock(new AssetLocation(code))
          ?.GetBehavior<BlockBehaviorExSideChoice>()
          is { IsMirrored: true },
      edge => PourHeat(World.World, edge),
      code => NameOf(lang, code)
    );
    var steps = (JArray)routes["steps"]!;
    foreach (
      JToken step in steps
        .Where(s =>
          ((string)s["makes"]!["code"]!).StartsWith(
            "iiex:",
            StringComparison.Ordinal
          ) || ((string?)s["station"] is { } station && IsLater(station))
        )
        .ToArray()
    )
      step.Remove();
    Premise.NotEmpty(steps, "wiki route steps");
    return routes;
  }

  private static bool IsLater(string code) =>
    IiexReleases.LaterCodes.Any(w =>
      WildcardUtil.Match(new AssetLocation("iiex", w), new AssetLocation(code))
    );

  private static int? PourHeat(IWorldAccessor world, BillEdge edge) =>
    edge.Source != "iiex:casting"
      ? null
      : edge
        .Inputs.Where(i => i.Use == BillUse.Kept)
        .SelectMany(i =>
          CastingWork.SpecsOf(
            (CollectibleObject?)world.GetItem(new AssetLocation(i.Code))
              ?? world.GetBlock(new AssetLocation(i.Code))
          )
        )
        .Select(s => (int?)s.MinPourTemp)
        .FirstOrDefault(t => t > 0);

  private static Dictionary<string, string> Lang() {
    var lang = new Dictionary<string, string>();
    string install = VsAssemblyResolver.InstallPath!;
    foreach (
      string file in new[]
      {
        Path.Combine(install, "assets", "survival", "lang", "en.json"),
        Path.Combine(install, "assets", "game", "lang", "en.json"),
        Path.Combine(RepoPaths.Assets("exlib"), "lang", "en.json"),
        Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json"),
        Path.Combine(RepoPaths.Assets(Mod), "lang", "en.json"),
      }.Where(File.Exists)
    )
      foreach (JProperty p in JObject.Parse(File.ReadAllText(file)).Properties())
        lang[p.Name] = (string)p.Value!;
    return lang;
  }

  private static string? NameOf(Dictionary<string, string> lang, string code) {
    string path = new AssetLocation(code).Path;
    foreach (string prefix in new[] { "item", "block" }) {
      if (lang.TryGetValue($"{prefix}-{path}", out string? exact))
        return exact;
      string head = prefix + "-";
      foreach ((string key, string value) in lang)
        if (
          key.StartsWith(head, StringComparison.Ordinal)
          && key.Contains('*')
          && WildcardUtil.Match(key[head.Length..], path)
        )
          return value;
    }
    return null;
  }

  private static double Drive(string name) =>
    Convert.ToDouble(
      typeof(BlockEntityBaggeBlower)
        .GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!
        .GetRawConstantValue()
    );

  private static JObject Values() {
    double litresPerRadian = Drive("LitresPerRadian");
    double ceiling = Drive("CeilingKPa");
    double fullAir = litresPerRadian * Drive("FullRadPerSecond");
    var iiex = new IiexConfig();
    return new JObject {
      ["values"] = new JObject {
        ["BfBlastNeedCharcoal"] = Math.Round(iiex.BfBlastNeedCharcoal),
        ["BfBlastNeedCoke"] = Math.Round(iiex.BfBlastNeedCoke),
        ["BlowerAirOnCoke"] = Math.Round(
          BlastOperatingPoint.CapacityM3s(
            iiex.BfBlastDemandKCoke,
            (float)ceiling
          ) * 1000
        ),
        ["BlowerAirAtFullSpeed"] = Math.Round(fullAir),
        ["BlowerCeilingKPa"] = Math.Round(ceiling, 1),
        ["BlowerTorqueAtCeilingNm"] = Math.Round(
          ceiling * litresPerRadian / Drive("Efficiency")
        ),
        // A fraction of full speed.
        ["BlowerSpeedForCharcoal"] = Math.Round(
          iiex.BfBlastNeedCharcoal / fullAir,
          2
        ),
      },
    };
  }
}
