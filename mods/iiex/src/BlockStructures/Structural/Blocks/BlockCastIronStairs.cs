using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Structural.Blocks;

/// <summary>
/// The iron-tread and the grating stairs: an <c>ExStairs</c> whose block entity holds up to two raking railings and,
/// on each side, a newel post at the front and at the back, set by the railing and newel items used on it and given
/// back when taken off or when the stair breaks.
/// </summary>
[BlockRegister]
public class BlockCastIronStairs : BlockExStairs, IClickPipelineHost {
  /// <summary>The raking railing item a stair gives back for each rail it carries.</summary>
  public const string RailingCode = "iiex:castrailing-raking";

  /// <summary>The newel item a stair gives back for each newel it carries.</summary>
  public const string NewelCode = "iiex:castnewel";

  /// <summary>The refusal code for a side that already carries a rail, resolved through <c>placefailure-</c>.</summary>
  public const string RailTakenCode = "iiex-stairrailtaken";

  private static readonly string[] Canonical =
  [
    "verticalorientation",
    "horizontalorientation",
    "cover",
  ];

  /// <summary>The side of a stair, seen from its foot looking up the flight, that a hit lies on.</summary>
  /// <param name="orientation">The stair's <c>horizontalorientation</c>: the way the flight climbs.</param>
  /// <param name="hit">The hit position on the stair's block, each axis 0..1.</param>
  /// <returns><c>left</c> or <c>right</c>; a hit on the midline is <c>right</c>.</returns>
  public static string RailSideAt(string orientation, Vec3d hit) =>
    (
      orientation switch {
        "north" => hit.X < 0.5,
        "east" => hit.Z < 0.5,
        "south" => hit.X > 0.5,
        _ => hit.Z > 0.5,
      }
    )
      ? "left"
      : "right";

  /// <summary>The <c>hand</c> a railing standing on a game stair and wearing <paramref name="rail"/> takes when a railing is set on its <paramref name="side"/>.</summary>
  /// <returns>The new hand, or null when that side already carries one.</returns>
  public static string? RailAfter(string rail, string side) =>
    rail == "none" ? side
    : rail != side && rail != "both" ? "both"
    : null;

  /// <summary>The <c>hand</c> left when the railing on <paramref name="side"/> is taken off.</summary>
  /// <returns>The new hand, with <c>none</c> for no railing left; null when there is no railing to take off.</returns>
  public static string? RailWithout(string rail, string side) =>
    rail == "none" ? null
    : rail == "both" ? (side == "left" ? "right" : "left")
    : "none";

  /// <summary>Takes the right click ahead of a wrench held while sneaking, as the take-off needs.</summary>
  public BlockCastIronStairs() {
    PlacedPriorityInteract = true;
    Clicks = new ClickPipeline().Rule("takeoff", TakeOffClick);
  }

  /// <inheritdoc/>
  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    StairStore.Selection(
      blockAccessor,
      pos,
      base.GetSelectionBoxes(blockAccessor, pos)
    );

  /// <inheritdoc/>
  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    StairStore.Collision(
      blockAccessor,
      pos,
      base.GetCollisionBoxes(blockAccessor, pos)
    );

  /// <inheritdoc/>
  public override Cuboidf[] GetParticleCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) => ParticleCollisionBoxes ?? GetCollisionBoxes(blockAccessor, pos);

  /// <inheritdoc/>
  public ClickPipeline Clicks { get; }

  /// <summary>A wrench in the main hand with sneak held takes the railing or newel aimed at off; any other click is left to the game.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private ClickAnswer TakeOffClick(StructureClick click) =>
    StairStore.TakeOff(
      click.World,
      click.Player,
      click.PrincipalSelection,
      SelectionBoxes?.Length ?? 0
    )
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  /// <summary>The base help and, while the stair carries a part, how to take it off.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] help =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    return
      world.BlockAccessor.GetBlockEntity<BlockEntityCastIronStair>(
        selection.Position
      )
        is { Held.IsEmpty: false }
      ? [.. help, RailTakeOff.Help(world)]
      : help;
  }

  /// <summary>The bare north stair, uncovered where the block has covers, and one item for each railing and newel it holds.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    [
      BareStack(world),
      .. StairStore.Items(
        world,
        world
          .BlockAccessor.GetBlockEntity<BlockEntityCastIronStair>(pos)
          ?.Held.PlacedKinds()
          ?? []
      ),
    ];

  /// <summary>The bare stair, as <see cref="GetDrops"/>.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    BareStack(world);

  private ItemStack BareStack(IWorldAccessor world) =>
    new(
      world.BlockAccessor.GetBlock(
        this.WithVariants(Canonical, ["up", "north", "free"])
      )
    );
}
