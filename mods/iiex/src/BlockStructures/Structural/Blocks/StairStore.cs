using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Structural.Blocks;

/// <summary>What the two blocks that hold a <see cref="StairRails"/> store share: the boxes of the parts, the items they return and taking one off.</summary>
internal static class StairStore {
  /// <summary>The raking railing item and the newel item, by kind.</summary>
  internal static string ItemCodeOf(StairRails.PartKind kind) =>
    kind == StairRails.PartKind.Rail
      ? BlockCastIronStairs.RailingCode
      : BlockCastIronStairs.NewelCode;

  /// <summary>The selection boxes of a stair or railing: the block's own, then one box for each part it holds, or two for a raking railing.</summary>
  /// <param name="own">The block's own boxes; null for a block with none.</param>
  /// <returns><paramref name="own"/>, or none, for a position with no block entity or a block with no layout.</returns>
  internal static Cuboidf[] Selection(
    IBlockAccessor blocks,
    BlockPos pos,
    Cuboidf[]? own
  ) =>
    blocks.GetBlockEntity<BlockEntityCastIronStair>(pos) is { } be
      ? Boxes(be, StairRails.FacingAngle(be.Facing), own)
      : own ?? [];

  /// <summary>As <see cref="Selection"/>, for the collision boxes, which the block entity answers.</summary>
  internal static Cuboidf[] Collision(
    IBlockAccessor blocks,
    BlockPos pos,
    Cuboidf[]? own
  ) =>
    blocks.GetBlockEntity<BlockEntityCastIronStair>(pos) is { } be
      ? be.CollisionAt(new Vec3i(0, 0, 0), StairRails.FacingAngle(be.Facing))
        ?? own
        ?? []
      : own ?? [];

  /// <summary>The block's own boxes, then those of the parts <paramref name="be"/> holds.</summary>
  /// <param name="angle">The turn, in degrees, of a flight drawn climbing north.</param>
  /// <param name="own">The block's own boxes, already turned; null for a block with none.</param>
  internal static Cuboidf[] Boxes(
    BlockEntityCastIronStair be,
    int angle,
    Cuboidf[]? own
  ) =>
    BlockLayouts.PrincipalCell(be.Block) is not { } cell
      ? own ?? []
      :
      [
        .. own ?? [],
        .. ControlBoxes
          .Compose(cell.Turned(angle), id => ControlBoxes.StateOf(be, id))
          .Selection,
      ];

  /// <summary>One item for each part the stair or railing holds.</summary>
  internal static List<ItemStack> Items(
    IWorldAccessor world,
    IEnumerable<StairRails.PartKind> kinds
  ) =>
    [
      .. kinds
        .Select(k => world.GetItem(new AssetLocation(ItemCodeOf(k))))
        .Where(i => i != null)
        .Select(i => new ItemStack(i)),
    ];

  /// <summary>Takes the part at a selection box index off the stair or railing and returns what was placed.</summary>
  /// <param name="boxIndex">The index into the block's selection boxes.</param>
  /// <param name="ownCount">How many of the selection boxes are the block's own, ahead of its parts.</param>
  /// <returns>Null when the index is no part. A railing stood on a game stair goes with its last hand, giving back the newels of a hand that goes.</returns>
  internal static List<ItemStack>? Take(
    IWorldAccessor world,
    BlockPos pos,
    BlockEntityCastIronStair be,
    int boxIndex,
    int ownCount
  ) {
    StairRails held = be.Held;
    List<StairRails.Part> parts = held.Parts();
    int at = boxIndex - ownCount;
    if (at < 0 || at >= parts.Count)
      return null;
    StairRails.Part part = parts[at];
    var taken = new List<StairRails.PartKind> { part.Kind };
    StairRails next = held.Without(part.Kind, part.Side);
    if (be.Block is BlockCastIronRakingRailing) {
      if (part.Kind == StairRails.PartKind.Rail) {
        foreach (
          StairRails.PartKind newel in new[]
          {
            StairRails.PartKind.FrontNewel,
            StairRails.PartKind.BackNewel,
          }
        )
          if (next.Has(newel, part.Side)) {
            taken.Add(newel);
            next = next.Without(newel, part.Side);
          }
        string? hand = BlockCastIronStairs.RailWithout(
          be.Block.Variant["hand"],
          StairRails.SideNames[part.Side]
        );
        if (hand == null || hand == "none")
          world.BlockAccessor.SetBlock(0, pos);
        else {
          world.BlockAccessor.ExchangeBlock(
            world.GetBlock(be.Block.WithVariant("hand", hand)).BlockId,
            pos
          );
          world
            .BlockAccessor.GetBlockEntity<BlockEntityCastIronStair>(pos)
            ?.Set(next);
        }
        return Items(world, taken);
      }
    }
    be.Set(next);
    return Items(world, taken);
  }

  /// <summary>Serves a wrench click with sneak held on a stair or railing: takes the part aimed at off and gives it to the player.</summary>
  /// <returns>False when the click is no take-off or aims at no part, leaving it to the game.</returns>
  internal static bool TakeOff(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    int ownCount
  ) {
    if (
      !RailTakeOff.Armed(byPlayer)
      || world.BlockAccessor.GetBlockEntity<BlockEntityCastIronStair>(
        blockSel.Position
      )
        is not { } be
      || blockSel.SelectionBoxIndex - ownCount < 0
      || blockSel.SelectionBoxIndex - ownCount >= be.Held.Parts().Count
    )
      return false;
    if (
      world.Side != EnumAppSide.Server
      || !world.Claims.TryAccess(
        byPlayer,
        blockSel.Position,
        EnumBlockAccessFlags.BuildOrBreak
      )
    )
      return true;
    List<ItemStack>? returned = Take(
      world,
      blockSel.Position,
      be,
      blockSel.SelectionBoxIndex,
      ownCount
    );
    if (returned != null)
      RailTakeOff.Finish(world, byPlayer, blockSel.Position, returned);
    return true;
  }
}
