using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Util;

[assembly: ExShips("alpha", Order = new[] { "alpha", "later" })]
[assembly: ExReleasePages(
  "later",
  "30-steampower",
  "31-boilers",
  "32-engines",
  "33-fittings",
  "34-startersetup",
  "35-cokeoven",
  "36-cruciblefurnace",
  "37-calciningkiln"
)]
[assembly: ExReleaseAssets(
  "later",
  "patches/vanilla/workitem-cruciblesteel.json",
  "patches/vanilla/metalbit-skip-cruciblesteel.json",
  "config/metals/cruciblesteel.json",
  "config/bayoccupancy/storagerack.json",
  "shapes/engine/horizontal-proposed.json",
  "shapes/mpenergy/breastwheellarge-mirror.json",
  "shapes/pipe/riveted/indicator.json",
  "textures/item/diagram/diag-bendingmachine.png",
  "textures/item/diagram/diag-bin.png",
  "textures/item/diagram/diag-blowingcylinder.png",
  "textures/item/diagram/diag-boilercornish.png",
  "textures/item/diagram/diag-chute.png",
  "textures/item/diagram/diag-enginefluidpump.png",
  "textures/item/diagram/diag-enginehorizontal.png",
  "textures/item/diagram/diag-enginejetcondenser.png",
  "textures/item/diagram/diag-enginempgenerator.png",
  "textures/item/diagram/diag-enginewatt.png",
  "textures/item/diagram/diag-furnace-calciner.png",
  "textures/item/diagram/diag-furnace-chargedoor.png",
  "textures/item/diagram/diag-furnace-chargelid.png",
  "textures/item/diagram/diag-furnace-cokeoven.png",
  "textures/item/diagram/diag-furnace-crucible.png",
  "textures/item/diagram/diag-furnace-cruciblecover.png",
  "textures/item/diagram/diag-furnace-cruciblehearth.png",
  "textures/item/diagram/diag-furnace-distilling.png",
  "textures/item/diagram/diag-furnace-distillingbench.png",
  "textures/item/diagram/diag-furnace-firebox.png",
  "textures/item/diagram/diag-furnace-fireboxdoor.png",
  "textures/item/diagram/diag-furnace-heating.png",
  "textures/item/diagram/diag-furnace-heatinghearth.png",
  "textures/item/diagram/diag-horizontalboring.png",
  "textures/item/diagram/diag-item-cylinder.png",
  "textures/item/diagram/diag-manualfluidpump.png",
  "textures/item/diagram/diag-mppump-cast.png",
  "textures/item/diagram/diag-mppump-wood.png",
  "textures/item/diagram/diag-orecrusher.png",
  "textures/item/diagram/diag-planer.png",
  "textures/item/diagram/diag-steamhammer.png",
  "textures/item/diagram/diag-storagerack.png",
  "lang/hoppertop-*",
  "lang/ingameerror-iiex-hoppertop-*",
  "lang/rack-*",
  "lang/blockhelp-rack-*",
  "lang/castmold-*",
  "lang/ingameerror-iiex-castmold-*",
  "lang/heating-nohearth",
  "lang/heating-soaking",
  "lang/heatinghearth-*",
  "lang/hearth-centreblocks",
  "lang/ingameerror-iiex-hearth-centreblocks",
  "lang/ingameerror-iiex-hearth-notstock",
  "lang/ingameerror-iiex-hearth-rowfull",
  "lang/chargedoor-state",
  "lang/chargelid-state",
  "lang/boiler-*",
  "lang/flue-boilers",
  "lang/firebox-lit",
  "lang/firebox-burning",
  "lang/blockhelp-boiler-*",
  "lang/ingameerror-iiex-safetyvalve-*",
  "lang/engine-*",
  "lang/blockhelp-engine-*",
  "lang/ingameerror-iiex-engine-*",
  "lang/condenser-*",
  "lang/fluidintake-*",
  "lang/placefailure-iiex-fluidintake-*",
  "lang/indicator-*",
  "lang/blockhelp-indicator-*",
  "lang/placefailure-iiex-indicator-*",
  "lang/blockhelp-manualfluidpump-*",
  "lang/kilneye-*",
  "lang/kiln-*",
  "lang/cokeoven-*",
  "lang/bf-info-draught-column",
  "lang/cruciblefurnace-*",
  "lang/crucible-*",
  "lang/ingameerror-iiex-crucible-*",
  "lang/ingameerror-iiex-firebox-notcoking",
  "lang/item-workitem-cruciblesteel"
)]

namespace IronIndustryExpanded;

/// <summary>
/// Marks the iiex defs and variants the alpha leaves unregistered as release <c>later</c>. A def whose every
/// variant matches <see cref="LaterCodes"/> is marked whole; a def only some of whose variants match is marked
/// for those codes. A variant group sourced from a worldproperty counts as one state <c>*</c>.
/// </summary>
public class IiexReleases : IExBlockDefDecorator, IExItemDefDecorator {
  private const string Domain = "iiex";
  private const string Later = "later";

  /// <summary>Code wildcards, without the domain, of every iiex type withheld in the alpha.</summary>
  public static readonly IReadOnlyList<string> LaterCodes =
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
    "cast-kiln-cone",
    "cast-kiln-floorplate",
    "cast-kiln-head",
    "cast-kiln-ringsegment",
    "cast-kilneye-door",
    "cast-kilneye-frame",
    "pattern-castingotmold",
    "pattern-castflywheellargepedestal",
    "pattern-castflywheellargebearer",
    "pattern-castflywheellargeendframe",
    "pattern-castflywheellargearm",
    "pattern-castflywheellargerim",
    "pattern-castflywheellargeboss",
    "pattern-castbillets",
    "pattern-castblooms",
    "pattern-castslab",
    "pattern-castcountercase",
    "pattern-castbreastwheellargeshroud",
    "pattern-castbreastwheellargeringshroud",
    "pattern-castbreastwheellargebeam",
    "pattern-castbreastwheellargemiddlering",
    "pattern-castbreastwheellargestays",
    "pattern-castbreastwheellargeshuttle",
    "pattern-castkilncone",
    "pattern-castkilnhead",
    "pattern-castkilneyeframe",
    "pattern-castkilneyedoor",
    "pattern-castkilnringsegment",
    "pattern-castkilnfloorplate",
    "diagram-strokecounter",
    "diagram-furnace-kiln",
    "diagram-hopper-top",
    "diagram-item-castingotmold",
    "blisterchunk",
    "blisterworkitem-*",
    "boilercornish-*",
    "casting-mold-*",
    "enginehorizontal-*",
    "enginejetcondenser-*",
    "enginewatt-*",
    "forming-bendingmachine-*",
    "forming-horizontalboring-*",
    "forming-planer-*",
    "forming-steamhammer-*",
    "furnace-chargedoor-*",
    "furnace-chargelid-*",
    "furnace-cokechargedoor-*",
    "furnace-cokeovencore-*",
    "furnace-cruciblecore-*",
    "furnace-cruciblehearth-*",
    "furnace-firebox-*",
    "furnace-heatingcore-*",
    "furnace-heatinghearth-*",
    "furnace-kilncone",
    "furnace-kilncore-*",
    "furnace-kilneye-*",
    "furnace-kilnhead",
    "hopper-top-*",
    "manualfluidpump-*",
    "pipe-cast-indicator-*",
    "pipe-cast-pressurevalve-sn-e",
    "pipe-fluidintake-*",
    "injector-*",
    "steamcondenser-*",
    "steelcrucible-*",
    "storage-rack-*",
    "safetyvalve",
    "castcountercase",
    "countermovement",
    "strokecounter",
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
    "breastwheellarge-ringshroud",
    "breastwheellarge-shuttle",
    "bored-flywheellarge-boss",
    "flywheellarge-boss",
    "largegear-*",
    "slidebar-iron",
    "kilncharge",
    "oreclinker",
    "roasted-ironstone",
    "cylinderblank",
    "mpenergy-breastwheel-large-*-*",
    "mpenergy-breastwheelmirror-large-*-*",
    "mpenergy-flywheel-large-*",
    "ingot-cruciblesteel",
    "metalbit-cruciblesteel",
    "metalplate-cruciblesteel",
    "rod-cruciblesteel",
    "metalnailsandstrips-cruciblesteel",
    "caststock-billet",
    "caststock-bloom",
    "caststock-slab",
  ];

  /// <summary>Whether the shipped release has a boiler, which is release <c>later</c>.</summary>
  internal static bool ShipsBoilers => ExReleases.Ships(Domain, Later);

  /// <inheritdoc />
  public void Decorate(ExBlockDef def) {
    if (def.Domain == Domain)
      Mark(
        def.Code,
        def.ToJson(),
        () => def.Release(Later),
        w => def.ReleaseVariants(Later, w)
      );
  }

  /// <inheritdoc />
  public void Decorate(ExItemDef def) {
    if (def.Domain == Domain)
      Mark(
        def.Code,
        def.ToJson(),
        () => def.Release(Later),
        w => def.ReleaseVariants(Later, w)
      );
  }

  private static void Mark(
    string code,
    JObject json,
    System.Action whole,
    System.Action<string[]> variants
  ) {
    List<string> codes = CodesOf(code, json);

    List<string> matched =
    [
      .. LaterCodes.Where(w => codes.Any(c => WildcardUtil.Match(w, c))),
    ];
    if (matched.Count == 0)
      return;
    if (codes.All(c => matched.Any(w => WildcardUtil.Match(w, c))))
      whole();
    else
      variants([.. matched]);
  }

  /// <summary>The codes of a def without the domain: its code extended by every variant group's states, a
  /// group sourced from a worldproperty as the one state <c>*</c>.</summary>
  /// <param name="code">The def's code.</param>
  /// <param name="json">The def's JSON, read for <c>variantgroups</c>.</param>
  internal static List<string> CodesOf(string code, JObject json) {
    List<string> codes = [code];
    if (json["variantgroups"] is JArray groups)
      foreach (JToken group in groups) {
        string[] states = group["states"] is JArray listed
          ? [.. listed.Select(s => (string)s!)]
          : ["*"];
        codes = [.. codes.SelectMany(c => states.Select(s => c + "-" + s))];
      }
    return codes;
  }
}
