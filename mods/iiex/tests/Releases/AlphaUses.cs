using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Tests;

/// <summary>Which codes of a loaded world something takes, and the codes nothing has to take.</summary>
internal static class AlphaUses {
  private const string Domain = "iiex";

  // A pit takes any diagram in its declaration, but is dug only under a flask's or the sand bed's.
  private const string AnyDiagram = Domain + ":diagram-*";

  // Every casting is scrap, so that role is no use.
  private static readonly string[] Roles = ["flux", "fuel", "ironore"];

  /// <summary>The codes that are ends in themselves, as code wildcards without the domain, in groups of one
  /// reason. A part, a blank, a casting or any other stage of something else does not belong here.</summary>
  internal static readonly (string Reason, string[] Codes)[] Ends =
  [
    (
      "a machine or a station, worked where it stands",
      [
        "castanvil-*",
        "chargingbox",
        "chargingbox-placed-*",
        "crafting-workbench-*",
        "forming-bellyhelve-*",
        "forming-nailcuttermirror-*",
        "forming-shearmirror-*",
        "furnace-hollowfire-*",
        "furnace-puddlingtop-*",
        "furnace-twintubblower-*",
        "furnace-twintubblowermirror-*",
        "molten-ladle-*",
        "molten-ladlesupport-*",
      ]
    ),
    (
      "power: a wheel, a drive, a shaft or what is keyed on one",
      [
        "bevelgear",
        "linegear-*-main",
        "mpenergy-bevel-*",
        "mpenergy-breastwheel-normal-*",
        "mpenergy-breastwheelmirror-normal-*",
        "mpenergy-disengagingcoupling-*",
        "mpenergy-flywheel-normal-*",
        "mpenergy-shaft-*",
        "mpenergy-takeoff-*",
        "pulley-*-main",
      ]
    ),
    (
      "a building block",
      [
        "binder-*",
        "castiron-beam-*",
        "castiron-bracket-*",
        "castiron-column-*",
        "castiron-floor-*",
        "castiron-gratestairs-*",
        "castiron-rakingrailing-*",
        "castiron-stairs-*",
        "castiron-wallbox-*",
        "castiron-wallboxmain-*",
        "castrailing-raking",
        "hoopedbrick-*",
        "slag-brickslab-*",
        "slag-brickstairs-*",
        "slag-path-*",
        "slag-pathslab-*",
        "slag-pathstairs-*",
        "woodenaxlewall-*",
      ]
    ),
    (
      "a channel, a pipe or its fitting",
      ["molten-canal-*", "pipe-cast-*", "pipe-riveted-*", "pipecap-*"]
    ),
    (
      "a tool in the hand",
      [
        "calipers-*",
        "file-*",
        "handdrill-*",
        "molten-shankladle-*-dried-*",
        "scraper-*",
        "tool-paddle",
        "tool-rabble",
        "trowel-*",
      ]
    ),
    (
      "fitted by hand to a machine that stands, and worn there",
      [
        "anvilface-*",
        "anvilkey",
        "machinecutter-*",
        "machinedrill-*",
        "rollset-*",
        "shearblade-*",
      ]
    ),
    (
      "spent by hand on a block: fettle on a puddling bed, powdered slag on farmland",
      ["powderedslag", "puddlingfettle"]
    ),
    ("aimed at a dug pit", ["diagram-molten-sandbed"]),
    ("put by hand on a course of a furnace part", ["band-thin"]),
    (
      "metal that only melts again",
      [
        "cuttings-*",
        "ingot-castiron",
        "ingot-pigiron",
        "metalbit-castiron",
        "metalbit-decarburizediron",
        "metalbit-pigiron",
        "metalchunk-decarburizediron",
        "metalchunk-pigiron",
        "metallump-decarburizediron",
        "metallump-pigiron",
      ]
    ),
    (
      "work under way, taken up again by the helve or the rolls that it came from",
      [
        "pigworkitem-*",
        "shingleworkitem-*",
        "stock-bloompile*",
        "stock-merchantbar",
        "stock-platebar",
      ]
    ),
    (
      "stands in the world and is never held: ore in the ground, metal run out on it",
      ["crackedore-*", "looseore-*", "moltenpuddle", "seamore-*", "slagheap"]
    ),
  ];

  /// <summary>The <c>iiex:</c> codes of <paramref name="world"/> that a recipe, a job, a declared product, a
  /// construction stage, another block's structure, a process text edge, a crusher, a quern, a material role
  /// other than scrap, a shaft top, which takes its cap by hand, or the railing cell, which takes the railing
  /// parts by placement, takes. A block's own
  /// construction does not count, nor a grid recipe that gives back what every way of making the code takes.</summary>
  /// <param name="world">A world with its recipes loaded and <see cref="ProcessText.Shared"/> built.</param>
  internal static HashSet<string> Taken(TestWorld world) {
    CollectibleObject[] all =
    [
      .. world.World.Collectibles.Where(c => c?.Code != null),
    ];
    List<(string Kind, string Output, HashSet<string> Takes)> edges = [];
    foreach (string domain in new[] { Domain, "game" })
      foreach (WalkEdge edge in CraftWalkEdges.Read(world, domain, all))
        edges.Add(
          (
            edge.Kind,
            Placed(edge.Output),
            [
              .. edge
              .Needs.Where(n => n.Label != AnyDiagram)
              .SelectMany(n => n.Codes)
              .Select(Placed),
            ]
          )
        );
    var cache = new Dictionary<string, WalkNeed>(StringComparer.Ordinal);
    foreach (GridRecipe recipe in world.World.GridRecipes)
      if (
        recipe.Output?.ResolvedItemStack?.Collectible.Code is { } made
        && made.Domain != Domain
      )
        edges.Add(
          (
            "grid",
            made.ToString(),
            [
              .. recipe
                .ResolvedIngredients.OfType<CraftingRecipeIngredient>()
                .SelectMany(i => CraftWalkEdges.Need(i, all, cache).Codes),
            ]
          )
        );

    ILookup<string, HashSet<string>> makers = edges.ToLookup(
      e => e.Output,
      e => e.Takes
    );
    bool GivesBack(string code, string output) =>
      makers.Contains(code)
      && makers[code].All(takes => takes.Contains(output));

    HashSet<string> taken = [];
    foreach ((string kind, string output, HashSet<string> takes) in edges)
      taken.UnionWith(
        takes.Where(c =>
          c != output && !(kind == "grid" && GivesBack(c, output))
        )
      );
    taken.UnionWith(
      ProcessText
        .Shared.Edges.Where(e =>
          e.Input != e.Output && !GivesBack(e.Input, e.Output)
        )
        .Select(e => e.Input)
    );
    foreach (CollectibleObject c in all)
      if (
        c.GrindingProps?.GroundStack != null
        || c.CrushingProps?.CrushedStack != null
        || Roles.Any(r => MaterialRoleRegistry.IsRole(r, c.Code))
      )
        taken.Add(c.Code.ToString());
    foreach (Block block in world.World.Blocks)
      if (
        block?.Code != null
        && block.Attributes?["multiblockStructure"].Token is JToken structure
      )
        foreach (
          JProperty cell in structure["blockNumbers"]!.OfType<JProperty>()
        )
          taken.UnionWith(
            all.Where(c =>
                c.Code != block.Code
                && WildcardUtil.Match(new AssetLocation(cell.Name), c.Code)
              )
              .Select(c => c.Code.ToString())
          );
    foreach (Block block in world.World.Blocks)
      if (block is BlockShaftTop { CapCode: { } cap })
        taken.Add(cap);
    foreach (CollectibleObject c in all)
      if (c is ItemRailingPart || c is BlockCastIronRailing)
        taken.Add(c.Code.ToString());
    HashSet<string> sides = [.. taken.Select(AnySide)];
    return
    [
      .. all.Select(c => c.Code.ToString())
        .Where(c => sides.Contains(AnySide(c))),
    ];
  }

  // A recipe or a structure names one side of a block that turns.
  private static string AnySide(string code) => Side.Replace(code, "-*");

  private static readonly Regex Side = new(
    "-(n|e|s|w|ns|we|ud|north|east|south|west)(?=-|$)"
  );

  // The walk names a placed frame by its block with a prefix.
  private static string Placed(string code) =>
    code.StartsWith("core:", StringComparison.Ordinal) ? code[5..] : code;
}
