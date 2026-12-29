using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Networks;

/// <summary>Code-first grid recipes for iiex's molten-metal handling: the shank ladle, the bottom-pour ladle and its input support, and the canal network's shapes.</summary>
public class MoltenRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ShankLadle(domain),
      Ladle(domain),
      LadleSupport(domain),
      MoltenCanal(domain),
    ];

  private static ExRecipeDef ShankLadle(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "shankladle");
    // Each variant on a fire-clay lining from the diagram; the ladle leaves the bench wet.
    def = def.Grid(r =>
      r.Name("Shank Ladle (Riveted)")
        .Pattern("PRS,C__")
        .Size(3, 2)
        .Diagram($"{domain}:diagram-shankladle")
        .Ingredient("P", i => i.Item($"{domain}:shankladle-bowl"))
        .Ingredient("R", IronRod(1))
        .Ingredient("S", Rivets(domain, 4))
        .Ingredient("C", FireClay(3))
        .OutputBlock($"{domain}:molten-shankladle-riveted-wet-n")
    );
    def = def.Grid(r =>
      r.Name("Shank Ladle (Cast)")
        .Pattern("PRS,C__")
        .Size(3, 2)
        .Diagram($"{domain}:diagram-shankladle")
        .Ingredient("P", i => i.Item($"{domain}:cast-shankladle"))
        .Ingredient("R", IronRod(1))
        .Ingredient("S", Rivets(domain, 4))
        .Ingredient("C", FireClay(3))
        .OutputBlock($"{domain}:molten-shankladle-cast-wet-n")
    );
    return def;
  }

  /// <summary>One canal member's layout in the workbench's 5 x 5 grid: <c>F</c> fire clay, <c>K</c> a course laid as bricks, <c>M</c> its mortar; the set's diagram sits in the bench's diagram slot and the centre cell takes the course; <paramref name="Crafts"/> is the number of crafts the member pays at once, one yield of <paramref name="Yield"/> for all.</summary>
  private sealed record CanalMember(
    string Name,
    string Pattern,
    int Clay,
    int Yield,
    string Facing,
    int Crafts = 1
  );

  private static readonly CanalMember[] CanalMembers =
  [
    new("Straight", "_____,__M__,FKKKF,_____,_____", 4, 2, "ns"),
    new("Bend", "_____,__M__,FKK__,__K__,__F__", 4, 2, "nw"),
    new("T-Junction", "_____,__M__,FKKKF,__K__,__F__", 6, 3, "esw"),
    new("X-Junction", "__F__,_MK__,FKKKF,__K__,__F__", 8, 4, "nswe"),
    new("Start", "_____,__M__,__K__,__K__,__F__", 6, 1, "s"),
    new("Slope", "_____,__M__,__K__,___F_,_____", 4, 1, "n", 5),
    new("Tap", "_____,__M__,__K__,__F__,__F__", 4, 1, "s"),
  ];

  private const string CanalDiagram = "iiex:diagram-molten-canal";

  private static string CanalCode(string member) =>
    member.Replace("-", "").Replace(" ", "").ToLowerInvariant();

  /// <summary>The ladle's first stage, from its kept diagram: the two cast standards and a bolt bundle; the stages above it are paid on the block.</summary>
  private static ExRecipeDef Ladle(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "ladle")
      .Grid(r =>
        r.Name("Ladle")
          .Pattern("SB")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-molten-ladle")
          .Ingredient(
            "S",
            i => i.Item($"{domain}:cast-ladle-standard").Quantity(2)
          )
          .Ingredient(
            "B",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}").Quantity(1)
          )
          .OutputBlock($"{domain}:molten-ladle-n", 1)
      );

  /// <summary>The input support's first stage, from the ladle's diagram: the trestle's cast standard and a bolt bundle; the launder and lining are paid on the block.</summary>
  private static ExRecipeDef LadleSupport(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "ladlesupport")
      .Grid(r =>
        r.Name("Ladle Support")
          .Pattern("SB")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-molten-ladle")
          .Ingredient(
            "S",
            i => i.Item($"{domain}:cast-ladlesupport-standard").Quantity(1)
          )
          .Ingredient(
            "B",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}").Quantity(1)
          )
          .OutputBlock($"{domain}:molten-ladlesupport-n", 1)
      );

  private static ExRecipeDef MoltenCanal(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "moltencanal");
    foreach (CanalMember m in CanalMembers) {
      string code = CanalCode(m.Name);
      int courses = m.Pattern.Count(c => c == 'K');
      int mortar = (courses + 3) / 4 * m.Crafts;
      def = def.Grid(r =>
          r.Name($"Molten Canal ({m.Name}, Colored Brick)")
            .Pattern(m.Pattern)
            .Size(5, 5)
            .Diagram(CanalDiagram)
            .Ingredient("K", BrickItems(2 * m.Crafts))
            .Ingredient("M", Mortar(mortar))
            .Ingredient("F", FireClay(m.Clay * m.Crafts))
            .OutputBlock(
              $"iiex:molten-canal-{code}-{{brick}}-{m.Facing}",
              m.Yield
            )
        )
        .Grid(r =>
          r.Name($"Molten Canal ({m.Name}, Fire Brick)")
            .Pattern(m.Pattern)
            .Size(5, 5)
            .Diagram(CanalDiagram)
            .Ingredient("K", FireBrickItems(2 * m.Crafts))
            .Ingredient("M", Mortar(mortar))
            .Ingredient("F", FireClay(m.Clay * m.Crafts))
            .OutputBlock($"iiex:molten-canal-{code}-fire-{m.Facing}", m.Yield)
        )
        .Grid(r =>
          r.Name($"Molten Canal ({m.Name}, Refractory Brick)")
            .Pattern(m.Pattern)
            .Size(5, 5)
            .Diagram(CanalDiagram)
            .Ingredient("K", RefractoryBrickItems(2 * m.Crafts))
            .Ingredient("M", Mortar(mortar))
            .Ingredient("F", FireClay(m.Clay * m.Crafts))
            .OutputBlock($"iiex:molten-canal-{code}-fire-{m.Facing}", m.Yield)
        );
    }
    return def;
  }
}
