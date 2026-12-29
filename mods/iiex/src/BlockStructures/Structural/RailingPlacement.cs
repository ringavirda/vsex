using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Structural;

/// <summary>What a click with a railing does, decided without changing the world: the placement carries it out and the ghost draws it.</summary>
/// <param name="Placed">The block <paramref name="Cell"/> holds once the click is taken; for a side already railed, the block standing there.</param>
/// <param name="Cell">The cell the click changes.</param>
/// <param name="Joins">Whether <paramref name="Placed"/> is a further state of the block standing in <paramref name="Cell"/>, exchanged for it.</param>
/// <param name="Rail">The railing the click adds, alone.</param>
/// <param name="RailCell">The cell <paramref name="Rail"/> is drawn in.</param>
/// <param name="Refusal">The failure code the click is refused with; null when it is taken.</param>
/// <param name="Side">The side of the stair the railing takes, 0 for left and 1 for right.</param>
internal sealed record RailingPlacement(
  Block Placed,
  BlockPos Cell,
  bool Joins,
  Block Rail,
  BlockPos RailCell,
  string? Refusal,
  int Side
) {
  /// <summary>The failure code for a cell in another player's claim, as the game's own placement gives it.</summary>
  public const string ClaimedCode = "claimed";

  private const string OccupiedCode = "notreplaceable";

  /// <summary>The railing the click adds, where it would stand.</summary>
  public AimedPlacement Ghost => new(Rail, RailCell, Refusal);

  /// <summary>Where a raking railing goes: on the side aimed at of a cast-iron stair, which keeps it in its own state, or in the cell above any other upright stair, where one already standing takes the other side.</summary>
  /// <param name="player">The player placing; null skips the claim on the aimed cell and the one above it.</param>
  /// <param name="aim">The block aimed at, a stair or a raking railing standing on one, and the hit on it.</param>
  /// <returns>Null when the block aimed at is neither.</returns>
  public static RailingPlacement? OnStair(
    IWorldAccessor world,
    IPlayer? player,
    BlockSelection aim
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    BlockPos at = aim.Position;
    BlockPos above = at.UpCopy();
    Block aimed = blocks.GetBlock(at);
    string? facing = aimed is BlockCastIronStairs or BlockCastIronRakingRailing
      ? aimed.Variant["horizontalorientation"]
      : BlockCastIronRakingRailing.UprightFacing(aimed);
    if (facing == null)
      return null;
    string side = BlockCastIronStairs.RailSideAt(facing, aim.HitPosition);
    if (
      world.GetBlock(BlockCastIronRakingRailing.CodeOf(side, facing))
      is not { } rail
    )
      return null;
    string? claimed =
      Claimed(world, player, at) || Claimed(world, player, above)
        ? ClaimedCode
        : null;

    int sideIndex = side == "left" ? 0 : 1;
    if (aimed is BlockCastIronStairs)
      return new(
        aimed,
        at,
        true,
        rail,
        above,
        claimed
          ?? (
            blocks
              .GetBlockEntity<BlockEntityCastIronStair>(at)
              ?.Held.Has(StairRails.PartKind.Rail, sideIndex) == true
              ? BlockCastIronStairs.RailTakenCode
              : null
          ),
        sideIndex
      );
    BlockPos cell = aimed is BlockCastIronRakingRailing ? at : above;
    Block standing = blocks.GetBlock(cell);
    if (
      standing is BlockCastIronRakingRailing
      && standing.Variant["horizontalorientation"] == facing
    )
      return Joined(world, standing, cell, side, rail, claimed);
    return new(
      rail,
      cell,
      false,
      rail,
      cell,
      claimed ?? (standing.IsReplacableBy(rail) ? null : OccupiedCode),
      sideIndex
    );
  }

  private static RailingPlacement? Joined(
    IWorldAccessor world,
    Block standing,
    BlockPos cell,
    string side,
    Block rail,
    string? claimed
  ) {
    string? next = BlockCastIronStairs.RailAfter(
      standing.Variant["hand"],
      side
    );
    Block? placed =
      next == null
        ? standing
        : world.GetBlock(standing.WithVariant("hand", next));
    return placed == null
      ? null
      : new(
        placed,
        cell,
        true,
        rail,
        cell,
        claimed ?? (next == null ? BlockCastIronStairs.RailTakenCode : null),
        side == "left" ? 0 : 1
      );
  }

  private static bool Claimed(
    IWorldAccessor world,
    IPlayer? player,
    BlockPos cell
  ) =>
    player != null
    && world.Claims.TestAccess(player, cell, EnumBlockAccessFlags.BuildOrBreak)
      != EnumWorldAccessResponse.Granted;

  private static bool Obstructed(
    IWorldAccessor world,
    Block rail,
    BlockPos cell
  ) =>
    rail.GetCollisionBoxes(world.BlockAccessor, cell) is { Length: > 0 } boxes
    && world.GetIntersectingEntities(cell, boxes, e => e.IsInteractable).Length
      != 0;
}
