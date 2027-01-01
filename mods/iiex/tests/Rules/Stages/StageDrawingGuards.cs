using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every stage of an iiex construction names elements of the block's shape, and every element of the shape is
/// named by a stage, or both are listed here with what draws them instead.</summary>
public class StageDrawingGuards {
  private const string ColdBlastHearth =
    "ColdBlastHearthLayout.DrawnElements draws the tuyere and nozzle of the metal paid, a stopped tap, a course's band "
    + "and the lined form of a course";
  private const string CupolaHearth =
    "CupolaHearthLayout.DrawnElements draws the tuyere of the metal paid, a stopped tap, a course's hoops, bands and "
    + "round form, and the lined form of a course";
  private const string CupolaTop =
    "BlockCupolaTop.DrawnGroups draws a course's lining, its hoops and bands, the form they give it and the further "
    + "courses";
  private const string PuddlingHearth =
    "PuddlingHearthLayout.ElementsFor draws the charge, the bath, the canal, the plug and the lined "
    + "form of a course";
  private const string PuddlingFirebox =
    "BlockEntityPuddlingFirebox.ElementsFor draws the coke and the lined form of a course";
  private const string Bench =
    "BlockEntityFastenerBench.ShownGroups draws the piece, the fitted tool and the tray's fill";
  private const string FireAnchor =
    "an anchor with no face, its place written in HollowFireMesh";
  private const string HeldToolSwarf =
    "BlockEntityHeldTool.Drawn adds the swarf, HiddenElements hides what is not cut yet";
  private const string LedgerBlock =
    "the table with a book on it is the ledger block, which draws both";
  private const string DesignTable =
    "BlockEntityDesignTable.Compose draws the papers, scrolls and charcoal it holds";
  private const string Ladle =
    "BlockEntityLadle.DrawnElements draws the bath, its cover and a launder toward each support";

  /// <summary>Stages that add no element, by definition and stage, with the reason.</summary>
  private static readonly Dictionary<string, string> Undrawn = new() {
    ["casting/longflask stage cope"] =
      "the cope's castings are drawn at the gear stage, which hangs them",
    ["forming/drillingpress stage belt"] =
      "BlockEntityDrillingPress.SyncStrap draws the belt between its pulleys",
    ["furnace/coldblasthearth stage *-nozzle"] = ColdBlastHearth,
    ["furnace/coldblasthearth stage *-tuyere"] = ColdBlastHearth,
    ["furnace/cupolahearth stage *-tuyere"] = CupolaHearth,
    ["furnace/puddlingroof stage strike"] = "the stage takes the centring away",
  };

  /// <summary>Elements no stage names, by definition and path, with what draws them or why nothing does. A path
  /// ending in <c>*</c> stands for every one that starts with it.</summary>
  private static readonly Dictionary<string, string> Unstaged = new() {
    ["boiler/cornish Sv*"] =
      "BlockEntityBoiler.DrawnElements draws the safety valve or its blank",
    ["crafting/designtable Charcoal"] = DesignTable,
    ["crafting/designtable Paper*"] = DesignTable,
    ["crafting/designtable Scrolls"] = DesignTable,
    ["crafting/ledger Charcoal"] =
      "BlockEntityLedger.Compose draws the charcoal laid on it",
    ["crafting/officetable Book"] = LedgerBlock,
    ["crafting/officetable Charcoal"] = LedgerBlock,
    ["crafting/workbench Work*"] =
      "a size mark drawn by nothing: BenchDrawing draws the work from its item",
    ["forming/*cutter* PieceInWork"] = Bench,
    ["forming/riveter Piece*"] = Bench,
    ["forming/boltcutter Thread*"] = Bench,
    ["forming/riveter Die*"] = Bench,
    ["forming/nailcutter* CutterGroup/Cutter/Cutter*"] = Bench,
    ["forming/nailcutter* MachineCasing/Cube29/Cube78/BedKnife"] = Bench,
    ["forming/boltcutter Tray/Bin*"] = Bench,
    ["forming/nailcutter* NailTray/Box/Bin*"] = Bench,
    ["forming/riveter Tray/*"] = Bench,
    ["forming/*lathe* ChipPile*"] =
      "BlockEntityLathe.Drawn adds the swarf, HiddenElements hides what is not cut yet",
    ["forming/drillingpress ChipPile*"] = HeldToolSwarf,
    ["forming/shaper* ChipPile*"] = HeldToolSwarf,
    ["forming/rollingmill Rollers*"] =
      "RollingMillLayout.ElementsFor draws the fitted roll set",
    ["furnace/coldblasthearth *ClayPlug"] = ColdBlastHearth,
    ["furnace/coldblasthearth Stage3/Tuyere*"] = ColdBlastHearth,
    ["furnace/coldblasthearth Stage4"] = ColdBlastHearth,
    ["furnace/coldblasthearth Band*"] = ColdBlastHearth,
    ["furnace/coldblasthearth Lined*"] = ColdBlastHearth,
    ["furnace/cupolahearth *ClayPlug"] = CupolaHearth,
    ["furnace/cupolahearth Stage6/Tuyere*"] = CupolaHearth,
    ["furnace/cupolahearth Band*"] = CupolaHearth,
    ["furnace/cupolahearth *Round*"] = CupolaHearth,
    ["furnace/cupolahearth Stage8"] = CupolaHearth,
    ["furnace/cupolahearth Lined*"] = CupolaHearth,
    ["furnace/cupolatop Band*"] = CupolaTop,
    ["furnace/cupolatop Lined*"] = CupolaTop,
    ["furnace/cupolatop Round*"] = CupolaTop,
    ["furnace/cupolatop Square*"] = CupolaTop,
    ["furnace/cupolatop Taper*"] = CupolaTop,
    ["furnace/cupolatop Y*Hoops"] = CupolaTop,
    ["furnace/hollowfire Coke"] =
      "HollowFireMesh.CokeGroup names the coke BlockEntityHollowFire.RefreshStock draws",
    ["furnace/hollowfire Bed"] = FireAnchor,
    ["furnace/hollowfire Bellows"] =
      "an anchor with no face, its place written in HollowFireLayout",
    ["furnace/hollowfire Flame"] = FireAnchor,
    ["furnace/hollowfire Leak"] = FireAnchor,
    ["furnace/puddlingfirebox Coke"] = PuddlingFirebox,
    ["furnace/puddlingfirebox Lined*"] = PuddlingFirebox,
    ["furnace/puddlinghearth Balls"] = PuddlingHearth,
    ["furnace/puddlinghearth Bath"] = PuddlingHearth,
    ["furnace/puddlinghearth Boil"] = PuddlingHearth,
    ["furnace/puddlinghearth Chunks"] = PuddlingHearth,
    ["furnace/puddlinghearth ClayPlug"] = PuddlingHearth,
    ["furnace/puddlinghearth Fettle"] = PuddlingHearth,
    ["furnace/puddlinghearth Lined*"] = PuddlingHearth,
    ["furnace/puddlinghearth Nature"] = PuddlingHearth,
    ["furnace/puddlinghearth Pigs"] = PuddlingHearth,
    ["furnace/puddlinghearth Skin"] = PuddlingHearth,
    ["furnace/puddlinghearth TapCanal"] = PuddlingHearth,
    ["furnace/puddlinghearth Tools"] =
      "BlockEntityPuddlingFurnace composes the tools, HiddenTools hides the one not in hand",
    ["molten/ladle Launder*"] = Ladle,
    ["molten/ladle VesselLining/Bath*"] = Ladle,
    ["molten/ladlesupport End"] =
      "BlockEntityLadleSupport.StopMesh draws the stop of a closed end",
    ["mpenergy/breastwheel* Water"] =
      "BreastWheelWaterMesh draws the water on the wheel",
    ["mpenergy/flywheel* AxleShaft/*Lip*"] =
      "the half of the lip the mating shaft end has, drawn by nothing here",
  };

  // Fails when the nail cutter's layout, or any other construction, drops the elements of a stage, or a shape
  // gains a group nothing names.
  [Fact]
  public void Every_stage_and_every_shape_element_is_drawn() {
    var findings = new List<string>();
    int judged = 0;
    foreach (
      ExBlockDef def in DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExBlockDef>()
    ) {
      JObject json = DefinitionLayouts.Resolved(def);
      string name = DefinitionGoldens
        .RelativePath(def)
        .Replace("iiex/blocktypes/", "")
        .Replace(".json", "");
      foreach ((JArray stages, JObject shape) in Constructions(json)) {
        judged++;
        findings.AddRange(Findings(name, stages, shape));
      }
    }
    string[] known = [.. Undrawn.Keys, .. Unstaged.Keys];
    string[] found = [.. MirrorTwins.Shared(findings).Distinct()];

    Assert.True(judged >= 40, $"the law judged {judged} constructions");
    Assert.True(
      !found.Any(f => !known.Any(k => WildcardUtil.Match(k, f))),
      "drawn by no stage:\n"
        + string.Join(
          "\n",
          found.Where(f => !known.Any(k => WildcardUtil.Match(k, f)))
        )
    );
    Assert.Empty(known.Where(k => !found.Any(f => WildcardUtil.Match(k, f))));
  }

  // Fails when Findings passes a stage that adds nothing, a group no stage names, or a child left out of a group
  // named by its other child.
  [Fact]
  [PlantedDefect(typeof(StageDrawingGuards), nameof(Findings))]
  public void An_undrawn_stage_and_an_unnamed_element_are_found() =>
    Assert.Equal(
      ["a stage second", "a B/B2", "a C"],
      Findings(
        "a",
        JArray.Parse(
          """
          [{"name": "first", "addElements": ["A", "B/B1/*"]}, {"name": "second"}]
          """
        ),
        JObject.Parse(
          """
          {"elements": [
            {"name": "A", "children": [{"name": "A1"}]},
            {"name": "B", "children": [{"name": "B1"}, {"name": "B2"}]},
            {"name": "C", "children": [{"name": "C1"}]}
          ]}
          """
        )
      )
    );

  /// <summary>The stages of <paramref name="stages"/> that add no element, then the topmost elements of
  /// <paramref name="shape"/> no stage names, each after <paramref name="name"/> and a space.</summary>
  public static List<string> Findings(string name, JArray stages, JObject shape) {
    HashSet<string> named =
    [
      .. stages
        .SelectMany(s => s["addElements"] ?? new JArray())
        .Select(e => ((string)e!).Replace("/*", "")),
    ];
    return
    [
      .. stages
        .Where(s => s["addElements"] is not JArray { Count: > 0 })
        .Select(s => $"{name} stage {(string?)s["name"]}"),
      .. Unnamed(shape["elements"], "", named).Select(e => $"{name} {e}"),
    ];
  }

  private static IEnumerable<string> Unnamed(
    JToken? elements,
    string parent,
    HashSet<string> named
  ) =>
    (elements ?? new JArray()).SelectMany(e => {
      string path = parent + (string)e["name"]!;
      return named.Contains(path) ? []
        : named.Any(n => n.StartsWith(path + "/", StringComparison.Ordinal))
          ? Unnamed(e["children"], path + "/", named)
        : [path];
    });

  // Each construction of a definition with each shape it is drawn from; a construction by type takes the shapes of its
  // own key.
  private static IEnumerable<(JArray Stages, JObject Shape)> Constructions(
    JObject json
  ) {
    var byType = (JObject?)(json["shapebytype"] ?? json["shapeByType"]);
    IEnumerable<(string Key, JToken Behaviors)> held = json[
      "entityBehaviorsByType"
    ]
      is JObject types
      ? types.Properties().Select(p => (p.Name, p.Value))
      : [("*", json["entityBehaviors"] ?? new JArray())];
    foreach ((string key, JToken behaviors) in held) {
      if (
        behaviors
          .FirstOrDefault(b =>
            (string?)b["name"] == nameof(ExRightClickConstructable)
          )
          ?["properties"]?["stages"]
        is not JArray stages
      )
        continue;
      stages =
      [
        .. stages,
        .. stages.Parent!.Parent!.SelectTokens("refits[*].stages[*]"),
      ];
      IEnumerable<JToken?> shapes =
        byType == null
          ? [json["shape"]]
          : byType
            .Properties()
            .Where(p =>
              WildcardUtil.Match(key, p.Name) || WildcardUtil.Match(p.Name, key)
            )
            .Select(p => (JToken?)p.Value);
      foreach (
        string path in Premise.NotEmpty(
          shapes.Select(s => (string)s!["base"]!).Distinct().ToList(),
          $"shapes of {(string?)json["code"]} {key}"
        )
      )
        yield return (stages, ShapeOf(path));
    }
  }

  private static JObject ShapeOf(string path) {
    var at = new AssetLocation(path);
    return JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod(at.Domain),
          "assets",
          at.Domain,
          "shapes",
          at.Path + ".json"
        )
      )
    );
  }
}
