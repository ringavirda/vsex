using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items;

/// <summary>The castings, core boxes and parts drawn as several loose pieces, which no hand shows.</summary>
internal static class LooseKits {
  private static readonly HashSet<string> Codes =
  [
    "assembly-shapercrank",
    "cast-boltcutter-tapcarriage",
    "cast-breastwheel-shuttle",
    "cast-breastwheellarge-shuttle",
    "cast-drillpress-brackets",
    "cast-drillpress-headfittings",
    "cast-hollowfire-cock",
    "cast-hollowfire-front",
    "cast-hollowfire-hearthplates",
    "cast-hollowfire-nozzle",
    "cast-kiln-ringsegment",
    "cast-kilneye-door",
    "cast-lathe-brackets",
    "cast-lathe-headstock",
    "cast-lathe-poppet",
    "cast-lathe-saddle",
    "cast-nailmachine-headingram",
    "cast-nailmachine-ramlever",
    "cast-puddlingchimneytop",
    "cast-rivetmachine-headgear",
    "cast-shaper-toolhead",
    "cast-shear-lever",
    "cast-shear-sideframes",
    "cast-shear-soleplates",
    "castbearingblock",
    "castvalvebody-main",
    "castvalvebody-main-turned",
    "corebox-castdrillpresscolumn",
    "corebox-castdrillpresshead",
    "corebox-castshaperram",
    "corebox-casttuyere",
    "drillpress-brackets",
    "drillpress-headfittings",
    "lathe-brackets",
    "lathe-headstock",
    "shaper-toolhead",
  ];

  /// <summary>Hides the definition in the hand when its code is a loose kit's, and returns it.</summary>
  internal static ExItemDef HiddenIfKit(this ExItemDef item) =>
    Codes.Contains(item.Code) ? item.HiddenInHand() : item;

  /// <summary><see cref="HiddenIfKit"/> over each of <paramref name="items"/>.</summary>
  internal static IEnumerable<ExItemDef> Hidden(IEnumerable<ExItemDef> items) =>
    items.Select(HiddenIfKit);
}
