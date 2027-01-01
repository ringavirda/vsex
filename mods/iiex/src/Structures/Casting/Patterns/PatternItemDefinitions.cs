using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using IronIndustryExpanded.Items.Castings;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded.Structures.Casting.Patterns;

/// <summary>
/// The iiex mold patterns: the wooden positives a sand mold is rammed around, each a variant of one
/// <c>pattern</c> itemtype. What a pattern casts, and at which flask, is its casting jobs'.
/// </summary>
public class PatternItemDefinitions : IExItemDefProvider {
  /// <summary>The attributes a pattern variant carries; empty when it takes the views worked out from its
  /// drawn box.</summary>
  /// <param name="slotRotation">The pattern's slot rotation in degrees about x, y and z, or null for the view
  /// kind's.</param>
  /// <param name="viewKind">The <c>itemViews.kind</c> token (lower case) the pattern is shown and held as; null takes
  /// bulk with a slot rotation and the kind of the drawn box without one.</param>
  /// <param name="hidden">Whether the pattern shows nothing in either hand.</param>
  public static object Views(
    int[]? slotRotation = null,
    string? viewKind = null,
    bool hidden = false
  ) {
    var views = new Dictionary<string, object>();
    if (slotRotation != null || viewKind != null)
      views["kind"] = viewKind ?? "bulk";
    if (slotRotation != null)
      views["guiRotation"] = slotRotation;
    if (hidden)
      views["held"] = "hidden";
    var attributes = new Dictionary<string, object>();
    if (views.Count > 0)
      attributes["itemViews"] = views;
    return attributes;
  }

  private static readonly Dictionary<string, string> PatternShapes = new() {
    ["castcanalplate"] = "iiex:item/pattern-castcanalplate",
    ["castingotmold"] = "iiex:item/pattern-castingotmold",
    ["castshankladle"] = "iiex:item/pattern-castshankladle",
    ["castflywheelstandardsole"] = "iiex:item/pattern-castflywheelstandardsole",
    ["castflywheelboss"] = "iiex:item/pattern-castflywheelboss",
    ["castflywheellargepedestal"] =
      "iiex:item/pattern-castflywheellargepedestal",
    ["castflywheellargebearer"] = "iiex:item/pattern-castflywheellargebearer",
    ["castflywheellargeendframe"] =
      "iiex:item/pattern-castflywheellargeendframe",
    ["castflywheellargearm"] = "iiex:item/pattern-castflywheellargearm",
    ["castflywheellargerim"] = "iiex:item/pattern-castflywheellargerim",
    ["castflywheellargeboss"] = "iiex:item/pattern-castflywheellargeboss",
    ["castflywheelspoke"] = "iiex:item/pattern-castflywheelspoke",
    ["castbillets"] = "iiex:item/pattern-castbillets",
    ["castblooms"] = "iiex:item/pattern-castblooms",
    ["castslab"] = "iiex:item/pattern-castslab",
    ["castshaft"] = "iiex:item/pattern-castshaft",
    ["castgearblankpinion"] = "iiex:item/pattern-castgearblankpinion",
    ["castgearblankspur"] = "iiex:item/pattern-castgearblankspur",
    ["castgearblankbevel"] = "iiex:item/pattern-castgearblankbevel",
    ["castrollerblanks"] = "iiex:item/pattern-castrollerblanks",
    ["castcountercase"] = "iiex:item/pattern-castcountercase",
    ["castchequerplates"] = "iiex:item/pattern-castchequerplates",
    ["castwallbox"] = "iiex:item/pattern-castwallbox",
    ["castbearingblock"] = "iiex:item/pattern-castbearingblock",
    ["castwallboxmain"] = "iiex:item/pattern-castwallboxmain",
    ["castbuckstay"] = "iiex:item/pattern-castbuckstay",
    ["castgratebars"] = "iiex:item/pattern-castgratebars",
    ["castendplates"] = "iiex:item/pattern-castendplates",
    ["castroundflanges"] = "iiex:item/pattern-castroundflanges",
    ["castsquareflanges"] = "iiex:item/pattern-castsquareflanges",
    ["castcolumnbaseround"] = "iiex:item/pattern-castcolumnbaseround",
    ["castcolumnshaftround"] = "iiex:item/pattern-castcolumnshaftround",
    ["castcolumnheadround"] = "iiex:item/pattern-castcolumnheadround",
    ["castcolumnbasesquare"] = "iiex:item/pattern-castcolumnbasesquare",
    ["castcolumnshaftsquare"] = "iiex:item/pattern-castcolumnshaftsquare",
    ["castcolumnheadsquare"] = "iiex:item/pattern-castcolumnheadsquare",
    ["castbracket"] = "iiex:item/pattern-castbracket",
    ["castcasingplates"] = "iiex:item/pattern-castcasingplates",
    ["castbreastwheelcentre"] = "iiex:item/pattern-castbreastwheelcentre",
    ["castladlesupportlaunder"] = "iiex:item/pattern-castladlesupportlaunder",
    ["castgrating"] = "iiex:item/pattern-castgrating",
    ["caststanchions"] = "iiex:item/pattern-caststanchions",
    ["castnewels"] = "iiex:item/pattern-castnewels",
    ["castlongflaskcopesideeast"] =
      "iiex:item/pattern-castlongflaskcopesideeast",
    ["castlongflaskcopewest"] = "iiex:item/pattern-castlongflaskcopewest",
    ["castlongflaskcopesidemiddle"] =
      "iiex:item/pattern-castlongflaskcopesidemiddle",
    ["castlongflaskcopeendnorth"] =
      "iiex:item/pattern-castlongflaskcopeendnorth",
    ["castlongflaskcopeendsouth"] =
      "iiex:item/pattern-castlongflaskcopeendsouth",
    ["castlongflaskcopebar"] = "iiex:item/pattern-castlongflaskcopebar",
    ["castlongflaskcopehinge"] = "iiex:item/pattern-castlongflaskcopehinge",
    ["castlongflaskcopeanchor"] = "iiex:item/pattern-castlongflaskcopeanchor",
    ["castlongflaskdragside"] = "iiex:item/pattern-castlongflaskdragside",
    ["castlongflaskdragcornerl"] = "iiex:item/pattern-castlongflaskdragcornerl",
    ["castlongflaskdragcornerr"] = "iiex:item/pattern-castlongflaskdragcornerr",
    ["castlongflaskdragendnorth"] =
      "iiex:item/pattern-castlongflaskdragendnorth",
    ["castlongflaskdragendsouth"] =
      "iiex:item/pattern-castlongflaskdragendsouth",
    ["castlongflaskdragbar"] = "iiex:item/pattern-castlongflaskdragbar",
    ["castbeam"] = "iiex:item/pattern-castbeam",
    ["castanvil"] = "iiex:item/pattern-castanvil",
    ["castbellyhelvehelve"] = "iiex:item/pattern-castbellyhelvehelve",
    ["castbellyhelvestandard"] = "iiex:item/pattern-castbellyhelvestandard",
    ["castbellyhelvecamring"] = "iiex:item/pattern-castbellyhelvecamring",
    ["castpuddlinghearthsides"] = "iiex:item/pattern-castpuddlinghearthsides",
    ["castpuddlingchimneytop"] = "iiex:item/pattern-castpuddlingchimneytop",
    ["castbellyhelvestock"] = "iiex:item/pattern-castbellyhelvestock",
    ["castbellyhelvepropstand"] = "iiex:item/pattern-castbellyhelvepropstand",
    ["castbellyhelveanvil"] = "iiex:item/pattern-castbellyhelveanvil",
    ["castbreastwheelshroud"] = "iiex:item/pattern-castbreastwheelshroud",
    ["castbreastwheelringshroud"] =
      "iiex:item/pattern-castbreastwheelringshroud",
    ["castbreastwheelbeam"] = "iiex:item/pattern-castbreastwheelbeam",
    ["castbreastwheelshuttle"] = "iiex:item/pattern-castbreastwheelshuttle",
    ["castbreastwheellargeshroud"] =
      "iiex:item/pattern-castbreastwheellargeshroud",
    ["castbreastwheellargeringshroud"] =
      "iiex:item/pattern-castbreastwheellargeringshroud",
    ["castbreastwheellargebeam"] = "iiex:item/pattern-castbreastwheellargebeam",
    ["castbreastwheellargeshuttle"] =
      "iiex:item/pattern-castbreastwheellargeshuttle",
    ["castbreastwheellargemiddlering"] =
      "iiex:item/pattern-castbreastwheellargemiddlering",
    ["castbreastwheellargestays"] =
      "iiex:item/pattern-castbreastwheellargestays",
    ["casthandwheel"] = "iiex:item/pattern-casthandwheel",
    ["bushblankbrass"] = "iiex:item/pattern-bushblankbrass",
    ["castpulley1"] = "iiex:item/pattern-castpulley1",
    ["castpulley2half"] = "iiex:item/pattern-castpulley2half",
    ["castlinegearblank16"] = "iiex:item/pattern-castlinegearblank16",
    ["castlinegearblank21"] = "iiex:item/pattern-castlinegearblank21",
    ["castlinegearblank11"] = "iiex:item/pattern-castlinegearblank11",
    ["castcouplingbox"] = "iiex:item/pattern-castcouplingbox",
    ["castsoleplatefull"] = "iiex:item/pattern-castsoleplatefull",
    ["casttakeoffstandard"] = "iiex:item/pattern-casttakeoffstandard",
    ["casttakeoffpitwheel"] = "iiex:item/pattern-casttakeoffpitwheel",
    ["castkilncone"] = "iiex:item/pattern-castkilncone",
    ["castkilnhead"] = "iiex:item/pattern-castkilnhead",
    ["castkilneyeframe"] = "iiex:item/pattern-castkilneyeframe",
    ["castkilneyedoor"] = "iiex:item/pattern-castkilneyedoor",
    ["castkilnringsegment"] = "iiex:item/pattern-castkilnringsegment",
    ["castkilnfloorplate"] = "iiex:item/pattern-castkilnfloorplate",
    ["castladlestandard"] = "iiex:item/pattern-castladlestandard",
    ["castladlesupportstandard"] = "iiex:item/pattern-castladlesupportstandard",
    ["castpipestraight"] = "iiex:item/pattern-castpipestraight",
    ["castpipebend"] = "iiex:item/pattern-castpipebend",
    ["castpipetjunction"] = "iiex:item/pattern-castpipetjunction",
    ["castpipexjunction"] = "iiex:item/pattern-castpipexjunction",
    ["castpipejunction"] = "iiex:item/pattern-castpipejunction",
    ["castpipecorner"] = "iiex:item/pattern-castpipecorner",
    ["castpipecap"] = "iiex:item/pattern-castpipecap",
    ["castvalveframe"] = "iiex:item/pattern-castvalveframe",
    ["castvalvegate"] = "iiex:item/pattern-castvalvegate",
    ["castvalvebodymain"] = "iiex:item/pattern-castvalvebodymain",
    ["castshearsoleplates"] = "iiex:item/pattern-castshearsoleplates",
    ["castshearbladestandard"] = "iiex:item/pattern-castshearbladestandard",
    ["castshearsideframes"] = "iiex:item/pattern-castshearsideframes",
    ["castshearlever"] = "iiex:item/pattern-castshearlever",
    ["castbedsection"] = "iiex:item/pattern-castbedsection",
    ["castlathesaddle"] = "iiex:item/pattern-castlathesaddle",
    ["castlatheheadstock"] = "iiex:item/pattern-castlatheheadstock",
    ["castlathepoppet"] = "iiex:item/pattern-castlathepoppet",
    ["castlathefaceplate"] = "iiex:item/pattern-castlathefaceplate",
    ["castshaperframe"] = "iiex:item/pattern-castshaperframe",
    ["castshaperways"] = "iiex:item/pattern-castshaperways",
    ["castshaperrocker"] = "iiex:item/pattern-castshaperrocker",
    ["castshaperram"] = "iiex:item/pattern-castshaperram",
    ["castshapertoolhead"] = "iiex:item/pattern-castshapertoolhead",
    ["castshaperstandard"] = "iiex:item/pattern-castshaperstandard",
    ["castshapertable"] = "iiex:item/pattern-castshapertable",
    ["castdrillpresstie"] = "iiex:item/pattern-castdrillpresstie",
    ["castdrillpresscolumn"] = "iiex:item/pattern-castdrillpresscolumn",
    ["castdrillpresstable"] = "iiex:item/pattern-castdrillpresstable",
    ["castdrillpresshead"] = "iiex:item/pattern-castdrillpresshead",
    ["castdrillpressheadfittings"] =
      "iiex:item/pattern-castdrillpressheadfittings",
    ["castdrillpresssleeve"] = "iiex:item/pattern-castdrillpresssleeve",
    ["castdrillpressheadcone"] = "iiex:item/pattern-castdrillpressheadcone",
    ["castdrillpressbasecone"] = "iiex:item/pattern-castdrillpressbasecone",
    ["castdrillpressbrackets"] = "iiex:item/pattern-castdrillpressbrackets",
    ["castlathebrackets"] = "iiex:item/pattern-castlathebrackets",
    ["castslide"] = "iiex:item/pattern-castslide",
    ["castsoleplatehalf"] = "iiex:item/pattern-castsoleplatehalf",
    ["castrollingmillbed"] = "iiex:item/pattern-castrollingmillbed",
    ["castrollingmillstandard"] = "iiex:item/pattern-castrollingmillstandard",
    ["castrollingmillchock"] = "iiex:item/pattern-castrollingmillchock",
    ["castrollingmillapron"] = "iiex:item/pattern-castrollingmillapron",
    ["castrollingmillpinionstand"] =
      "iiex:item/pattern-castrollingmillpinionstand",
    ["castnailmachinebasewalls"] = "iiex:item/pattern-castnailmachinebasewalls",
    ["castnailmachinebasedeck"] = "iiex:item/pattern-castnailmachinebasedeck",
    ["castnailmachinewheel"] = "iiex:item/pattern-castnailmachinewheel",
    ["castnailmachinecutter"] = "iiex:item/pattern-castnailmachinecutter",
    ["castnailmachineramlever"] = "iiex:item/pattern-castnailmachineramlever",
    ["castnailmachineheadingram"] =
      "iiex:item/pattern-castnailmachineheadingram",
    ["castboltcutterbed"] = "iiex:item/pattern-castboltcutterbed",
    ["castboltcutterhead"] = "iiex:item/pattern-castboltcutterhead",
    ["castboltcutterlegs"] = "iiex:item/pattern-castboltcutterlegs",
    ["castboltcutterdiecarriage"] =
      "iiex:item/pattern-castboltcutterdiecarriage",
    ["castboltcuttertapcarriage"] =
      "iiex:item/pattern-castboltcuttertapcarriage",
    ["castrivetmachinebed"] = "iiex:item/pattern-castrivetmachinebed",
    ["castrivetmachineframen"] = "iiex:item/pattern-castrivetmachineframen",
    ["castrivetmachineframes"] = "iiex:item/pattern-castrivetmachineframes",
    ["castrivetmachinerivetblock"] =
      "iiex:item/pattern-castrivetmachinerivetblock",
    ["castrivetmachineheadgear"] = "iiex:item/pattern-castrivetmachineheadgear",
    ["casthollowfireupright"] = "iiex:item/pattern-casthollowfireupright",
    ["casthollowfireframe"] = "iiex:item/pattern-casthollowfireframe",
    ["casthollowfireroofplate"] = "iiex:item/pattern-casthollowfireroofplate",
    ["casthollowfirehearthplates"] =
      "iiex:item/pattern-casthollowfirehearthplates",
    ["casthollowfirefront"] = "iiex:item/pattern-casthollowfirefront",
    ["casthollowfiredoorpost"] = "iiex:item/pattern-casthollowfiredoorpost",
    ["casthollowfirereducer"] = "iiex:item/pattern-casthollowfirereducer",
    ["casthollowfirenozzle"] = "iiex:item/pattern-casthollowfirenozzle",
    ["casthollowfiretueiron"] = "iiex:item/pattern-casthollowfiretueiron",
    ["casthollowfirecock"] = "iiex:item/pattern-casthollowfirecock",
    ["casttuyere"] = "iiex:item/pattern-casttuyere",
  };

  // Pattern type variant -> its attributes, in emit order.
  private static readonly Dictionary<string, object> Types = new() {
    ["castcanalplate"] = Views(),
    ["castingotmold"] = Views(),
    ["castshankladle"] = Views(),
    ["castflywheelstandardsole"] = Views(hidden: true),
    ["castflywheelspoke"] = Views(),
    ["castflywheelboss"] = Views(),
    ["castflywheellargepedestal"] = Views(hidden: true),
    ["castflywheellargebearer"] = Views(hidden: true),
    ["castflywheellargeendframe"] = Views(hidden: true),
    ["castflywheellargearm"] = Views(),
    ["castflywheellargerim"] = Views(hidden: true),
    ["castflywheellargeboss"] = Views(hidden: true),
    ["castbillets"] = Views(),
    ["castblooms"] = Views(),
    ["castslab"] = Views(hidden: true),
    ["castshaft"] = Views(),
    ["castgearblankpinion"] = Views(),
    ["castgearblankspur"] = Views(hidden: true),
    ["castgearblankbevel"] = Views(hidden: true),
    ["castrollerblanks"] = Views(hidden: true),
    ["castcountercase"] = Views(),
    ["castchequerplates"] = Views(),
    ["castwallbox"] = Views(),
    ["castbearingblock"] = Views(),
    ["castwallboxmain"] = Views(),
    ["castbuckstay"] = Views(),
    ["castgratebars"] = Views(),
    ["castendplates"] = Views(),
    ["castroundflanges"] = Views(),
    ["castsquareflanges"] = Views(),
    ["castcolumnbaseround"] = Views(hidden: true),
    ["castcolumnshaftround"] = Views(),
    ["castcolumnheadround"] = Views(hidden: true),
    ["castcolumnbasesquare"] = Views(hidden: true),
    ["castcolumnshaftsquare"] = Views(),
    ["castcolumnheadsquare"] = Views(hidden: true),
    ["castbracket"] = Views(),
    ["castcasingplates"] = Views(),
    ["castbreastwheelcentre"] = Views(),
    ["castladlesupportlaunder"] = Views(),
    ["castgrating"] = Views(),
    ["caststanchions"] = Views(),
    ["castnewels"] = Views(),
    ["castlongflaskcopesideeast"] = Views(),
    ["castlongflaskcopewest"] = Views(viewKind: "bar", hidden: true),
    ["castlongflaskcopesidemiddle"] = Views(),
    ["castlongflaskcopeendnorth"] = Views(),
    ["castlongflaskcopeendsouth"] = Views(),
    ["castlongflaskcopebar"] = Views(),
    ["castlongflaskcopehinge"] = Views(),
    ["castlongflaskcopeanchor"] = Views(),
    ["castlongflaskdragside"] = Views(hidden: true),
    ["castlongflaskdragcornerl"] = Views(hidden: true),
    ["castlongflaskdragcornerr"] = Views(hidden: true),
    ["castlongflaskdragendnorth"] = Views(),
    ["castlongflaskdragendsouth"] = Views(),
    ["castlongflaskdragbar"] = Views(),
    ["castbellyhelvehelve"] = Views(hidden: true),
    ["castbellyhelvestandard"] = Views(hidden: true),
    ["castbellyhelvecamring"] = Views(),
    ["castbeam"] = Views(hidden: true),
    ["castanvil"] = Views(hidden: true, slotRotation: [-31, -54, 0]),
    ["castpuddlinghearthsides"] = Views(hidden: true),
    ["castpuddlingchimneytop"] = Views(
      slotRotation: [90, 0, -15],
      hidden: true
    ),
    ["castbellyhelvestock"] = Views(),
    ["castbellyhelvepropstand"] = Views(),
    ["castbellyhelveanvil"] = Views(hidden: true),
    ["castbreastwheelshroud"] = Views(),
    ["castbreastwheelringshroud"] = Views(hidden: true),
    ["castbreastwheelbeam"] = Views(),
    ["castbreastwheelshuttle"] = Views(hidden: true),
    ["castbreastwheellargeshroud"] = Views(),
    ["castbreastwheellargeringshroud"] = Views(hidden: true),
    ["castbreastwheellargebeam"] = Views(),
    ["castbreastwheellargemiddlering"] = Views(viewKind: "bar"),
    ["castbreastwheellargestays"] = Views(),
    ["castbreastwheellargeshuttle"] = Views(hidden: true),
    ["casthandwheel"] = Views(),
    ["bushblankbrass"] = Views(),
    ["castpulley1"] = Views(hidden: true),
    ["castpulley2half"] = Views(hidden: true),
    ["castlinegearblank16"] = Views(hidden: true),
    ["castlinegearblank21"] = Views(hidden: true),
    ["castlinegearblank11"] = Views(),
    ["castcouplingbox"] = Views(),
    ["castsoleplatefull"] = Views(),
    ["casttakeoffstandard"] = Views(hidden: true),
    ["castkilncone"] = Views(hidden: true),
    ["castkilnhead"] = Views(hidden: true),
    ["castkilneyeframe"] = Views(hidden: true),
    ["castkilneyedoor"] = Views(),
    ["castkilnringsegment"] = Views(),
    ["castkilnfloorplate"] = Views(),
    ["casttakeoffpitwheel"] = Views(),
    ["castladlestandard"] = Views(hidden: true),
    ["castladlesupportstandard"] = Views(),
    ["castpipestraight"] = Views(),
    ["castpipebend"] = Views(),
    ["castpipetjunction"] = Views(hidden: true),
    ["castpipexjunction"] = Views(hidden: true),
    ["castpipejunction"] = Views(),
    ["castpipecorner"] = Views(),
    ["castpipecap"] = Views(),
    ["castvalveframe"] = Views(
      slotRotation: [-26, -44, -180],
      viewKind: "plate"
    ),
    ["castvalvegate"] = Views(),
    ["castvalvebodymain"] = Views(viewKind: "lump", hidden: true),
    ["castshearsoleplates"] = Views(hidden: true),
    ["castshearbladestandard"] = Views(hidden: true),
    ["castshearsideframes"] = Views(hidden: true),
    ["castshearlever"] = Views(hidden: true),
    ["castbedsection"] = Views(),
    ["castlathesaddle"] = Views(hidden: true),
    ["castlatheheadstock"] = Views(hidden: true),
    ["castlathepoppet"] = Views(hidden: true),
    ["castlathefaceplate"] = Views(),
    ["castshaperframe"] = Views(hidden: true),
    ["castshaperways"] = Views(),
    ["castshaperrocker"] = Views(),
    ["castshaperram"] = Views(hidden: true),
    ["castshapertoolhead"] = Views(hidden: true),
    ["castshaperstandard"] = Views(hidden: true),
    ["castshapertable"] = Views(),
    ["castdrillpresstie"] = Views(),
    ["castdrillpresscolumn"] = Views(hidden: true),
    ["castdrillpresstable"] = Views(),
    ["castdrillpresshead"] = Views(hidden: true),
    ["castdrillpressheadfittings"] = Views(hidden: true),
    ["castdrillpresssleeve"] = Views(),
    ["castdrillpressheadcone"] = Views(),
    ["castdrillpressbasecone"] = Views(),
    ["castdrillpressbrackets"] = Views(),
    ["castlathebrackets"] = Views(),
    ["castslide"] = Views(),
    ["castsoleplatehalf"] = Views(),
    ["castrollingmillbed"] = Views(hidden: true),
    ["castrollingmillstandard"] = Views(hidden: true),
    ["castrollingmillchock"] = Views(),
    ["castrollingmillapron"] = Views(hidden: true),
    ["castrollingmillpinionstand"] = Views(hidden: true),
    ["castnailmachinebasewalls"] = Views(hidden: true),
    ["castnailmachinebasedeck"] = Views(hidden: true),
    ["castnailmachinewheel"] = Views(),
    ["castnailmachinecutter"] = Views(),
    ["castnailmachineramlever"] = Views(hidden: true),
    ["castnailmachineheadingram"] = Views(hidden: true),
    ["castboltcutterbed"] = Views(hidden: true),
    ["castboltcutterhead"] = Views(hidden: true),
    ["castboltcutterlegs"] = Views(),
    ["castboltcutterdiecarriage"] = Views(),
    ["castboltcuttertapcarriage"] = Views(hidden: true),
    ["castrivetmachinebed"] = Views(hidden: true),
    ["castrivetmachineframen"] = Views(hidden: true),
    ["castrivetmachineframes"] = Views(hidden: true),
    ["castrivetmachinerivetblock"] = Views(),
    ["castrivetmachineheadgear"] = Views(),
    ["casthollowfireupright"] = Views(viewKind: "bar"),
    ["casthollowfireframe"] = Views(hidden: true),
    ["casthollowfireroofplate"] = Views(hidden: true),
    ["casthollowfirehearthplates"] = Views(),
    ["casthollowfirefront"] = Views(viewKind: "lump", hidden: true),
    ["casthollowfiredoorpost"] = Views(),
    ["casthollowfirereducer"] = Views(hidden: true),
    ["casthollowfirenozzle"] = Views(viewKind: "lump", hidden: true),
    ["casthollowfiretueiron"] = Views(),
    ["casthollowfirecock"] = Views(hidden: true),
    ["casttuyere"] = Views(),
  };

  /// <summary>Impressions a wooden pattern survives before it wears out, as item durability.</summary>
  public const int WoodenPatternDurability = 240;

  /// <summary>The pattern <c>type</c> variants, in emit order.</summary>
  public static readonly string[] PatternTypes = [.. Types.Keys];

  internal static string? ShapeOf(string type) =>
    PatternShapes.GetValueOrDefault(type);

  /// <summary>The woods the plank-built structures (axle wall, wood stages, bedding floor, ore processing)
  /// are made in.</summary>
  public static readonly string[] PatternWoods =
  [
    "birch",
    "oak",
    "maple",
    "pine",
    "acacia",
    "kapok",
    "baldcypress",
    "larch",
    "redwood",
    "ebony",
    "walnut",
    "purpleheart",
  ];

  /// <summary>The texture keys the pattern shapes paint with; each is mapped to the pattern board's pine.</summary>
  private static readonly string[] ShapeTextureKeys =
  [
    "wood",
    "cast-iron1",
    "steel",
  ];

  /// <summary>The third-person hand transform of the patterns that do not take the computed hold, keyed by the same
  /// type as <see cref="Types"/>.</summary>
  private static readonly Dictionary<string, object> PatternHands = new() {
    ["castpuddlinghearthsides"] = Hand(
      -1.25,
      -1.125,
      2.125,
      0.9375,
      0.8438,
      -1.5938
    ),
    ["castpuddlingchimneytop"] = Hand(
      -1.1667,
      -0.6667,
      2.2917,
      0.875,
      0.5,
      -1.7188
    ),
    ["castvalvegate"] = CastPartItemDefinitions.ValveGateHand,
  };

  // The castings' flat two-hand carry: rotation in degrees, a uniform scale of 0.75.
  private static object Hand(
    double tx,
    double ty,
    double tz,
    double ox,
    double oy,
    double oz
  ) =>
    new {
      translation = new {
        x = tx,
        y = ty,
        z = tz,
      },
      rotation = new {
        x = 13,
        y = -166,
        z = 77,
      },
      origin = new {
        x = ox,
        y = oy,
        z = oz,
      },
      scale = 0.75,
    };

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Itemtype(domain, Types, PatternShapes, PatternHands)];

  /// <summary>Builds a mod's whole <c>pattern</c> itemtype from its own attribute table.</summary>
  /// <param name="hands">The third-person hand transform per type; null or a type not listed leaves the computed
  /// hold.</param>
  public static ExItemDef Itemtype(
    string domain,
    IReadOnlyDictionary<string, object> types,
    IReadOnlyDictionary<string, string> shapes,
    IReadOnlyDictionary<string, object>? hands = null
  ) {
    var byType = new Dictionary<string, object>();
    foreach ((string type, object attributes) in types)
      if (attributes is not Dictionary<string, object> { Count: 0 })
        byType["*-" + type] = attributes;

    var shapeByType = new Dictionary<string, object>();
    foreach ((string type, string shape) in shapes)
      shapeByType["*-" + type] = new { @base = shape };

    var def = ExItemDef
      .Create(domain, "pattern", "casting/pattern")
      // `Shape` is the fallback for a type with no dedicated art.
      .Shape("game:item/plate")
      .RootKey("shapeByType", shapeByType)
      .TextureAll($"{domain}:{PatternBoardItemDefinitions.Texture}")
      .VariantGroup("type", [.. types.Keys])
      .MaxStackSize(1)
      // Durable tool: each ram-up (Imprint) damages it.
      .RootKey("durability", WoodenPatternDurability)
      .RootKey("attributesByType", byType)
      .CreativeCommon("*");
    foreach (string key in ShapeTextureKeys)
      def.Texture(key, $"{domain}:{PatternBoardItemDefinitions.Texture}");
    if (hands is { Count: > 0 })
      def.RootKey(
        "tpHandTransformByType",
        hands.ToDictionary(h => "*-" + h.Key, h => h.Value)
      );
    return def;
  }
}
