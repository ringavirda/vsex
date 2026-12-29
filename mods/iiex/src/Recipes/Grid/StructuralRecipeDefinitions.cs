using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid;

/// <summary>Code-first grid recipes joining the cast-iron structural set to brick.</summary>
public class StructuralRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Floor plates a floor block takes.</summary>
  public const int FloorPlates = 2;

  /// <summary>Mortar a floor block's masonry takes: a quarter of a block's bricks, rounded up.</summary>
  public const int FloorMortar = 1;

  /// <summary>Bolt bundles a floor block takes, two countersunk bolts a plate.</summary>
  public const int FloorBolts = 1;

  /// <summary>Floor plates a stairs block takes.</summary>
  public const int StairsPlates = 2;

  /// <summary>Bolt bundles a stairs block takes, as the floor's.</summary>
  public const int StairsBolts = 1;

  /// <summary>Buckstay castings the grating stairs take, one a string.</summary>
  public const int GratingStairsBuckstays = 2;

  /// <summary>Wrought iron rods a binder takes.</summary>
  public const int BinderRods = 2;

  /// <summary>Mortar a faced block's masonry takes, as the floor's.</summary>
  public const int FacedMortar = 1;

  /// <summary>Wrought iron rods a straight railing takes.</summary>
  public const int StraightRailingRods = 1;

  /// <summary>Wrought iron rods a raking railing takes.</summary>
  public const int RakingRailingRods = 2;

  /// <summary>Bricks a split returns, by brick state: coloured and fire bricks 2, slag bricks 4.</summary>
  private static readonly (
    string Name,
    string Variant,
    string BrickCode,
    int Bricks
  )[] SplitBricks =
  [
    .. Bricks
      .Select(b => ($"{Cap(b)} Brick", b, $"game:burnedbrick-{b}", 2))
      .Prepend(("Fire Brick", "fire", "game:burnedbrick-fire", 2)),
    ("Slag Brick", "slag", "iiex:slagbrick", 4),
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Floors(domain),
      WallBoxes(domain),
      WallBoxSplits(domain),
      Stairs(domain),
      GratingStairs(domain),
      FloorSplits(domain),
      StairsSplits(domain),
      Binders(domain),
      BinderSplits(domain),
      Railings(domain),
      RailingSplits(domain),
      Column(domain),
      Beam(domain),
      Bracket(domain),
    ];

  private static string Cap(string word) =>
    char.ToUpperInvariant(word[0]) + word[1..];

  private sealed record BrickCut(
    string Name,
    string Variant,
    Func<IngredientBuilder, IngredientBuilder> Brick
  );

  private static readonly BrickCut[] BrickCuts =
  [
    new("Coloured Brick", "{brick}", BrickItems(2)),
    new("Fire Brick", "fire", FireBrickItems(2)),
    new("Refractory Brick", "fire", RefractoryBrickItems(2)),
    new("Slag Brick", "slag", SlagBrickItems(4)),
  ];

  /// <summary>The iron floor, one recipe a brick block: coloured, fire or slag bricks with mortar under two chequer plates and a bolt bundle, joined with the hammer.</summary>
  private static ExRecipeDef Floors(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "castironfloor");
    foreach (BrickCut cut in BrickCuts)
      def = def.Grid(r =>
        r.Name($"Floor-Plate Floor ({cut.Name})")
          .Pattern("HBM,PT_")
          .Size(3, 2)
          .Ingredient("H", Hammer)
          .Ingredient("B", cut.Brick)
          .Ingredient("M", Mortar(FloorMortar))
          .Ingredient(
            "P",
            i => i.Item($"{domain}:castplate-chequer").Quantity(FloorPlates)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(FloorBolts)
          )
          .OutputBlock($"{domain}:castiron-floor-{cut.Variant}", 1)
      );
    return def;
  }

  /// <summary>The wall box, one recipe a brick block: bricks with mortar around the cast box, joined with the hammer and the chisel.</summary>
  private static ExRecipeDef WallBoxes(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "castironwallbox");
    foreach (BrickCut cut in BrickCuts)
      def = def.Grid(r =>
        r.Name($"Wall Box ({cut.Name})")
          .Pattern("HBM,WC_")
          .Size(3, 2)
          .Ingredient("H", Hammer)
          .Ingredient("C", Chisel)
          .Ingredient("B", cut.Brick)
          .Ingredient("M", Mortar(FacedMortar))
          .Ingredient("W", i => i.Item($"{domain}:castwallbox").Quantity(1))
          .OutputBlock($"{domain}:castiron-wallbox-{cut.Variant}-n", 1)
      );
    return def;
  }

  /// <summary>The cast-iron column parts bolted up at the bench from a column casting and its flange rings: one on a base's top and a head's bottom, one at each end of a shaft.</summary>
  private static ExRecipeDef Column(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "castironcolumn");
    foreach (string section in new[] { "round", "square" })
      foreach (string part in new[] { "base", "shaft", "head" })
        def = def.Grid(r =>
          r.Name($"Cast-Iron {Cap(section)} Column {Cap(part)}")
            .Pattern("CF")
            .Size(2, 1)
            .Ingredient(
              "C",
              i => i.Item($"{domain}:castcolumn-{section}-{part}").Quantity(1)
            )
            .Ingredient(
              "F",
              i =>
                i.Item($"{domain}:castflange-{section}")
                  .Quantity(part == "shaft" ? 2 : 1)
            )
            .OutputBlock($"{domain}:castiron-column-{section}-{part}", 1)
        );
    return def;
  }

  /// <summary>The cast-iron beam bolted up at the bench from a beam casting and an end plate casting at each end.</summary>
  private static ExRecipeDef Beam(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "castironbeam")
      .Grid(r =>
        r.Name("Cast-Iron Beam")
          .Pattern("BE")
          .Size(2, 1)
          .Ingredient("B", i => i.Item($"{domain}:castbeam").Quantity(1))
          .Ingredient("E", i => i.Item($"{domain}:castendplate").Quantity(2))
          .OutputBlock($"{domain}:castiron-beam-n", 1)
      );

  /// <summary>The cast-iron bracket bolted up at the bench from a bracket casting.</summary>
  private static ExRecipeDef Bracket(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "castironbracket")
      .Grid(r =>
        r.Name("Cast-Iron Bracket")
          .Pattern("K")
          .Size(1, 1)
          .Ingredient("K", i => i.Item($"{domain}:castbracket").Quantity(1))
          .OutputBlock($"{domain}:castiron-bracket-n", 1)
      );

  /// <summary>Breaks a wall box back into its cast wall box with the hammer, one recipe a brick state, the bricks returned in the slot.</summary>
  private static ExRecipeDef WallBoxSplits(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(
      domain,
      "grid",
      "castironwallboxsplit"
    );
    foreach (var cut in SplitBricks)
      def = def.Grid(r =>
        r.Name($"Wall Box Split ({cut.Name})")
          .Pattern("HB")
          .Size(2, 1)
          .Ingredient("H", Hammer)
          .Ingredient("B", Faced(domain, "wallbox", cut))
          .OutputItem($"{domain}:castwallbox", 1)
      );
    return def;
  }

  private static Func<IngredientBuilder, IngredientBuilder> Faced(
    string domain,
    string member,
    (string Name, string Variant, string BrickCode, int Bricks) cut
  ) =>
    i =>
      i.Block($"{domain}:castiron-{member}-{cut.Variant}-n")
        .Quantity(1)
        .Raw(
          "returnedStack",
          new {
            type = "item",
            code = cut.BrickCode,
            quantity = cut.Bricks,
          }
        );

  /// <summary>The cast-iron stairs, one recipe a brick state: a brick stair under two chequer plates and a bolt bundle, joined with the hammer.</summary>
  private static ExRecipeDef Stairs(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "castironstairs");
    foreach (
      (
        string name,
        string variant,
        Func<IngredientBuilder, IngredientBuilder> stair
      ) in new (string, string, Func<IngredientBuilder, IngredientBuilder>)[]
      {
        (
          "Coloured Brick",
          "{brick}",
          i =>
            i.Block("game:brickstairs-four-*-up-north-free")
              .Named("brick", Bricks)
              .Quantity(1)
        ),
        (
          "Fire Brick",
          "fire",
          i => i.Block("game:brickstairs-fire-up-north-free").Quantity(1)
        ),
        (
          "Slag Brick",
          "slag",
          i => i.Block("iiex:slag-brickstairs-up-north-free").Quantity(1)
        ),
      }
    )
      def = def.Grid(r =>
        r.Name($"Floor-Plate Stairs ({name})")
          .Pattern("HBT,P__")
          .Size(3, 2)
          .Ingredient("H", Hammer)
          .Ingredient("B", stair)
          .Ingredient(
            "P",
            i => i.Item($"{domain}:castplate-chequer").Quantity(StairsPlates)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(StairsBolts)
          )
          .OutputBlock($"{domain}:castiron-stairs-{variant}-up-north-free", 1)
      );
    return def;
  }

  /// <summary>The grating stairs: a floor grating, whose halves are the two treads, two buckstay castings for the strings and a bolt bundle, joined with the hammer.</summary>
  private static ExRecipeDef GratingStairs(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "castirongratestairs")
      .Grid(r =>
        r.Name("Grating Stairs")
          .Pattern("HGT,S__")
          .Size(3, 2)
          .Ingredient("H", Hammer)
          .Ingredient(
            "G",
            i => i.Block($"{domain}:castiron-grating").Quantity(1)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(StairsBolts)
          )
          .Ingredient(
            "S",
            i =>
              i.Item($"{domain}:castbuckstay").Quantity(GratingStairsBuckstays)
          )
          .OutputBlock($"{domain}:castiron-gratestairs-north", 1)
      );

  /// <summary>Breaks a floor block back into its two cast chequer plates with the hammer, one recipe a brick state, the bricks returned in the slot.</summary>
  private static ExRecipeDef FloorSplits(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "castironfloorsplit");
    foreach (var cut in SplitBricks)
      def = def.Grid(r =>
        r.Name($"Floor-Plate Floor Split ({cut.Name})")
          .Pattern("HB")
          .Size(2, 1)
          .Ingredient("H", Hammer)
          .Ingredient(
            "B",
            Returning(
              $"{domain}:castiron-floor-{cut.Variant}",
              "item",
              cut.BrickCode,
              cut.Bricks
            )
          )
          .OutputItem($"{domain}:castplate-chequer", FloorPlates)
      );
    return def;
  }

  /// <summary>Breaks a stairs block back into its two cast chequer plates with the hammer, one recipe a brick state, the brick stair returned in the slot.</summary>
  private static ExRecipeDef StairsSplits(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "castironstairssplit");
    foreach (var cut in SplitBricks)
      def = def.Grid(r =>
        r.Name($"Floor-Plate Stairs Split ({cut.Name})")
          .Pattern("HB")
          .Size(2, 1)
          .Ingredient("H", Hammer)
          .Ingredient(
            "B",
            Returning(
              $"{domain}:castiron-stairs-{cut.Variant}-up-north-free",
              "block",
              StairCode(cut.Variant),
              1
            )
          )
          .OutputItem($"{domain}:castplate-chequer", StairsPlates)
      );
    return def;
  }

  /// <summary>The binder: two wrought iron rods worked into one bar with the hammer.</summary>
  private static ExRecipeDef Binders(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "binder")
      .Grid(r =>
        r.Name("Binder")
          .Pattern("HR")
          .Size(2, 1)
          .Ingredient("H", Hammer)
          .Ingredient("R", IronRod(BinderRods))
          .OutputBlock($"{domain}:binder-n", 1)
      );

  /// <summary>Breaks a binder back into its rods with the hammer.</summary>
  private static ExRecipeDef BinderSplits(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "bindersplit")
      .Grid(r =>
        r.Name("Binder Split")
          .Pattern("HB")
          .Size(2, 1)
          .Ingredient("H", Hammer)
          .Ingredient("B", i => i.Block($"{domain}:binder-n").Quantity(1))
          .OutputItem("game:rod-iron", BinderRods)
      );

  private static readonly (
    string Type,
    string Name,
    string Pattern,
    int Width,
    int Height,
    int Rods
  )[] RailingTypes =
  [
    ("straight", "Straight", "HSR", 3, 1, StraightRailingRods),
  ];

  /// <summary>The railings: a stanchion and its rods worked together with the hammer, one recipe a type.</summary>
  private static ExRecipeDef Railings(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "castironrailing");
    foreach (var (type, name, pattern, width, height, rods) in RailingTypes)
      def = def.Grid(r =>
        r.Name($"Cast-Iron Railing ({name})")
          .Pattern(pattern)
          .Size(width, height)
          .Ingredient("H", Hammer)
          .Ingredient("S", i => i.Item($"{domain}:caststanchion").Quantity(1))
          .Ingredient("R", IronRod(rods))
          .OutputItem($"{domain}:castiron-railing-{type}", 1)
      );
    return def.Grid(r =>
      r.Name("Cast-Iron Railing (Raking)")
        .Pattern("HS,R_")
        .Size(2, 2)
        .Ingredient("H", Hammer)
        .Ingredient("S", i => i.Item($"{domain}:caststanchion").Quantity(1))
        .Ingredient("R", IronRod(RakingRailingRods))
        .OutputItem($"{domain}:castrailing-raking", 1)
    );
  }

  /// <summary>Breaks a railing back into its stanchion with the hammer, one recipe a type, the rods returned in the slot.</summary>
  private static ExRecipeDef RailingSplits(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(
      domain,
      "grid",
      "castironrailingsplit"
    );
    foreach (var (type, name, _, _, _, rods) in RailingTypes)
      def = def.Grid(r =>
        r.Name($"Cast-Iron Railing Split ({name})")
          .Pattern("HB")
          .Size(2, 1)
          .Ingredient("H", Hammer)
          .Ingredient(
            "B",
            i =>
              i.Item($"{domain}:castiron-railing-{type}")
                .Quantity(1)
                .Raw(
                  "returnedStack",
                  new {
                    type = "item",
                    code = "game:rod-iron",
                    quantity = rods,
                  }
                )
          )
          .OutputItem($"{domain}:caststanchion", 1)
      );
    return def.Grid(r =>
      r.Name("Cast-Iron Railing Split (Raking)")
        .Pattern("HB")
        .Size(2, 1)
        .Ingredient("H", Hammer)
        .Ingredient(
          "B",
          i =>
            i.Item($"{domain}:castrailing-raking")
              .Quantity(1)
              .Raw(
                "returnedStack",
                new {
                  type = "item",
                  code = "game:rod-iron",
                  quantity = RakingRailingRods,
                }
              )
        )
        .OutputItem($"{domain}:caststanchion", 1)
    );
  }

  private static string StairCode(string variant) =>
    variant switch {
      "fire" => "game:brickstairs-fire-up-north-free",
      "slag" => "iiex:slag-brickstairs-up-north-free",
      _ => $"game:brickstairs-four-{variant}-up-north-free",
    };

  private static Func<IngredientBuilder, IngredientBuilder> Returning(
    string block,
    string returnedType,
    string returnedCode,
    int quantity
  ) =>
    i =>
      i.Block(block)
        .Quantity(1)
        .Raw(
          "returnedStack",
          new {
            type = returnedType,
            code = returnedCode,
            quantity,
          }
        );
}
