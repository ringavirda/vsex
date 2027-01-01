using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Storage;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.DesignTable;

/// <summary>
/// Code-first itemtype for the iiex crafting diagrams: one <c>iiex:diagram</c> item with a <c>type</c>
/// variant per plan iiex owns. The design table drafts every type from a drawing medium and
/// parchment, and every type is in the creative inventory.
/// </summary>
public class DiagramItemDefinitions : IExItemDefProvider {
  // Each name is both the variant state and the diag-{name} texture (assets/iiex/textures/item/diagram/).
  // Structure diagrams: the plans for placeable blocks.
  private static readonly string[] StructureTypes =
  [
    "pipe-riveted",
    "pipe-cast",
    "pipe-fittings",
    "molten-canal",
    "shankladle",
    "molten-sandbed",
    "molten-smallflask",
    // Spelled out, not generated: the type name is the texture name.
    "furnace-blast",
    "furnace-cupola",
    "furnace-hollowfire",
    "furnace-hollowfire-flue",
    "furnace-twintubblower",
    "smokestack",
    "hopper-top",
    "ore-beddingfloor",
    // Type names follow the block codes.
    "mpenergy-flywheel",
    "mpenergy-disengagingcoupling",
    "mpenergy-takeoff",
    "drillingpress",
  ];

  /// <summary>Pattern types planned by the diagrams of the item or machine they are a part of rather than
  /// by an <c>item-</c> one, mapped to those diagrams' types.</summary>
  public static readonly IReadOnlyDictionary<
    string,
    string[]
  > ComponentDiagrams = new Dictionary<string, string[]> {
    ["castcountercase"] = ["strokecounter"],
    ["castflywheelstandardsole"] = ["mpenergy-flywheel"],
    ["castflywheelboss"] = ["mpenergy-flywheel"],
    ["castflywheelspoke"] = ["mpenergy-flywheel"],
    ["castflywheellargepedestal"] = ["mpenergy-flywheel"],
    ["castflywheellargebearer"] = ["mpenergy-flywheel"],
    ["castflywheellargeendframe"] = ["mpenergy-flywheel"],
    ["castflywheellargearm"] = ["mpenergy-flywheel"],
    ["castflywheellargerim"] = ["mpenergy-flywheel"],
    ["castflywheellargeboss"] = ["mpenergy-flywheel"],
    ["castbellyhelvehelve"] = ["bellyhelve"],
    ["castbellyhelvestandard"] = ["bellyhelve"],
    ["castbellyhelvecamring"] = ["bellyhelve"],
    ["castpuddlinghearthsides"] = ["furnace-puddlinghearth"],
    ["castpuddlingchimneytop"] = ["furnace-puddlinghearth"],
    ["castbellyhelvestock"] = ["bellyhelve"],
    ["castbellyhelvepropstand"] = ["bellyhelve"],
    ["castbellyhelveanvil"] = ["bellyhelve"],
    ["castladlestandard"] = ["molten-ladle"],
    ["castladlesupportstandard"] = ["molten-ladle"],
    ["castladlesupportlaunder"] = ["molten-ladle"],
    ["castshankladle"] = ["shankladle"],
    ["castbearingblock"] = ["bearing-plain"],
    ["bushblankbrass"] = ["bearing-plain"],
    ["castlongflaskcopesideeast"] = ["molten-smallflask"],
    ["castlongflaskcopewest"] = ["molten-smallflask"],
    ["castlongflaskcopesidemiddle"] = ["molten-smallflask"],
    ["castlongflaskcopeendnorth"] = ["molten-smallflask"],
    ["castlongflaskcopeendsouth"] = ["molten-smallflask"],
    ["castlongflaskcopebar"] = ["molten-smallflask"],
    ["castlongflaskcopehinge"] = ["molten-smallflask"],
    ["castlongflaskcopeanchor"] = ["molten-smallflask"],
    ["castlongflaskdragside"] = ["molten-smallflask"],
    ["castlongflaskdragcornerl"] = ["molten-smallflask"],
    ["castlongflaskdragcornerr"] = ["molten-smallflask"],
    ["castlongflaskdragendnorth"] = ["molten-smallflask"],
    ["castlongflaskdragendsouth"] = ["molten-smallflask"],
    ["castlongflaskdragbar"] = ["molten-smallflask"],
    ["castbreastwheelshroud"] = ["mpenergy-breastwheel"],
    ["castbreastwheelringshroud"] = ["mpenergy-breastwheel"],
    ["castbreastwheelbeam"] = ["mpenergy-breastwheel"],
    ["castbreastwheelshuttle"] = ["mpenergy-breastwheel"],
    ["castbreastwheellargeshroud"] = ["mpenergy-breastwheel"],
    ["castbreastwheellargeringshroud"] = ["mpenergy-breastwheel"],
    ["castbreastwheellargebeam"] = ["mpenergy-breastwheel"],
    ["castbreastwheellargeshuttle"] = ["mpenergy-breastwheel"],
    ["castbreastwheellargemiddlering"] = ["mpenergy-breastwheel"],
    ["castbreastwheellargestays"] = ["mpenergy-breastwheel"],
    ["castbreastwheelcentre"] = ["mpenergy-breastwheel"],
    ["casthandwheel"] = ["mpenergy-breastwheel", "pipe-fittings"],
    ["castcouplingbox"] = ["mpenergy-disengagingcoupling", "mpenergy-takeoff"],
    ["castsoleplatefull"] =
    [
      "mpenergy-takeoff",
      "furnace-puddlinghearth",
      "drillingpress",
    ],
    ["casttakeoffstandard"] = ["mpenergy-takeoff"],
    ["casttakeoffpitwheel"] = ["mpenergy-takeoff"],
    ["castkilncone"] = ["furnace-kiln"],
    ["castkilnhead"] = ["furnace-kiln"],
    ["castkilnringsegment"] = ["furnace-kiln"],
    ["castkilnfloorplate"] = ["furnace-kiln"],
    ["castkilneyeframe"] = ["furnace-kiln"],
    ["castkilneyedoor"] = ["furnace-kiln"],
    ["casthollowfireupright"] = ["furnace-hollowfire"],
    ["casthollowfireframe"] = ["furnace-hollowfire"],
    ["casthollowfireroofplate"] = ["furnace-hollowfire"],
    ["casthollowfirehearthplates"] = ["furnace-hollowfire"],
    ["casthollowfirefront"] = ["furnace-hollowfire"],
    ["casthollowfiredoorpost"] = ["furnace-hollowfire"],
    ["casthollowfirereducer"] = ["furnace-hollowfireair"],
    ["casthollowfirenozzle"] = ["furnace-hollowfireair"],
    ["casthollowfiretueiron"] = ["furnace-hollowfireair"],
    ["casthollowfirecock"] = ["furnace-hollowfireair"],
    ["casttuyere"] = ["furnace-blast", "furnace-cupola"],
    ["castpipestraight"] = ["pipe-cast"],
    ["castpipebend"] = ["pipe-cast"],
    ["castpipetjunction"] = ["pipe-cast"],
    ["castpipexjunction"] = ["pipe-cast"],
    ["castpipejunction"] = ["pipe-cast"],
    ["castpipecorner"] = ["pipe-cast"],
    ["castpipecap"] = ["pipe-cast"],
    ["castvalveframe"] = ["pipe-fittings"],
    ["castvalvegate"] = ["pipe-fittings"],
    ["castvalvebodymain"] = ["pipe-fittings"],
    ["castshearsoleplates"] = ["shear"],
    ["castshearbladestandard"] = ["shear"],
    ["castshearsideframes"] = ["shear"],
    ["castshearlever"] = ["shear"],
    ["castbedsection"] = ["lathe"],
    ["castlathesaddle"] = ["lathe"],
    ["castlatheheadstock"] = ["lathe"],
    ["castlathepoppet"] = ["lathe"],
    ["castlathefaceplate"] = ["lathe"],
    ["castshaperframe"] = ["shaper"],
    ["castshaperways"] = ["shaper"],
    ["castshaperrocker"] = ["shaper"],
    ["castshaperram"] = ["shaper"],
    ["castshapertoolhead"] = ["shaper"],
    ["castshaperstandard"] = ["shaper"],
    ["castshapertable"] = ["shaper"],
    ["castdrillpresstie"] = ["drillingpress"],
    ["castdrillpresscolumn"] = ["drillingpress"],
    ["castdrillpresstable"] = ["drillingpress"],
    ["castdrillpresshead"] = ["drillingpress"],
    ["castdrillpressheadfittings"] = ["drillingpress"],
    ["castdrillpresssleeve"] = ["drillingpress"],
    ["castdrillpressheadcone"] = ["drillingpress"],
    ["castdrillpressbasecone"] = ["drillingpress"],
    ["castdrillpressbrackets"] = ["drillingpress"],
    ["castlathebrackets"] = ["lathe"],
    ["castslide"] = ["lathe", "shaper"],
    ["castsoleplatehalf"] = ["lathe"],
    ["castrollingmillbed"] = ["rollingmill"],
    ["castrollingmillstandard"] = ["rollingmill"],
    ["castrollingmillchock"] = ["rollingmill"],
    ["castrollingmillapron"] = ["rollingmill"],
    ["castrollingmillpinionstand"] = ["rollingmill"],
    ["castnailmachinebasewalls"] = ["nailcutter"],
    ["castnailmachinebasedeck"] = ["nailcutter"],
    ["castnailmachinewheel"] = ["nailcutter"],
    ["castnailmachinecutter"] = ["nailcutter"],
    ["castnailmachineramlever"] = ["nailcutter"],
    ["castnailmachineheadingram"] = ["nailcutter"],
    ["castboltcutterbed"] = ["boltcutter"],
    ["castboltcutterhead"] = ["boltcutter"],
    ["castboltcutterlegs"] = ["boltcutter"],
    ["castboltcutterdiecarriage"] = ["boltcutter"],
    ["castboltcuttertapcarriage"] = ["boltcutter"],
    ["castrivetmachinebed"] = ["riveter"],
    ["castrivetmachineframen"] = ["riveter"],
    ["castrivetmachineframes"] = ["riveter"],
    ["castrivetmachinerivetblock"] = ["riveter"],
    ["castrivetmachineheadgear"] = ["riveter"],
  };

  /// <summary>Casting families: each member pattern type mapped to its family, whose <c>item-{family}</c>
  /// diagram plans every member and whose grid layout picks the pattern
  /// (<see cref="IronIndustryExpanded.Recipes.Grid.Casting.PatternRecipeDefinitions.Layouts"/>). A family diagram is
  /// a variant once one of its members is a pattern type.</summary>
  public static readonly IReadOnlyDictionary<string, string> PatternFamilies =
    new Dictionary<string, string> {
      ["castcolumnbaseround"] = "column",
      ["castcolumnshaftround"] = "column",
      ["castcolumnheadround"] = "column",
      ["castcolumnbasesquare"] = "column",
      ["castcolumnshaftsquare"] = "column",
      ["castcolumnheadsquare"] = "column",
      ["castbeam"] = "structural",
      ["castbuckstay"] = "structural",
      ["castgratebars"] = "structural",
      ["castbracket"] = "structural",
      ["castgrating"] = "structural",
      ["castwallbox"] = "structural",
      ["castwallboxmain"] = "structural",
      ["caststanchions"] = "structural",
      ["castnewels"] = "structural",
      ["castroundflanges"] = "structural",
      ["castsquareflanges"] = "structural",
      ["castendplates"] = "structural",
      ["castchequerplates"] = "plate",
      ["castcasingplates"] = "plate",
      ["castcanalplate"] = "plate",
      ["castslab"] = "stock",
      ["castbillets"] = "stock",
      ["castblooms"] = "stock",
      ["castrollerblanks"] = "stock",
      ["castshaft"] = "gearblank",
      ["castgearblankpinion"] = "gearblank",
      ["castgearblankspur"] = "gearblank",
      ["castgearblankbevel"] = "gearblank",
      ["castpulley1"] = "gearblank",
      ["castpulley2half"] = "gearblank",
      ["castlinegearblank16"] = "gearblank",
      ["castlinegearblank21"] = "gearblank",
      ["castlinegearblank11"] = "gearblank",
    };

  /// <summary>The diagram types that plan <paramref name="patternType"/>'s casting: its component
  /// diagrams, else its family's <c>item-{family}</c>, else its own <c>item-{type}</c>.</summary>
  public static string[] PatternDiagrams(string patternType) =>
    ComponentDiagrams.TryGetValue(patternType, out string[]? diagrams)
      ? diagrams
      :
      [
        "item-"
          + (
            PatternFamilies.TryGetValue(patternType, out string? family)
              ? family
              : patternType
          ),
      ];

  // Pattern diagrams: one per family or lone sand-casting pattern, derived from the pattern list. The
  // "item-" prefix keeps them apart from the component and structure diagrams.
  private static readonly string[] PatternDiagramTypes =
  [
    .. PatternItemDefinitions
      .PatternTypes.Where(t => !ComponentDiagrams.ContainsKey(t))
      .SelectMany(PatternDiagrams)
      .Distinct(),
  ];

  // Component diagrams: the plans for items assembled from parts, not for placeable blocks.
  private static readonly string[] ComponentTypes =
  [
    .. ComponentDiagrams.Values.SelectMany(d => d),
  ];

  // Schematics: the roll sets the lathe turns, drafted at the table and held in the off hand when the lathe cut begins.
  private static readonly string[] SchematicTypes =
  [
    "item-rollersflat-top",
    "item-rollersflat-bottom",
    "item-rollersgrooved-top",
    "item-rollersgrooved-bottom",
    "item-rollersflatwide",
  ];

  private static readonly string[] Types =
  [
    .. StructureTypes
      .Concat(ComponentTypes)
      .Concat(SchematicTypes)
      .Concat(PatternDiagramTypes)
      .Distinct(),
  ];

  // Each type's place on the design table, emitted as its design attribute. A stage of 0 is written as none.
  private static readonly Dictionary<
    string,
    (string Trade, int Stage, string Kind, string[] Systems)
  > Designs = new() {
    ["furnace-blast"] = ("furnaces", 3, "multiblock", ["air", "molten"]),
    ["furnace-cupola"] = ("furnaces", 3, "multiblock", ["air", "molten"]),
    ["furnace-twintubblower"] = (
      "furnaces",
      3,
      "megablock",
      ["vanillamp", "air"]
    ),
    ["furnace-puddlinghearth"] = ("furnaces", 5, "megablock", []),
    ["furnace-hollowfireair"] = ("furnaces", 7, "set", ["air"]),
    ["furnace-hollowfire"] = ("furnaces", 7, "megablock", ["fire", "air"]),
    ["furnace-hollowfire-flue"] = ("furnaces", 0, "refit", ["fire"]),
    ["furnace-kiln"] = ("furnaces", 0, "multiblock", ["fire"]),
    ["ore-beddingfloor"] = ("furnaces", 3, "megablock", ["items"]),
    ["smokestack"] = ("furnaces", 7, "multiblock", []),
    ["molten-canal"] = ("casting", 1, "set", ["molten"]),
    ["item-castanvil"] = ("casting", 3, "item", []),
    ["item-plate"] = ("casting", 3, "item", []),
    ["item-column"] = ("casting", 0, "item", []),
    ["molten-smallflask"] = ("casting", 3, "set", ["molten"]),
    ["item-castingotmold"] = ("casting", 3, "item", []),
    ["item-stock"] = ("forming", 7, "item", []),
    ["molten-sandbed"] = ("casting", 3, "megablock", ["molten"]),
    ["item-structural"] = ("casting", 3, "item", []),
    ["molten-ladle"] = ("casting", 0, "megablock", ["molten"]),
    ["shankladle"] = ("casting", 0, "item", ["molten"]),
    ["mpenergy-breastwheel"] = ("power", 4, "megablock", ["mpenergy", "water"]),
    ["mpenergy-disengagingcoupling"] = ("power", 4, "megablock", ["mpenergy"]),
    ["mpenergy-flywheel"] = ("power", 4, "megablock", ["mpenergy"]),
    ["bearing-plain"] = ("power", 4, "item", []),
    ["item-gearblank"] = ("power", 4, "item", []),
    ["mpenergy-takeoff"] = ("power", 0, "megablock", ["mpenergy", "vanillamp"]),
    ["drillingpress"] = ("machinetools", 6, "megablock", ["mpenergy"]),
    ["lathe"] = ("machinetools", 6, "megablock", ["mpenergy"]),
    ["shaper"] = ("machinetools", 6, "megablock", ["mpenergy"]),
    ["bellyhelve"] = ("forming", 5, "megablock", ["mpenergy"]),
    ["boltcutter"] = ("forming", 7, "megablock", ["mpenergy"]),
    ["item-rollersflat-bottom"] = ("forming", 7, "item", []),
    ["item-rollersflat-top"] = ("forming", 7, "item", []),
    ["item-rollersgrooved-bottom"] = ("forming", 7, "item", []),
    ["item-rollersgrooved-top"] = ("forming", 7, "item", []),
    ["riveter"] = ("forming", 7, "megablock", ["mpenergy"]),
    ["nailcutter"] = ("forming", 7, "megablock", ["mpenergy"]),
    ["rollingmill"] = ("forming", 7, "megablock", ["mpenergy"]),
    ["shear"] = ("forming", 7, "megablock", ["mpenergy"]),
    ["item-rollersflatwide"] = ("forming", 7, "item", []),
    ["pipe-cast"] = ("pipes", 8, "set", ["steam", "water", "air"]),
    ["pipe-fittings"] = ("pipes", 8, "set", ["steam", "water", "air"]),
    ["pipe-riveted"] = ("pipes", 8, "set", ["steam", "water", "air"]),
    ["strokecounter"] = ("benches", 0, "item", []),
    ["hopper-top"] = ("benches", 0, "block", []),
  };

  // The box of the rolled scroll shape the rack draws, in voxels.
  private static readonly Cuboidf ScrollBounds = new(1.99f, 0, 7, 14, 2, 9.1f);

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Itemtype(domain, Types)];

  /// <summary>Builds a mod's whole <c>diagram</c> itemtype over <paramref name="types"/>. Each type
  /// needs a <c>{domain}:item/diagram/diag-{type}</c> texture; a missing one renders untextured. A type
  /// iiex ships carries its <c>design</c> attribute (<see cref="DiagramTypes"/>); any other type is listed
  /// under the design table's Other until the caller adds one with
  /// <see cref="ExItemDef.AttributeByType"/> under <c>designByType</c>.</summary>
  public static ExItemDef Itemtype(string domain, IEnumerable<string> types) {
    string[] states = [.. types];
    ExItemDef item = ExStorage
      .ScrollRack(
        ExStorage.Exempt(
          ExItemDef.Create(domain, "diagram", "casting/diagram"),
          "scroll rack"
        ),
        ExRolledSheet.DefaultShape,
        ScrollBounds
      )
      .Class<ItemDiagram>()
      // Shared folded-sheet shape in exlib: parchment base plus the per-type drawing on the paper face.
      .Shape("exlib:item/diag-base")
      .Texture(
        "paper",
        "exlib:item/diagram/paper",
        $"{domain}:item/diagram/diag-{{type}}"
      )
      .VariantGroup("type", states)
      .MaxStackSize(64)
      .StorageFlags(257)
      .MaterialDensity(100)
      .Views(ItemViewKind.Plate, guiRotation: new Vec3d(-120, 0, -135))
      .TpHandTransform(
        -1.7903,
        0.2173,
        -0.0887,
        -90,
        -75,
        -60,
        0.4407,
        0,
        0.0666,
        0.45
      )
      .CreativeCommon("*");
    foreach (string type in states)
      if (Designs.TryGetValue(type, out var design))
        item.AttributeByType(
          DiagramTypes.DesignAttribute + "ByType",
          "diagram-" + type,
          DesignOf(design.Trade, design.Stage, design.Kind, design.Systems)
        );
    return item;
  }

  private static JObject DesignOf(
    string trade,
    int stage,
    string kind,
    string[] systems
  ) {
    var design = new JObject { ["trade"] = trade };
    if (stage > 0)
      design["stage"] = stage;
    design["kind"] = kind;
    design["systems"] = new JArray(systems);
    return design;
  }
}
