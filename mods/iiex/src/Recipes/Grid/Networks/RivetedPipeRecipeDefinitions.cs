using System.Collections.Generic;
using ExpandedLib.Definitions;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Networks;

/// <summary>Bench recipes for the riveted pipe tier: the six segments as a set under <c>iiex:diagram-pipe-riveted</c>, the arms laid round it in plate and rivets, and under <c>iiex:diagram-pipe-fittings</c> the two passthroughs, a straight or a bend walled in two bricks, the riveted valve, a straight with the gate's cast frame and gate above it, and the cast valve, a handwheel, brass bush, turned rod, turned body and bolts.</summary>
public class RivetedPipeRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>One segment's layout in the workbench's 5 x 5 grid: <c>P</c> the plate, <c>N</c> the rivets, <c>D</c> the diagram, which sits in the bench's diagram slot and leaves the plate in its cell.</summary>
  private sealed record Member(
    string Name,
    string Pattern,
    int Rivets,
    int Yield,
    string Output
  );

  private static readonly Member[] Members =
  [
    new(
      "Straight",
      "_____,_____,NPDPN,_____,_____",
      4,
      4,
      "iiex:pipe-riveted-straight-ns"
    ),
    new(
      "Bend",
      "_____,_____,NPD__,__P__,__N__",
      8,
      2,
      "iiex:pipe-riveted-bend-nw"
    ),
    new(
      "TJunction",
      "_____,_____,NPDPN,__P__,__N__",
      12,
      3,
      "iiex:pipe-riveted-tjunction-uns"
    ),
    new(
      "XJunction",
      "__N__,__P__,NPDPN,__P__,__N__",
      16,
      4,
      "iiex:pipe-riveted-xjunction-nswe"
    ),
    new(
      "Junction",
      "N_N__,_PP__,NPDPN,__PP_,__N_N",
      24,
      6,
      "iiex:pipe-riveted-junction-nsweud"
    ),
    new(
      "Corner",
      "N____,_P___,NPD__,__P__,__N__",
      12,
      3,
      "iiex:pipe-riveted-corner-unw"
    ),
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "pipes-riveted");
    foreach (Member m in Members)
      def = def.Grid(r =>
        r.Name($"Piping ({m.Name})")
          .Pattern(Laid(m.Pattern, 'P'))
          .Size(5, 5)
          .Diagram("iiex:diagram-pipe-riveted")
          .Ingredient("P", IronPlate(1))
          .Ingredient("N", Rivets(domain, m.Rivets))
          .OutputBlock(m.Output, m.Yield)
      );
    ExRecipeDef fittings = ExRecipeDef
      .Create(domain, "grid", "pipe-fittings")
      .Grid(r =>
        r.Name("Riveted Pipe Passthrough (Straight)")
          .Pattern("_____,__B__,_S___,__B__,_____")
          .Size(5, 5)
          .Diagram("iiex:diagram-pipe-fittings")
          .Ingredient("B", CastPipeRecipeDefinitions.Brick(1))
          .Ingredient(
            "S",
            i => i.Block($"{domain}:pipe-riveted-straight-*").Quantity(1)
          )
          .OutputBlock("iiex:pipe-riveted-passthrough-{brick}-ns")
      )
      .Grid(r =>
        r.Name("Riveted Pipe Passthrough (Bend)")
          .Pattern("_____,__B__,_S___,__B__,_____")
          .Size(5, 5)
          .Diagram("iiex:diagram-pipe-fittings")
          .Ingredient("B", CastPipeRecipeDefinitions.Brick(1))
          .Ingredient(
            "S",
            i => i.Block($"{domain}:pipe-riveted-bend-*").Quantity(1)
          )
          .OutputBlock("iiex:pipe-riveted-passthroughbend-{brick}-nw")
      )
      .Grid(r =>
        r.Name("Riveted Pipe Valve")
          .Pattern("__G__,__F__,_S___,_____,_____")
          .Size(5, 5)
          .Diagram("iiex:diagram-pipe-fittings")
          .Ingredient("G", i => i.Item($"{domain}:cast-valve-gate").Quantity(1))
          .Ingredient(
            "F",
            i => i.Item($"{domain}:cast-valve-frame").Quantity(1)
          )
          .Ingredient(
            "S",
            i => i.Block($"{domain}:pipe-riveted-straight-*").Quantity(1)
          )
          .OutputBlock("iiex:pipe-riveted-valve-sn-u")
      )
      .Grid(r =>
        r.Name("Cast Pipe Valve")
          .Pattern("__W__,_UR__,_B___,_T___,_____")
          .Size(5, 5)
          .Diagram("iiex:diagram-pipe-fittings")
          .Ingredient("W", i => i.Item($"{domain}:handwheel").Quantity(1))
          .Ingredient("U", i => i.Item($"{domain}:bush-brass").Quantity(1))
          .Ingredient("R", i => i.Item($"{domain}:turnedrod-iron").Quantity(1))
          .Ingredient(
            "B",
            i => i.Item($"{domain}:castvalvebody-main-turned").Quantity(1)
          )
          .Ingredient("T", i => i.Item($"{domain}:bolt").Quantity(1))
          .OutputBlock("iiex:pipe-cast-valve-sn-u")
      );
    return [def, fittings];
  }
}
