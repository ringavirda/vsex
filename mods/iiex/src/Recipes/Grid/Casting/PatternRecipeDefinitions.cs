using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Casting;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Crafting.DesignTable;

namespace IronIndustryExpanded.Recipes.Grid.Casting;

/// <summary>Grid recipes carving sand-casting patterns from a diagram and a knife, one per entry in <see cref="PatternItemDefinitions.PatternTypes"/> and per diagram that plans it, and the core boxes and green cores of <see cref="CoreItemDefinitions.Kinds"/>.</summary>
public class PatternRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>The knife and the two planks of a family member's recipe, as hand-grid cells 1 to 9 read left to
  /// right, top to bottom; the diagram always sits in cell 5.</summary>
  public readonly record struct Layout(int Knife, int Plank1, int Plank2);

  /// <summary>Each family member's layout, distinct from every other member of its diagram and spanning the whole
  /// 3 x 3 grid so the diagram stays in its centre; the planks of two members of one family never share cells, and
  /// no two patterns of one diagram lay their planks in one shape. A pattern type with no entry here or in
  /// <see cref="WidePatterns"/> is cut from two boards in one cell.</summary>
  public static readonly IReadOnlyDictionary<string, Layout> Layouts =
    new Dictionary<string, Layout> {
      ["castcolumnbaseround"] = new(1, 2, 9),
      ["castcolumnshaftround"] = new(1, 3, 8),
      ["castcolumnheadround"] = new(1, 4, 9),
      ["castcolumnbasesquare"] = new(1, 6, 8),
      ["castcolumnshaftsquare"] = new(1, 7, 9),
      ["castcolumnheadsquare"] = new(2, 1, 9),
      ["castbeam"] = new(2, 3, 7),
      ["castbuckstay"] = new(7, 1, 6),
      ["castgratebars"] = new(3, 1, 9),
      ["castanvil"] = new(7, 3, 8),
      ["castbracket"] = new(2, 6, 7),
      ["castgrating"] = new(3, 1, 8),
      ["castwallbox"] = new(3, 2, 7),
      ["castwallboxmain"] = new(7, 1, 3),
      ["caststanchions"] = new(3, 4, 8),
      ["castnewels"] = new(1, 6, 8),
      ["castroundflanges"] = new(3, 4, 7),
      ["castsquareflanges"] = new(9, 1, 2),
      ["castendplates"] = new(4, 3, 9),
      ["castchequerplates"] = new(6, 1, 7),
      ["castcasingplates"] = new(6, 1, 9),
      ["castcanalplate"] = new(6, 3, 7),
      ["castslab"] = new(7, 1, 6),
      ["castbillets"] = new(7, 2, 3),
      ["castblooms"] = new(7, 2, 9),
      ["castrollerblanks"] = new(7, 3, 6),
      ["castshaft"] = new(3, 1, 9),
      ["castgearblankpinion"] = new(7, 3, 9),
      ["castgearblankspur"] = new(8, 1, 6),
      ["castgearblankbevel"] = new(1, 8, 9),
      ["castflywheelstandardsole"] = new(4, 3, 7),
      ["castflywheelspoke"] = new(2, 7, 9),
      ["castflywheelboss"] = new(1, 8, 9),
      ["castflywheellargepedestal"] = new(3, 6, 7),
      ["castflywheellargebearer"] = new(3, 4, 9),
      ["castflywheellargeendframe"] = new(4, 1, 9),
      ["castflywheellargearm"] = new(3, 4, 8),
      ["castflywheellargerim"] = new(3, 4, 7),
      ["castflywheellargeboss"] = new(1, 3, 9),
      ["castbellyhelvehelve"] = new(8, 1, 3),
      ["castbellyhelvestandard"] = new(8, 1, 9),
      ["castbellyhelvecamring"] = new(8, 3, 4),
      ["castpuddlinghearthsides"] = new(9, 1, 6),
      ["castpuddlingchimneytop"] = new(1, 3, 8),
      ["castbellyhelvestock"] = new(1, 6, 9),
      ["castbellyhelvepropstand"] = new(8, 3, 7),
      ["castbellyhelveanvil"] = new(2, 4, 9),
      ["castladlestandard"] = new(8, 1, 9),
      ["castladlesupportstandard"] = new(9, 1, 8),
      ["castbreastwheelshroud"] = new(1, 3, 7),
      ["castbreastwheelringshroud"] = new(7, 1, 3),
      ["castbreastwheelbeam"] = new(1, 6, 7),
      ["castbreastwheelshuttle"] = new(4, 2, 9),
      ["casthandwheel"] = new(7, 2, 6),
      ["bushblankbrass"] = new(6, 1, 8),
      ["castbreastwheellargeshroud"] = new(3, 7, 8),
      ["castbreastwheellargeringshroud"] = new(3, 4, 9),
      ["castbreastwheellargebeam"] = new(1, 3, 9),
      ["castbreastwheellargeshuttle"] = new(1, 6, 8),
      ["castbreastwheellargemiddlering"] = new(3, 1, 9),
      ["castbreastwheellargestays"] = new(6, 2, 7),
      ["castbreastwheelcentre"] = new(1, 6, 9),
      ["castladlesupportlaunder"] = new(1, 3, 7),
      ["castsoleplatefull"] = new(1, 3, 7),
      ["casttakeoffstandard"] = new(3, 2, 7),
      ["casttakeoffpitwheel"] = new(9, 1, 4),
      ["castkilncone"] = new(1, 3, 7),
      ["castkilnhead"] = new(3, 4, 9),
      ["castkilnringsegment"] = new(2, 1, 9),
      ["castkilnfloorplate"] = new(9, 2, 4),
      ["castkilneyeframe"] = new(3, 1, 7),
      ["castkilneyedoor"] = new(1, 7, 9),
      ["castpulley1"] = new(2, 3, 7),
      ["castpulley2half"] = new(2, 7, 9),
      ["castlinegearblank16"] = new(9, 1, 8),
      ["castlinegearblank21"] = new(9, 3, 4),
      ["castlinegearblank11"] = new(7, 3, 8),
      ["castpipestraight"] = new(1, 2, 9),
      ["castpipebend"] = new(1, 3, 8),
      ["castpipetjunction"] = new(1, 4, 9),
      ["castpipexjunction"] = new(1, 6, 8),
      ["castpipejunction"] = new(1, 3, 7),
      ["castpipecorner"] = new(1, 3, 9),
      ["castpipecap"] = new(1, 8, 9),
      ["castvalveframe"] = new(1, 2, 9),
      ["castvalvegate"] = new(1, 3, 8),
      ["castvalvebodymain"] = new(1, 4, 9),
      ["castshearsoleplates"] = new(9, 1, 2),
      ["castshearbladestandard"] = new(1, 7, 9),
      ["castshearsideframes"] = new(9, 3, 4),
      ["castshearlever"] = new(1, 6, 8),
      ["castbedsection"] = new(1, 2, 9),
      ["castlathesaddle"] = new(1, 3, 8),
      ["castlatheheadstock"] = new(1, 4, 9),
      ["castlathepoppet"] = new(2, 1, 9),
      ["castlathefaceplate"] = new(2, 3, 7),
      ["castshaperframe"] = new(9, 1, 2),
      ["castshaperways"] = new(7, 1, 3),
      ["castshaperrocker"] = new(7, 3, 4),
      ["castshaperram"] = new(9, 2, 4),
      ["castshapertoolhead"] = new(9, 1, 4),
      ["castshaperstandard"] = new(1, 3, 7),
      ["castshapertable"] = new(3, 2, 7),
      ["castdrillpresstie"] = new(9, 1, 2),
      ["castdrillpresscolumn"] = new(9, 1, 6),
      ["castdrillpresstable"] = new(9, 1, 7),
      ["castdrillpresshead"] = new(9, 1, 8),
      ["castdrillpressheadfittings"] = new(9, 2, 4),
      ["castdrillpresssleeve"] = new(9, 3, 4),
      ["castdrillpressheadcone"] = new(9, 1, 3),
      ["castdrillpressbasecone"] = new(7, 1, 9),
      ["castdrillpressbrackets"] = new(9, 1, 4),
      ["castlathebrackets"] = new(9, 1, 4),
      ["castslide"] = new(9, 1, 7),
      ["castsoleplatehalf"] = new(3, 7, 8),
      ["castrollingmillbed"] = new(9, 1, 2),
      ["castrollingmillstandard"] = new(9, 1, 4),
      ["castrollingmillchock"] = new(8, 1, 6),
      ["castrollingmillapron"] = new(8, 3, 4),
      ["castrollingmillpinionstand"] = new(7, 2, 9),
      ["castnailmachinebasewalls"] = new(1, 2, 9),
      ["castnailmachinebasedeck"] = new(1, 6, 7),
      ["castnailmachinewheel"] = new(2, 1, 9),
      ["castnailmachinecutter"] = new(9, 1, 2),
      ["castnailmachineramlever"] = new(9, 2, 4),
      ["castnailmachineheadingram"] = new(3, 1, 7),
      ["castboltcutterbed"] = new(1, 2, 9),
      ["castboltcutterhead"] = new(1, 3, 8),
      ["castboltcutterlegs"] = new(9, 1, 4),
      ["castboltcutterdiecarriage"] = new(9, 1, 2),
      ["castboltcuttertapcarriage"] = new(9, 2, 4),
      ["castrivetmachinebed"] = new(1, 2, 9),
      ["castrivetmachineframen"] = new(1, 3, 7),
      ["castrivetmachineframes"] = new(1, 3, 8),
      ["castrivetmachinerivetblock"] = new(1, 7, 9),
      ["castrivetmachineheadgear"] = new(1, 8, 9),
      ["casthollowfireupright"] = new(1, 2, 9),
      ["casthollowfireframe"] = new(1, 3, 7),
      ["casthollowfireroofplate"] = new(1, 3, 9),
      ["casthollowfirehearthplates"] = new(1, 4, 9),
      ["casthollowfirefront"] = new(1, 7, 9),
      ["casthollowfiredoorpost"] = new(3, 4, 8),
      ["casthollowfirereducer"] = new(1, 2, 9),
      ["casthollowfirenozzle"] = new(1, 3, 7),
      ["casthollowfiretueiron"] = new(1, 3, 8),
      ["casthollowfirecock"] = new(1, 3, 9),
      ["casttuyere"] = new(1, 2, 9),
    };

  /// <summary>The bench patterns of the long flask's castings, one board a <c>P</c>, rows joined by commas: each is as
  /// small as its two boards span, at least four cells one way, and no two are one shape moved on the grid.</summary>
  public static readonly IReadOnlyDictionary<string, string> WidePatterns =
    new Dictionary<string, string> {
      ["castlongflaskcopesideeast"] = "P,_,_,_,P",
      ["castlongflaskcopewest"] = "P,_,_,P",
      ["castlongflaskcopesidemiddle"] = "P_,__,__,__,_P",
      ["castlongflaskcopeendnorth"] = "_P,__,__,P_",
      ["castlongflaskcopeendsouth"] = "P_,__,__,_P",
      ["castlongflaskcopebar"] = "_P,__,__,__,P_",
      ["castlongflaskcopehinge"] = "P____,_____,_____,_____,____P",
      ["castlongflaskcopeanchor"] = "____P,_____,_____,_____,P____",
      ["castlongflaskdragside"] = "P___P",
      ["castlongflaskdragcornerl"] = "P___,___P",
      ["castlongflaskdragcornerr"] = "___P,P___",
      ["castlongflaskdragendnorth"] = "P__P",
      ["castlongflaskdragendsouth"] = "P____,____P",
      ["castlongflaskdragbar"] = "____P,P____",
    };

  /// <summary>The knife and the three planks of a core box's recipe, as grid cells.</summary>
  public readonly record struct CoreBoxLayout(
    int Knife,
    int Plank1,
    int Plank2,
    int Plank3
  );

  /// <summary>Each core kind's core box layout under its <see cref="CoreDiagrams"/>, distinct from every other kind's
  /// and spanning the whole 3 x 3 grid with the diagram in cell 5; no two kinds lay their planks in one shape.</summary>
  public static readonly IReadOnlyDictionary<
    string,
    CoreBoxLayout
  > CoreBoxLayouts = new Dictionary<string, CoreBoxLayout> {
    ["castpipestraight"] = new(1, 2, 9, 7),
    ["castpipebend"] = new(1, 3, 8, 7),
    ["castpipetjunction"] = new(1, 4, 9, 3),
    ["castpipexjunction"] = new(1, 6, 8, 7),
    ["castpipejunction"] = new(1, 4, 7, 9),
    ["castpipecorner"] = new(1, 2, 6, 9),
    ["castcolumnround"] = new(1, 2, 8, 6),
    ["castcolumnsquare"] = new(1, 4, 8, 3),
    ["casthollowfirereducer"] = new(2, 1, 7, 9),
    ["casthollowfirenozzle"] = new(2, 1, 3, 9),
    ["casthollowfiretueiron"] = new(2, 1, 3, 8),
    ["casthollowfirecock"] = new(2, 4, 6, 9),
    ["casttuyere"] = new(2, 1, 3, 7),
    ["castshaperram"] = new(2, 4, 6, 8),
    ["castdrillpresscolumn"] = new(3, 1, 2, 7),
    ["castdrillpresshead"] = new(9, 1, 2, 3),
    ["castvalvebodymain"] = new(1, 2, 4, 9),
  };

  /// <summary>The diagrams a core kind's box is carved under: those its casting's pattern is on, the column diagram for
  /// the two column cores, which no one pattern names.</summary>
  /// <exception cref="ArgumentOutOfRangeException">The kind is neither a pattern type nor a column core.</exception>
  public static string[] CoreDiagrams(string core) =>
    core is "castcolumnround" or "castcolumnsquare" ? ["item-column"]
    : PatternItemDefinitions.PatternTypes.Contains(core)
      ? DiagramItemDefinitions.PatternDiagrams(core)
    : throw new ArgumentOutOfRangeException(
      nameof(core),
      core,
      "no diagram carves this core box"
    );

  /// <summary>The 3 x 3 ingredient pattern of <paramref name="layout"/>, rows joined by commas.</summary>
  public static string LayoutPattern(Layout layout) =>
    CellPattern(layout.Knife, layout.Plank1, layout.Plank2);

  /// <summary>The 3 x 3 ingredient pattern of <paramref name="layout"/>, rows joined by commas.</summary>
  public static string LayoutPattern(CoreBoxLayout layout) =>
    CellPattern(layout.Knife, layout.Plank1, layout.Plank2, layout.Plank3);

  private static string CellPattern(int knife, params int[] planks) {
    char[] cells = new char[9];
    for (int i = 0; i < 9; i++)
      cells[i] = (i + 1) switch {
        5 => 'D',
        var c when c == knife => 'K',
        var c when planks.Contains(c) => 'P',
        _ => '_',
      };
    return $"{new string(cells, 0, 3)},{new string(cells, 3, 3)},{new string(cells, 6, 3)}";
  }

  /// <summary>The 3 x 3 ingredient pattern of <paramref name="layout"/> as the bench lays it: the planks alone,
  /// the diagram's and the knife's cells empty.</summary>
  public static string BenchPattern(Layout layout) =>
    LayoutPattern(layout).Replace('D', '_').Replace('K', '_');

  /// <summary>The planks-only bench pattern of a core box's <paramref name="layout"/>.</summary>
  public static string BenchPattern(CoreBoxLayout layout) =>
    LayoutPattern(layout).Replace('D', '_').Replace('K', '_');

  public static IEnumerable<ExRecipeDef> Definitions(string domain) {
    var def = ExRecipeDef.Create(domain, "grid", "pattern");
    foreach (string type in PatternItemDefinitions.PatternTypes) {
      string[] diagrams = DiagramItemDefinitions.PatternDiagrams(type);
      foreach (string diagram in diagrams) {
        string? bench =
          Layouts.TryGetValue(type, out Layout layout) ? BenchPattern(layout)
          : WidePatterns.TryGetValue(type, out string? wide) ? wide
          : null;
        string[] rows = (bench ?? "P").Split(',');
        string from = diagrams.Length > 1 ? diagram : "diagram";
        def = def.Grid(r =>
          r.Name($"Pattern ({type}, from {from})")
            .Pattern(bench ?? "P")
            .Size(rows[0].Length, rows.Length)
            .Diagram($"iiex:diagram-{diagram}")
            .Ingredient(
              "P",
              i =>
                i.Item($"iiex:{PatternBoardItemDefinitions.Code}")
                  .Quantity(bench != null ? 1 : 2)
            )
            .OutputItem($"iiex:pattern-{type}", 1)
        );
      }
    }
    return [def, CoreBoxes(domain), GreenCores(domain)];
  }

  private static ExRecipeDef CoreBoxes(string domain) {
    var def = ExRecipeDef.Create(domain, "grid", "corebox");
    foreach (string core in CoreItemDefinitions.Kinds) {
      CoreBoxLayout layout = CoreBoxLayouts[core];
      string[] diagrams = CoreDiagrams(core);
      foreach (string diagram in diagrams) {
        string from = diagrams.Length > 1 ? $", from {diagram}" : "";
        def = def.Grid(r =>
          r.Name($"Core box ({core}{from})")
            .Pattern(BenchPattern(layout))
            .Size(3, 3)
            .Diagram($"iiex:diagram-{diagram}")
            .Ingredient(
              "P",
              i =>
                i.Item($"iiex:{PatternBoardItemDefinitions.Code}").Quantity(1)
            )
            .OutputItem($"iiex:corebox-{core}", 1)
        );
      }
    }
    return def;
  }

  private static ExRecipeDef GreenCores(string domain) {
    var def = ExRecipeDef.Create(domain, "grid", "greensandcore");
    foreach (string core in CoreItemDefinitions.Kinds)
      def = def.Grid(r =>
        r.Name($"Green sand core ({core})")
          .Pattern("BS")
          .Size(2, 1)
          .Raw("shapeless", true)
          .Ingredient("B", i => i.Item($"iiex:corebox-{core}").Tool())
          .Ingredient(
            "S",
            i => i.Item($"iiex:{GreenSandItemDefinitions.Code}").Quantity(1)
          )
          .OutputItem($"iiex:greensandcore-{core}", 1)
      );
    return def;
  }
}
