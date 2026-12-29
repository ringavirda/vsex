using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using BlockLiquidContainerBase = Vintagestory.GameContent.BlockLiquidContainerBase;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>The construction stages and the tuyeres the hearth parts of the cupola and the cold blast
/// furnace share.</summary>
internal static class HearthPartStages {
  /// <summary>The tuyere drawn riveted, as a <see cref="RivetedTuyereCode"/> pays it.</summary>
  public const string Riveted = "riveted";

  /// <summary>The tuyere drawn cast, as a <see cref="CastTuyereCode"/> pays it.</summary>
  public const string Cast = "cast";

  /// <summary>The item path of the cast tuyere.</summary>
  public const string CastTuyereCode = "cast-tuyere";

  /// <summary>The item path of the riveted tuyere.</summary>
  public const string RivetedTuyereCode = "riveted-tuyere";

  /// <summary>The key the code paid for the north tuyere is stored under.</summary>
  public const string TuyereNorthKey = "tuyereNorth";

  /// <summary>The key the code paid for the south tuyere is stored under.</summary>
  public const string TuyereSouthKey = "tuyereSouth";

  public static Cuboidf Box(
    float x1,
    float y1,
    float z1,
    float x2,
    float y2,
    float z2
  ) => new(x1, y1, z1, x2, y2, z2);

  /// <summary>The stage that sets a tap course's iron, one hammer click.</summary>
  /// <param name="s">The stage, its iron already required.</param>
  public static ConstructionStage TapIron(ConstructionStage s) =>
    s.Tool(StageTools.Hammer);

  /// <summary>The stage that sets a tap's plate on the bolts its course built in, one wrench click.</summary>
  /// <param name="s">The stage, its iron already required.</param>
  public static ConstructionStage TapPlate(ConstructionStage s) =>
    s.Tool(StageTools.Wrench);

  /// <summary>A tuyere stage: one tuyere, riveted or cast, fitted by hand.</summary>
  /// <param name="key">The key the paid code is stored under, <see cref="TuyereNorthKey"/> or
  /// <see cref="TuyereSouthKey"/>.</param>
  public static ConstructionStage Tuyere(
    ConstructionStage s,
    string domain,
    string key
  ) =>
    s.RequireAnyOf(
      [$"{domain}:{RivetedTuyereCode}", $"{domain}:{CastTuyereCode}"],
      1,
      $"{domain}:rcc-ingredient-tuyere",
      storeAs: key
    );

  /// <summary>How a hearth's tuyere is drawn.</summary>
  /// <param name="hearth">The hearth; one with no construction behaviour has nothing paid.</param>
  /// <param name="key">The key its stage stores the paid code under.</param>
  /// <param name="stage">The name of the stage that takes it.</param>
  /// <returns><see cref="Riveted"/> or <see cref="Cast"/>; <see cref="Riveted"/> for a stage built with nothing
  /// paid; null before the stage is built.</returns>
  public static string? TuyereKind(BlockEntity hearth, string key, string stage) {
    if (
      hearth.GetBehavior<ExRightClickConstructable>() is not { } construction
      || !StructureStanding.Of(hearth).Reached(stage)
    )
      return null;
    return
      construction.StoredVariant(key) is { } code
      && new AssetLocation(code).Path == CastTuyereCode
      ? Cast
      : Riveted;
  }

  /// <summary>Whether a plain click by <paramref name="player"/> would place the held stack: a block other
  /// than a liquid container.</summary>
  public static bool HoldsBlockToPlace(IPlayer player) {
    CollectibleObject? held = player
      .InventoryManager
      ?.ActiveHotbarSlot
      ?.Itemstack
      ?.Collectible;
    return held is Block and not BlockLiquidContainerBase;
  }

  /// <summary>The Ctrl+Shift projection line of <paramref name="part"/> while the furnace whose anchor stands at
  /// <paramref name="principal"/> is incomplete.</summary>
  /// <returns>The line, or none once the furnace is complete or no anchor stands there.</returns>
  public static WorldInteraction[] ProjectionHelp(
    Block part,
    IWorldAccessor world,
    BlockPos principal
  ) =>
    BlockBehaviorMultiblockStructure.ResolveIncompleteAnchor(world, principal)
      is null
      ? []
      : BlockBehaviorMultiblockStructure.ProjectionHelp(part);

  /// <summary>The nozzle group a tuyere paid as <paramref name="kind"/> draws.</summary>
  /// <param name="prefix">The group path up to the side letter.</param>
  /// <param name="side">The side letter, <c>W</c> or <c>E</c>.</param>
  /// <param name="kind">What the tuyere was paid with.</param>
  /// <returns>The group's subtree selector, or null when <paramref name="kind"/> is neither
  /// <see cref="Riveted"/> nor <see cref="Cast"/>.</returns>
  public static string? Nozzle(string prefix, string side, string? kind) =>
    kind switch {
      Riveted => $"{prefix}{side}Riveted/*",
      Cast => $"{prefix}{side}Cast/*",
      _ => null,
    };
}
