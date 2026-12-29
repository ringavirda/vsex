using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Structural;

/// <summary>Where a newel item goes on a stair: the side by the stair's hit rule and the front or back corner by the half of the climb aimed at.</summary>
internal static class StairNewelPlacement {
  private const string ClaimedCode = "claimed";

  /// <summary>The block that holds the newels of the stair aimed at: the stair itself where it holds its own parts, else the railing standing above a game stair.</summary>
  /// <returns>Null when the block aimed at is no upright stair and no stair railing.</returns>
  public static BlockPos? Holder(IBlockAccessor blocks, BlockPos aimed) {
    Block block = blocks.GetBlock(aimed);
    if (block is BlockCastIronStairs or BlockCastIronRakingRailing)
      return aimed;
    return BlockCastIronRakingRailing.UprightFacing(block) != null
      ? aimed.UpCopy()
      : null;
  }

  /// <summary>What adding a newel to the stair aimed at would do, decided without changing the world.</summary>
  /// <param name="player">The player placing; null skips the claim.</param>
  /// <param name="aim">The block aimed at and the hit on it; <see cref="Holder"/> must give a cell for it.</param>
  /// <returns>The holder's block entity (null where a game stair has no railing above it), the newel's kind and
  /// side, the parts once it is added (the parts now on a refusal) and the failure code: null when it is taken,
  /// else <see cref="ClaimedCode"/>, <see cref="RailingCell.TakenCode"/> for a corner that holds one,
  /// <see cref="StairRails.NeedsRailCode"/> for a game stair side with no railing and
  /// <see cref="StairRails.MidflightCode"/> for a back corner that a railed stair continues above.</returns>
  public static (
    BlockEntityCastIronStair? Holder,
    StairRails.PartKind Kind,
    int Side,
    StairRails After,
    string? Refusal
  ) Decide(IWorldAccessor world, IPlayer? player, BlockSelection aim) {
    IBlockAccessor blocks = world.BlockAccessor;
    BlockPos holder = Holder(blocks, aim.Position)!;
    BlockEntityCastIronStair? be =
      blocks.GetBlockEntity<BlockEntityCastIronStair>(holder);
    if (be == null)
      return (null, StairRails.PartKind.FrontNewel, 0, default, Refused());
    string facing = be.Facing;
    int side =
      BlockCastIronStairs.RailSideAt(facing, aim.HitPosition) == "left" ? 0 : 1;
    bool front = StairRails.FrontHalf(facing, aim.HitPosition);
    StairRails.PartKind kind = front
      ? StairRails.PartKind.FrontNewel
      : StairRails.PartKind.BackNewel;
    StairRails held = be.Held;
    string? refusal =
      Claimed() ? ClaimedCode
      : be.Block is BlockCastIronRakingRailing
      && !held.Has(StairRails.PartKind.Rail, side)
        ? StairRails.NeedsRailCode
      : held.Has(kind, side) ? RailingCell.TakenCode
      : !front && RailedAhead(blocks, holder, facing, side)
        ? StairRails.MidflightCode
      : null;
    return (
      be,
      kind,
      side,
      refusal == null ? held.With(kind, side) : held,
      refusal
    );

    bool Claimed() =>
      player != null
      && world.Claims.TestAccess(
        player,
        holder,
        EnumBlockAccessFlags.BuildOrBreak
      ) != EnumWorldAccessResponse.Granted;

    string Refused() => Claimed() ? ClaimedCode : StairRails.NeedsRailCode;
  }

  /// <summary>Adds a newel to the stair aimed at.</summary>
  /// <param name="player">The player placing; null skips the claim.</param>
  /// <param name="aim">The block aimed at and the hit on it.</param>
  /// <param name="apply">Whether to change the world; false only decides.</param>
  /// <returns>Null when the newel is taken, else the failure code <see cref="Decide"/> names.</returns>
  public static string? Place(
    IWorldAccessor world,
    IPlayer? player,
    BlockSelection aim,
    bool apply
  ) {
    (BlockEntityCastIronStair? be, _, _, StairRails after, string? refusal) =
      Decide(world, player, aim);
    if (refusal == null && apply)
      be!.Set(after);
    return refusal;
  }

  // Whether the next stair of the flight, one cell on and one up, holds a railing on the side.
  private static bool RailedAhead(
    IBlockAccessor blocks,
    BlockPos holder,
    string facing,
    int side
  ) {
    (int x, int z) = StairRails.Climb(facing);
    BlockPos next = holder.AddCopy(x, 1, z);
    return BlockEntityCastIronStair.HeldAt(blocks, next, facing) is { } ahead
      && ahead.Has(StairRails.PartKind.Rail, side);
  }
}
