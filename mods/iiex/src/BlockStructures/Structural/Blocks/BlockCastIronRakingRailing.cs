using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Structural.Blocks;

/// <summary>
/// A raking railing standing in the cell above an upright stair that keeps no rail state of its own,
/// drawn and boxed where an iron-tread stair carries it. It is set by the raking railing item and
/// breaks, giving the item back, when the stair under it goes or turns.
/// </summary>
[BlockRegister]
public class BlockCastIronRakingRailing : Block, IClickPipelineHost {
  /// <summary>The refusal code for a block that is no stair, or a stair that is upside down, resolved through <c>placefailure-</c>.</summary>
  public const string NotStairCode = "iiex-railnotstair";

  private const string CodePrefix = "iiex:castiron-rakingrailing-";

  /// <summary>The way an upright stair climbs.</summary>
  /// <returns>The stair's <c>horizontalorientation</c>; null when <paramref name="block"/> is no stair or stands upside down.</returns>
  public static string? UprightFacing(Block block) =>
    block is BlockStairs
    && (block.Variant["verticalorientation"] ?? block.Variant["updown"]) == "up"
      ? block.Variant["horizontalorientation"]
      : null;

  /// <summary>The railing of one <paramref name="hand"/> for a stair climbing toward <paramref name="facing"/>.</summary>
  internal static AssetLocation CodeOf(string hand, string facing) =>
    new(CodePrefix + hand + "-" + facing);

  /// <summary>Takes the right click ahead of a wrench held while sneaking, as the take-off needs.</summary>
  public BlockCastIronRakingRailing() {
    PlacedPriorityInteract = true;
    Clicks = new ClickPipeline().Rule("takeoff", TakeOffClick);
  }

  /// <inheritdoc/>
  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) => StairStore.Selection(blockAccessor, pos, null);

  /// <inheritdoc/>
  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) => StairStore.Collision(blockAccessor, pos, null);

  /// <inheritdoc/>
  public override Cuboidf[] GetParticleCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) => ParticleCollisionBoxes ?? GetCollisionBoxes(blockAccessor, pos);

  /// <inheritdoc/>
  public ClickPipeline Clicks { get; }

  /// <summary>A wrench in the main hand with sneak held takes the railing or newel aimed at off, and the block with the last railing; any other click is left to the game.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private ClickAnswer TakeOffClick(StructureClick click) =>
    StairStore.TakeOff(click.World, click.Player, click.PrincipalSelection, 0)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  /// <summary>The base help and how to take a part off.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      RailTakeOff.Help(world),
    ];

  /// <summary>Breaks the railing, giving it back, when the block under it is no longer an upright stair climbing the way it was drawn for.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    if (
      UprightFacing(world.BlockAccessor.GetBlock(pos.DownCopy()))
      != Variant["horizontalorientation"]
    )
      world.BlockAccessor.BreakBlock(pos, null);
  }

  /// <summary>One raking railing item for each hand the block carries and one newel item for each newel on it.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    [
      .. StairStore.Items(
        world,
        world
          .BlockAccessor.GetBlockEntity<BlockEntityCastIronStair>(pos)
          ?.Held.PlacedKinds()
          ?? []
      ),
    ];

  /// <summary>The raking railing item, which also names the block in the block info.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    RailingStack(world, 1);

  private static ItemStack RailingStack(IWorldAccessor world, int quantity) =>
    new(
      world.GetItem(new AssetLocation(BlockCastIronStairs.RailingCode)),
      quantity
    );
}
