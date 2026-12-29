using ExpandedLib.Definitions;
using static ExpandedLib.Definitions.ExIngredients;

namespace IronIndustryExpanded.Recipes;

/// <summary>iiex-specific ingredient factories shared by more than one recipe provider; single-provider ones stay private to that file.</summary>
internal static class RecipeIngredients {
  /// <summary>Rivet bundles, <c>iiex:rivet</c>.</summary>
  internal static System.Func<IngredientBuilder, IngredientBuilder> Rivets(
    string domain,
    int quantity
  ) =>
    i =>
      i.Item($"{domain}:{Items.Fasteners.FastenerItemDefinitions.RivetCode}")
        .Quantity(quantity);

  /// <summary>An iron metal plate: <c>game:metalplate-*</c> named <c>metal</c>, iron only.</summary>
  internal static System.Func<IngredientBuilder, IngredientBuilder> IronPlate(
    int quantity
  ) =>
    i => i.Item("game:metalplate-*").Named("metal", "iron").Quantity(quantity);

  /// <summary>Iron nails and strips: <c>game:metalnailsandstrips-*</c> named <c>metal</c>, iron only.</summary>
  internal static System.Func<IngredientBuilder, IngredientBuilder> IronNails(
    int quantity
  ) =>
    i =>
      i.Item("game:metalnailsandstrips-*")
        .Named("metal", "iron")
        .Quantity(quantity);

  /// <summary>An iron metal rod: <c>game:rod-*</c> named <c>metal</c>, iron only.</summary>
  internal static System.Func<IngredientBuilder, IngredientBuilder> IronRod(
    int quantity
  ) => i => i.Item("game:rod-*").Named("metal", "iron").Quantity(quantity);

  /// <summary>The vanilla rock types a stone through-wall box is built in, captured as <c>{rock}</c> by <see cref="Cobble"/>.</summary>
  internal static readonly string[] Rocks =
  [
    "andesite",
    "chalk",
    "chert",
    "conglomerate",
    "limestone",
    "claystone",
    "granite",
    "sandstone",
    "shale",
    "basalt",
    "peridotite",
    "phyllite",
    "slate",
    "obsidian",
    "kimberlite",
    "bauxite",
    "suevite",
    "whitemarble",
    "redmarble",
    "greenmarble",
  ];

  /// <summary>The <c>rock</c> states of <c>game:stone-*</c> a stage taking stone of any rock refuses:
  /// meteoric iron, the rocks vanilla has no cobblestone of, and Geology Additions' bog iron.</summary>
  internal static readonly string[] NotBuildingStone =
  [
    "meteorite-iron",
    "halite",
    "scoria",
    "tuff",
    "travertine",
    "bogiron",
  ];

  /// <summary>Stones of any of the <see cref="Rocks"/>, capturing the rock as <c>{rock}</c>.</summary>
  internal static System.Func<IngredientBuilder, IngredientBuilder> Stones(
    int quantity
  ) => i => i.Item("game:stone-*").Named("rock", Rocks).Quantity(quantity);

  /// <summary>Clay of any kind: <c>game:clay-*</c>.</summary>
  internal static System.Func<IngredientBuilder, IngredientBuilder> AnyClay(
    int quantity
  ) => i => i.Item("game:clay-*").Quantity(quantity);

  /// <summary>Mortar: <c>game:mortar</c>.</summary>
  internal static System.Func<IngredientBuilder, IngredientBuilder> Mortar(
    int quantity
  ) => i => i.Item("game:mortar").Quantity(quantity);

  /// <summary>The seven coloured fired-brick states a running-brick capture resolves to; fire brick has its own uncaptured recipe.</summary>
  internal static readonly string[] Bricks =
  [
    "black",
    "brown",
    "cream",
    "gray",
    "orange",
    "red",
    "tan",
  ];

  /// <summary>A coloured running-bond brick course, capturing its colour as <c>{brick}</c>.</summary>
  internal static IngredientBuilder RunningBrick(IngredientBuilder i) =>
    i.Block("game:brickcourse-four-running-*")
      .Named("brick", Bricks)
      .Quantity(1);

  /// <summary>A trowel as a tool: <c>iiex:trowel-*</c>, <c>isTool</c>.</summary>
  internal static IngredientBuilder Trowel(IngredientBuilder i) =>
    i.Item("iiex:trowel-*").Tool();

  /// <summary>Coloured fired bricks, capturing their colour as <c>{brick}</c>: the items a running-bond course is laid from.</summary>
  internal static System.Func<IngredientBuilder, IngredientBuilder> BrickItems(
    int quantity
  ) =>
    i => i.Item("game:burnedbrick-*").Named("brick", Bricks).Quantity(quantity);

  /// <summary>Fire bricks: the uncaptured <c>fire</c> half of every coloured/fire recipe pair.</summary>
  internal static System.Func<
    IngredientBuilder,
    IngredientBuilder
  > FireBrickItems(int quantity) =>
    i => i.Item("game:burnedbrick-fire").Quantity(quantity);

  /// <summary>Fired refractory bricks of tier 1, 2 or 3: the better-brick twin of every fire brick payment.</summary>
  internal static System.Func<
    IngredientBuilder,
    IngredientBuilder
  > RefractoryBrickItems(int quantity) =>
    i =>
      i.Item("game:refractorybrick-fired-*")
        .Named("tier", "tier1", "tier2", "tier3")
        .Quantity(quantity);

  /// <summary>Slag bricks: <c>iiex:slagbrick</c>.</summary>
  internal static System.Func<
    IngredientBuilder,
    IngredientBuilder
  > SlagBrickItems(int quantity) =>
    i => i.Item("iiex:slagbrick").Quantity(quantity);

  /// <summary>A set's pattern as the bench lays it: the diagram's cell <c>D</c> takes <paramref name="floor"/>, the ingredient the piece's floor is made of.</summary>
  internal static string Laid(string pattern, char floor) =>
    pattern.Replace('D', floor);
}
