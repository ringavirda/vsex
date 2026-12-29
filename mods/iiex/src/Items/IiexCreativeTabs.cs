using System;
using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items;

/// <summary>
/// Moves machine parts, castings and fasteners to <c>iiex-parts</c> and patterns, diagrams, core boxes and sand
/// cores to <c>iiex-patterns</c>; every other iiex def keeps <c>iiex</c>. Hidden defs and other tabs are untouched.
/// </summary>
public class IiexCreativeTabs : IExItemDefDecorator {
  /// <summary>The tab of machine parts, castings and fasteners.</summary>
  public const string PartsTab = "iiex-parts";

  /// <summary>The tab of patterns, diagrams, core boxes and sand cores.</summary>
  public const string PatternsTab = "iiex-patterns";

  private const string Domain = "iiex";

  private static readonly string[] PatternPrefixes =
  [
    "pattern",
    "diagram",
    "corebox-",
    "drysandcore-",
    "greensandcore-",
  ];

  private static readonly HashSet<string> PartCodes = new(
    StringComparer.Ordinal
  )
  {
    "anvilface",
    "anvilkey",
    "assembly-drillspindle",
    "assembly-lathespindle",
    "assembly-shapercrank",
    "bearing",
    "bellyhelve-anvil",
    "bellyhelve-camring",
    "bellyhelve-helve",
    "bellyhelve-propstand",
    "bellyhelve-standard",
    "bevelgear",
    "bolt",
    "boltblank",
    "bored-bellyhelve-camring",
    "bored-flywheel-boss",
    "bored-flywheellarge-boss",
    "bored-pulley-1",
    "bored-pulley-2",
    "bracebit",
    "bracefeedscrew",
    "bracelever",
    "bracespindle",
    "breastwheel-ringshroud",
    "breastwheel-shuttle",
    "breastwheellarge-ringshroud",
    "breastwheellarge-shuttle",
    "bush",
    "bushblank",
    "canalplate",
    "canalplateforged",
    "castshaft-faced",
    "chargingbox",
    "cog",
    "countermovement",
    "crankhandle",
    "cupolahat",
    "cupolahat-cone",
    "cylinderblank",
    "die",
    "feedscrew",
    "filebit",
    "flywheel-boss",
    "flywheellarge-boss",
    "gearblankbevel-bored",
    "gearblankbevel-turned",
    "gearblanksmall-drilled",
    "gearblankspur-drilled",
    "handwheel",
    "headingrod",
    "helveface",
    "helvelifter",
    "helvepad",
    "helveprop",
    "largegear",
    "lathe-bedsection",
    "lathe-brackets",
    "lathe-crossslide",
    "lathe-faceplate",
    "lathe-headstock",
    "lathe-poppet",
    "lathe-saddle",
    "legvice",
    "lever",
    "linegear",
    "linegearblank-11-drilled",
    "linegearblank-16-drilled",
    "linegearblank-21-drilled",
    "link",
    "nailplate",
    "pinion",
    "pipecap-cast",
    "pipecap-riveted",
    "riveted-tuyere",
    "pulley",
    "pullhook",
    "rackbar",
    "rivet",
    "roll-flat-bottom",
    "roll-flat-top",
    "roll-flatwide",
    "roll-grooved-bottom",
    "roll-grooved-top",
    "rollingmill-chock",
    "rollingmill-nutplate",
    "rollingmill-nutplateblank",
    "rollingmill-pinionstand",
    "rollingmill-safetycap",
    "rollingmill-screw",
    "rollingmill-screwblank",
    "rollingmill-screwbox",
    "rollingmill-screwboxblank",
    "rollingmill-screwboxblank-threaded",
    "rollingmill-screwkey",
    "rollingmill-standard",
    "rollset",
    "safetyvalve",
    "scraperbit",
    "shaftkey",
    "shankladle-bowl",
    "shaped-rollingmill-chock",
    "shaped-rollingmill-standard",
    "shearblade",
    "slidebar-iron",
    "spentthreaddie",
    "spurgear",
    "strokecounter",
    "takeoff-pitwheel",
    "takeoff-standard",
    "threaddie",
    "trowelblade",
    "turnedrod-iron",
    "vicejaw",
    "viceleg-fixed",
    "viceleg-hinged",
    "vicescrew",
    "vicescrewblank",
    "vicespring",
  };

  /// <summary>The creative tab a def with <paramref name="code"/> belongs to when it is shown in the
  /// domain tab, or <c>null</c> when it stays there. Casting codes all begin with <c>cast</c>.</summary>
  public static string? TabOf(string code) {
    foreach (string prefix in PatternPrefixes)
      if (code.StartsWith(prefix, StringComparison.Ordinal))
        return PatternsTab;
    return
      code.StartsWith("cast", StringComparison.Ordinal)
      || PartCodes.Contains(code)
      ? PartsTab
      : null;
  }

  /// <inheritdoc />
  public void Decorate(ExItemDef def) {
    if (def.Domain != Domain)
      return;
    if (TabOf(def.Code) is { } tab)
      def.MoveCreativeTab(Domain, tab);
  }
}
