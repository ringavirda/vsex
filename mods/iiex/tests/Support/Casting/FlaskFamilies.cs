using System.Collections.Generic;

namespace IronIndustryExpanded.Tests;

/// <summary>The flask pattern types whose fillings and patterns are still drawn, by the family that moves them.</summary>
internal static class FlaskFamilies {
  /// <summary>Family to the pattern types of it not yet generated; a family's lane removes its entry when it moves.</summary>
  public static readonly IReadOnlyDictionary<string, string[]> NotGenerated =
    new Dictionary<string, string[]> {
      ["Casting plant small parts and ladle (W2)"] =
      [
        "castingotmold",
        "castshankladle",
      ],
      ["Cast stock and structural members (W3)"] =
      [
        "castcolumnbaseround",
        "castcolumnbasesquare",
        "castcolumnheadround",
        "castcolumnheadsquare",
        "castcolumnshaftround",
        "castcolumnshaftsquare",
        "castchequerplates",
        "castroundflanges",
        "caststanchions",
        "castnewels",
        "castwallbox",
      ],
      ["Power line (W5)"] =
      [
        "bushblankbrass",
        "castbearingblock",
        "castflywheelstandardsole",
        "castsoleplatefull",
      ],
      ["Long flask cope"] = ["castlongflaskcopewest"],
      ["Withheld large breast wheel (IiexReleases.LaterCodes)"] =
      [
        "castbreastwheellargemiddlering",
        "castbreastwheellargeshroud",
        "castbreastwheellargeshuttle",
      ],
      ["Drawn fillings accepted in game; regenerated after the release"] =
      [
        "castbellyhelvehelve",
        "castbracket",
        "castbreastwheelshroud",
        "castbreastwheelshuttle",
        "castladlestandard",
        "castpulley2half",
        "castshaft",
        "casttuyere",
      ],
      ["Machine tools (W7)"] =
      [
        "castbedsection",
        "castdrillpressbasecone",
        "castdrillpressbrackets",
        "castdrillpresscolumn",
        "castdrillpresshead",
        "castdrillpressheadcone",
        "castdrillpressheadfittings",
        "castdrillpresssleeve",
        "castdrillpresstable",
        "castdrillpresstie",
        "castlathefaceplate",
        "castlatheheadstock",
        "castlathepoppet",
        "castlathesaddle",
        "castlathebrackets",
        "castshaperframe",
        "castshaperram",
        "castshaperrocker",
        "castshaperstandard",
        "castshapertable",
        "castshaperways",
        "castslide",
        "castshapertoolhead",
      ],
      ["Rolling mill and roller blanks (W8)"] =
      [
        "castrollerblanks",
        "castrollingmillapron",
        "castrollingmillbed",
        "castrollingmillchock",
        "castrollingmillpinionstand",
        "castrollingmillstandard",
      ],
      ["Shear (W8)"] =
      [
        "castshearbladestandard",
        "castshearlever",
        "castshearsideframes",
        "castshearsoleplates",
      ],
      ["Riveter (W8)"] =
      [
        "castrivetmachinebed",
        "castrivetmachineframen",
        "castrivetmachineframes",
        "castrivetmachineheadgear",
        "castrivetmachinerivetblock",
      ],
      ["Nail machine (W8)"] =
      [
        "castnailmachinebasedeck",
        "castnailmachinebasewalls",
        "castnailmachinecutter",
        "castnailmachineheadingram",
        "castnailmachineramlever",
        "castnailmachinewheel",
      ],
      ["Bolt cutter (W8)"] =
      [
        "castboltcutterbed",
        "castboltcutterhead",
        "castboltcutterdiecarriage",
        "castboltcuttertapcarriage",
        "castboltcutterlegs",
      ],
      ["Puddling furnace (W9)"] = ["castpuddlingchimneytop"],
      ["Kiln (W9)"] =
      [
        "castkilncone",
        "castkilneyedoor",
        "castkilneyeframe",
        "castkilnfloorplate",
        "castkilnhead",
        "castkilnringsegment",
      ],
      ["Hollow fire (W9)"] =
      [
        "casthollowfireframe",
        "casthollowfirehearthplates",
        "casthollowfirecock",
        "casthollowfirefront",
        "casthollowfiredoorpost",
        "casthollowfirenozzle",
        "casthollowfirereducer",
        "casthollowfireroofplate",
        "casthollowfiretueiron",
        "casthollowfireupright",
      ],
      ["Pipes (W9)"] =
      [
        "castpipebend",
        "castpipecap",
        "castpipecorner",
        "castpipejunction",
        "castpipestraight",
        "castpipetjunction",
        "castpipexjunction",
      ],
      ["Riveted valve castings"] = ["castvalveframe", "castvalvegate"],
      ["Cast valve castings"] = ["castvalvebodymain"],
    };

  /// <summary>Drawn small flask impressions no pattern references.</summary>
  public static readonly string[] DrawnWithoutPattern =
  [
    "casting/smallflask-filling-axle.json",
    "casting/smallflask-filling-cylinder.json",
  ];

  /// <summary>Pattern types whose mold units are held apart from their records', with the units they keep: the cast stock's ladder, the cast anvil, whose block holds one unit less than its record rounds to, the rolling mill apron, whose block holds two units more than its record, and the pit wheel, whose record counts its mortises as iron.</summary>
  public static readonly IReadOnlyDictionary<string, int> KeptUnits =
    new Dictionary<string, int> {
      ["castanvil"] = 1849,
      ["castbillets"] = 600,
      ["castblooms"] = 1000,
      ["castrollingmillapron"] = 1460,
      ["casttakeoffpitwheel"] = 927,
    };

  /// <summary>The stations whose <c>shapetool.json</c> row carries no <c>tap</c> yet; the lane that writes the rows empties it.</summary>
  public static readonly string[] TapRowsNotWritten = [];
}
