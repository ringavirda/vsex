using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The withheld groups against the release marks: every withheld code and page belongs to a listed
/// group, and the mod description names every group.</summary>
public class AlphaChapterTests {
  private const string Domain = "iiex";

  /// <summary>One group of withheld parts: the codes (as <see cref="IiexReleases.LaterCodes"/> spells them) and
  /// pages it covers, and the English term the mod description names it by.</summary>
  private sealed record Group(
    string Name,
    string Term,
    string[] Pages,
    string[] Codes
  );

  private static readonly Group[] Groups =
  [
    new(
      "steam",
      "Steam power",
      [
        "30-steampower",
        "31-boilers",
        "32-engines",
        "33-fittings",
        "34-startersetup",
      ],
      [
        "boilercornish-*",
        "enginehorizontal-*",
        "enginejetcondenser-*",
        "enginewatt-*",
        "manualfluidpump-*",
        "pipe-cast-indicator-*",
        "pipe-cast-pressurevalve-sn-e",
        "pipe-fluidintake-*",
        "injector-*",
        "flowprobe",
        "steamcondenser-*",
        "safetyvalve",
        "largegear-*",
        "slidebar-iron",
        "cylinderblank",
      ]
    ),
    new(
      "cokeoven",
      "coke oven",
      ["35-cokeoven"],
      [
        "diagram-hopper-top",
        "furnace-chargedoor-*",
        "furnace-chargelid-*",
        "furnace-cokechargedoor-*",
        "furnace-cokeovencore-*",
        "hopper-top-*",
      ]
    ),
    new(
      "heatingfurnace",
      "heating furnace",
      [],
      ["furnace-firebox-*", "furnace-heatingcore-*", "furnace-heatinghearth-*"]
    ),
    new(
      "blistersteel",
      "blister steel",
      [],
      ["blisterchunk", "blisterworkitem-*"]
    ),
    new(
      "cruciblesteel",
      "crucible steel",
      ["36-cruciblefurnace"],
      [
        "furnace-cruciblecore-*",
        "furnace-cruciblehearth-*",
        "steelcrucible-*",
        "axe-cruciblesteel",
        "chisel-cruciblesteel",
        "hammer-cruciblesteel",
        "knife-cruciblesteel",
        "metalnailsandstrips-*",
        "pickaxe-cruciblesteel",
        "rod-*",
        "saw-cruciblesteel",
        "scythe-cruciblesteel",
        "shovel-cruciblesteel",
        "ingot-cruciblesteel",
        "metalbit-cruciblesteel",
        "metalplate-cruciblesteel",
        "rod-cruciblesteel",
        "metalnailsandstrips-cruciblesteel",
      ]
    ),
    new(
      "kiln",
      "calcining kiln",
      ["37-calciningkiln"],
      [
        "cast-kiln-cone",
        "cast-kiln-floorplate",
        "cast-kiln-head",
        "cast-kiln-ringsegment",
        "cast-kilneye-door",
        "cast-kilneye-frame",
        "pattern-castkilncone",
        "pattern-castkilnhead",
        "pattern-castkilneyeframe",
        "pattern-castkilneyedoor",
        "pattern-castkilnringsegment",
        "pattern-castkilnfloorplate",
        "diagram-furnace-kiln",
        "furnace-kilncone",
        "furnace-kilncore-*",
        "furnace-kilneye-*",
        "furnace-kilnhead",
        "kilncharge",
        "oreclinker",
        "roasted-ironstone",
      ]
    ),
    new(
      "formingmachines",
      "steam hammer",
      [],
      [
        "forming-bendingmachine-*",
        "forming-horizontalboring-*",
        "forming-planer-*",
        "forming-steamhammer-*",
      ]
    ),
    new(
      "largewheels",
      "large breast wheel",
      [],
      [
        "cast-breastwheellarge-beam",
        "cast-breastwheellarge-middlering",
        "cast-breastwheellarge-ringshroud",
        "cast-breastwheellarge-shroud",
        "cast-breastwheellarge-shuttle",
        "cast-breastwheellarge-stays",
        "cast-flywheellarge-arm",
        "cast-flywheellarge-bearer",
        "cast-flywheellarge-boss",
        "cast-flywheellarge-endframe",
        "cast-flywheellarge-pedestal",
        "cast-flywheellarge-rim",
        "pattern-castflywheellargepedestal",
        "pattern-castflywheellargebearer",
        "pattern-castflywheellargeendframe",
        "pattern-castflywheellargearm",
        "pattern-castflywheellargerim",
        "pattern-castflywheellargeboss",
        "pattern-castbreastwheellargeshroud",
        "pattern-castbreastwheellargeringshroud",
        "pattern-castbreastwheellargebeam",
        "pattern-castbreastwheellargemiddlering",
        "pattern-castbreastwheellargestays",
        "pattern-castbreastwheellargeshuttle",
        "breastwheellarge-ringshroud",
        "breastwheellarge-shuttle",
        "bored-flywheellarge-boss",
        "flywheellarge-boss",
        "mpenergy-breastwheel-large-*-*",
        "mpenergy-breastwheelmirror-large-*-*",
        "mpenergy-flywheel-large-*",
      ]
    ),
    new(
      "castingstock",
      "ingot mould",
      [],
      [
        "pattern-castingotmold",
        "pattern-castbillets",
        "pattern-castblooms",
        "pattern-castslab",
        "diagram-item-castingotmold",
        "casting-mold-*",
        "caststock-billet",
        "caststock-bloom",
        "caststock-slab",
      ]
    ),
    new(
      "strokecounter",
      "stroke counter",
      [],
      [
        "pattern-castcountercase",
        "diagram-strokecounter",
        "castcountercase",
        "countermovement",
        "strokecounter",
      ]
    ),
    new("storagerack", "storage rack", [], ["storage-rack-*"]),
  ];

  // Fails when a code is added to or dropped from IiexReleases.LaterCodes without a group naming it.
  [Fact]
  public void Every_later_code_belongs_to_a_group() {
    string[] listed = [.. Groups.SelectMany(g => g.Codes)];
    string[] missing = [.. IiexReleases.LaterCodes.Except(listed)];
    string[] stale = [.. listed.Except(IiexReleases.LaterCodes)];
    Assert.True(
      missing.Length == 0,
      "withheld codes in no group: " + string.Join(", ", missing)
    );
    Assert.True(
      stale.Length == 0,
      "group codes no longer withheld: " + string.Join(", ", stale)
    );
    Assert.Equal(listed.Length, listed.Distinct().Count());
  }

  // Fails when a page is added to or dropped from ExReleasePages without a group naming it.
  [Fact]
  public void Every_withheld_page_belongs_to_a_group() {
    string[] later =
    [
      .. typeof(IiexReleases)
        .Assembly.GetCustomAttributes<ExReleasePagesAttribute>()
        .SelectMany(a => a.Names),
    ];
    string[] listed = [.. Groups.SelectMany(g => g.Pages)];
    Assert.Equal([.. later.OrderBy(p => p)], [.. listed.OrderBy(p => p)]);
  }

  // Fails when the mod description leaves out a group's term.
  [Fact]
  public void The_mod_description_names_every_group() {
    string description =
      (string?)
        JObject.Parse(
          File.ReadAllText(Path.Combine(RepoPaths.Src(Domain), "modinfo.json"))
        )["description"]
      ?? "";
    string[] missing =
    [
      .. Groups
        .Select(g => g.Term)
        .Where(t =>
          !description.Contains(t, StringComparison.OrdinalIgnoreCase)
        ),
    ];
    Assert.True(
      missing.Length == 0,
      "mod description lacks: " + string.Join(", ", missing)
    );
  }
}
