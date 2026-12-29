using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Structures.Casting.Patterns;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Networks;

/// <summary>Code-first grid recipes for the mechanical-energy tier: the flywheel, the breast wheel, the shafting and the through-wall boxes.</summary>
public class EnergyRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Bolts that join the two halves of a size 2 pulley.</summary>
  public const int PulleyBlankBolts = 6;

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Flywheels(domain),
      Takeoff(domain),
      TakeoffCogs(domain),
      BreastWheels(domain),
      AxleWalls(domain),
      WallBoxMains(domain),
      PulleyBlank(domain),
    ];

  /// <summary>The vanilla take-off's frame, which places the block at its first stage: the three sole plates of its
  /// bed under the take-off's diagram. The standards, wheel, shafts and cogs are paid in its stages.</summary>
  private static ExRecipeDef Takeoff(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "takeoff")
      .Grid(r =>
        r.Name("Vanilla take-off (from diagram)")
          .Pattern("S")
          .Size(1, 1)
          .Diagram($"{domain}:diagram-mpenergy-takeoff")
          .Ingredient(
            "S",
            i =>
              i.Item($"{domain}:{TakeoffItemDefinitions.SoleCode}").Quantity(2)
          )
          .OutputBlock($"{domain}:mpenergy-takeoff-n", 1)
      );

  /// <summary>A bundle of the take-off's wooden cogs cut at the bench from one plank, of the plank's wood. The drawing
  /// shows twelve cogs, about 70 cubic voxels of timber in all, which one plank holds.</summary>
  private static ExRecipeDef TakeoffCogs(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "takeoffcog")
      .Grid(r =>
        r.Name("Wooden Cog Bundle")
          .Pattern("P")
          .Size(1, 1)
          .Ingredient(
            "P",
            i =>
              i.Item("game:plank-*")
                .Named("wood", PatternItemDefinitions.PatternWoods)
                .Quantity(1)
          )
          .OutputItem($"{domain}:{TakeoffItemDefinitions.CogCode}-{{wood}}", 1)
      );

  /// <summary>Each flywheel's frame, which places the wheel at its first stage; the axle and rim are paid in its
  /// stages. The normal wheel's is two standards on two sole castings, bolted; the large wheel's is two pedestals, four
  /// bearers and two end frames, bolted.</summary>
  private static ExRecipeDef Flywheels(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "flywheel")
      .Grid(r =>
        r.Name("Flywheel (from diagram)")
          .Pattern("SB")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-mpenergy-flywheel")
          .Ingredient(
            "S",
            i => i.Item($"{domain}:cast-flywheel-standardsole").Quantity(2)
          )
          .Ingredient(
            "B",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}").Quantity(3)
          )
          .OutputBlock($"{domain}:mpenergy-flywheel-normal-ns", 1)
      )
      .Grid(r =>
        r.Name("Flywheel, large (from diagram)")
          .Pattern("PEBT")
          .Size(4, 1)
          .Diagram($"{domain}:diagram-mpenergy-flywheel")
          .Ingredient(
            "P",
            i => i.Item($"{domain}:cast-flywheellarge-pedestal").Quantity(2)
          )
          .Ingredient(
            "E",
            i => i.Item($"{domain}:cast-flywheellarge-endframe").Quantity(2)
          )
          .Ingredient(
            "B",
            i => i.Item($"{domain}:cast-flywheellarge-bearer").Quantity(4)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}").Quantity(5)
          )
          .OutputBlock($"{domain}:mpenergy-flywheel-large-ns", 1)
      );

  /// <summary>Each breast wheel's tail race bed, laid from its kept diagram: the bricks and mortar of the wheel's first
  /// stage, in bricks of one colour; the courses above it are paid in its stages. The large wheel's mortar comes before its
  /// bricks, which the normal wheel's pattern does not.</summary>
  private static ExRecipeDef BreastWheels(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "breastwheel")
      .Grid(r =>
        r.Name("Breast Wheel (from diagram)")
          .Pattern("BM")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-mpenergy-breastwheel")
          .Ingredient(
            "B",
            BrickItems(BlockBreastWheel.BedBill("normal").Bricks)
          )
          .Ingredient("M", Mortar(BlockBreastWheel.BedBill("normal").Mortar))
          .OutputBlock($"{domain}:mpenergy-breastwheel-normal-{{brick}}-n", 1)
      )
      .Grid(r =>
        r.Name("Breast Wheel, large (from diagram)")
          .Pattern("MB")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-mpenergy-breastwheel")
          .Ingredient("B", BrickItems(BlockBreastWheel.BedBill("large").Bricks))
          .Ingredient("M", Mortar(BlockBreastWheel.BedBill("large").Mortar))
          .OutputBlock($"{domain}:mpenergy-breastwheel-large-{{brick}}-n", 1)
      );

  /// <summary>The size 2 pulley's two cast halves bolted into the blank the vice bores: two halves and the six bolts of
  /// the hub and the rim.</summary>
  private static ExRecipeDef PulleyBlank(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "pulleyblank")
      .Grid(r =>
        r.Name("Pulley Blank, Size 2 (Bolted)")
          .Pattern("HB")
          .Size(2, 1)
          .Ingredient(
            "H",
            i => i.Item($"{domain}:castpulley-2-half").Quantity(2)
          )
          .Ingredient(
            "B",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(PulleyBlankBolts)
          )
          .OutputItem($"{domain}:castpulley-2", 1)
      );

  /// <summary>The timber through-wall box in its <c>ud</c> form, one recipe a wall material: a coloured brick, fire brick,
  /// slag brick, stone or planks, laid at the mass of the wall block they build. The chisel cuts the wall block through.</summary>
  private static ExRecipeDef AxleWalls(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "axlewall");
    foreach (AxleWallCut cut in AxleWallCuts)
      def = def.Grid(r => {
        r.Name($"Timber Through-Wall Box ({cut.Name})")
          .Pattern(cut.Binder == null ? "HC_,WPA" : "HC_,WPA,M__")
          .Size(3, cut.Binder == null ? 2 : 3)
          .Ingredient("H", Hammer)
          .Ingredient("C", Chisel)
          .Ingredient("W", cut.Wall)
          .Ingredient("P", i => i.Item("game:plank-*").Quantity(4))
          .Ingredient("A", i => i.Block("game:woodenaxle-ud").Quantity(1));
        if (cut.Binder != null)
          r.Ingredient("M", cut.Binder);
        r.OutputBlock($"{domain}:woodenaxlewall-{cut.Variant}-ud", 1);
      });
    return def;
  }

  /// <summary>The main through-wall box in its <c>z</c> form, one recipe a wall material: a wall block, the cast frame,
  /// a bearing and a main shaft, joined with the hammer and cut with the chisel.</summary>
  private static ExRecipeDef WallBoxMains(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "castironwallboxmain");
    foreach (WallBoxMainCut cut in WallBoxMainCuts)
      def = def.Grid(r =>
        r.Name($"Main Through-Wall Box ({cut.Name})")
          .Pattern("HCW,EBS")
          .Size(3, 2)
          .Ingredient("H", Hammer)
          .Ingredient("C", Chisel)
          .Ingredient(
            "W",
            i =>
              cut.States == null
                ? i.Block(cut.Wall)
                : i.Block(cut.Wall)
                  .Named(cut.Variant.Trim('{', '}'), cut.States)
                  .Quantity(1)
          )
          .Ingredient(
            "E",
            i => i.Item($"{domain}:cast-wallbox-main").Quantity(1)
          )
          .Ingredient("B", i => i.Item($"{domain}:bearing-*").Quantity(1))
          .Ingredient(
            "S",
            i => i.Block($"{domain}:mpenergy-shaft-main-ns").Quantity(1)
          )
          .OutputBlock($"{domain}:castiron-wallboxmain-{cut.Variant}-ns", 1)
      );
    return def;
  }

  /// <summary>The wall block a main through-wall box of one wall material is built round.</summary>
  /// <param name="type">The box's <c>type</c> variant: a brick colour, <c>fire</c>, <c>slag</c> or a rock.</param>
  /// <returns>The block's code with its domain, the one the box's recipe takes.</returns>
  internal static string WallBoxMainWall(string type) {
    WallBoxMainCut cut =
      WallBoxMainCuts.FirstOrDefault(c => c.Variant == type)
      ?? WallBoxMainCuts.First(c => c.States?.Contains(type) == true);
    return cut.Wall.Replace("*", type);
  }

  // A wall with states is a wildcard code, its variant the placeholder the states are captured as.
  private sealed record WallBoxMainCut(
    string Name,
    string Variant,
    string Wall,
    string[]? States = null
  );

  private static readonly WallBoxMainCut[] WallBoxMainCuts =
  [
    new("Coloured Brick", "{brick}", "game:brickcourse-four-running-*", Bricks),
    new("Fire Brick", "fire", "game:claybricks-good-fire"),
    new("Slag Brick", "slag", "iiex:slag-bricks"),
    new("Stone", "{rock}", "game:cobblestone-*", Rocks),
  ];

  private sealed record AxleWallCut(
    string Name,
    string Variant,
    Func<IngredientBuilder, IngredientBuilder> Wall,
    Func<IngredientBuilder, IngredientBuilder>? Binder = null
  );

  private static readonly AxleWallCut[] AxleWallCuts =
  [
    new("Coloured Brick", "{brick}", BrickItems(2), Mortar(1)),
    new("Fire Brick", "fire", FireBrickItems(2), Mortar(1)),
    new("Refractory Brick", "fire", RefractoryBrickItems(2), Mortar(1)),
    new("Slag Brick", "slag", SlagBrickItems(4), Mortar(1)),
    new("Stone", "{rock}", Stones(4), AnyClay(1)),
    new("Planks", "{wood}", Planks(4)),
    new("Aged Planks", "{wood}", AgedPlanks),
  ];

  /// <summary>The aged boards vanilla has no plank item for: the walls of them stay laid from the salvaged block.</summary>
  private static readonly string[] AgedBoards =
  [
    "agedacacia",
    "agedebony",
    "rottenebony",
  ];

  /// <summary>Planks of any of the <see cref="BlockAxleWall.Woods"/> with a plank item, capturing the wood as <c>{wood}</c>.</summary>
  private static Func<IngredientBuilder, IngredientBuilder> Planks(
    int quantity
  ) =>
    i =>
      i.Item("game:plank-*")
        .Named("wood", [.. BlockAxleWall.Woods.Except(AgedBoards)])
        .Quantity(quantity);

  /// <summary>A planks block of one of the <see cref="AgedBoards"/>, capturing the wood as <c>{wood}</c>.</summary>
  private static IngredientBuilder AgedPlanks(IngredientBuilder i) =>
    i.Block("game:planks-*-ud").Named("wood", AgedBoards).Quantity(1);
}
