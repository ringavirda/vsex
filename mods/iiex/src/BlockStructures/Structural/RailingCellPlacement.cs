using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Structural;

/// <summary>Where a railing or newel item goes and whether the cell takes it.</summary>
internal static class RailingCellPlacement {
  private const string ClaimedCode = "claimed";
  private const string OccupiedCode = "notreplaceable";

  /// <summary>The cell a click adds to and the point on its top face the click aims at.</summary>
  /// <param name="selection">What the player aims at.</param>
  /// <param name="eye">The player's eye in the world.</param>
  /// <param name="look">The unit look direction.</param>
  /// <returns>The cell, and x and z each 0..1 from its north-west corner. A railing cell or a top face gives the hit itself; a side face of the block below gives where the look ray crosses the plane of the cell's floor, clamped to the cell.</returns>
  public static (BlockPos Cell, double X, double Z) Aim(
    IBlockAccessor blocks,
    BlockSelection selection,
    Vec3d eye,
    Vec3d look
  ) {
    BlockPos at = selection.Position;
    if (blocks.GetBlock(at) is BlockCastIronRailing)
      return (at, selection.HitPosition.X, selection.HitPosition.Z);
    BlockPos cell = at.UpCopy();
    if (selection.Face == BlockFacing.UP || look.Y >= -1e-6)
      return (cell, selection.HitPosition.X, selection.HitPosition.Z);
    double t = (cell.Y - eye.Y) / look.Y;
    return (
      cell,
      GameMath.Clamp(eye.X + t * look.X - cell.X, 0, 1),
      GameMath.Clamp(eye.Z + t * look.Z - cell.Z, 0, 1)
    );
  }

  /// <summary>What adding a part to a cell would do, decided without changing the world.</summary>
  /// <param name="player">The player placing; null skips the claim.</param>
  /// <param name="kind">The part added.</param>
  /// <param name="x">0..1 from the cell's west side, where the click aims.</param>
  /// <param name="z">0..1 from the cell's north side.</param>
  /// <returns>The cell's parts now (none where no railing cell stands), the edge or corner aimed at, the parts
  /// once the part is added (the same on a refusal) and the failure code; null for a taken part.</returns>
  public static (
    RailingCell Before,
    int Index,
    RailingCell After,
    string? Refusal
  ) Decide(
    IWorldAccessor world,
    IPlayer? player,
    BlockPos cell,
    RailingCell.PartKind kind,
    double x,
    double z
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    RailingCell before =
      blocks.GetBlockEntity<BlockEntityCastIronRailing>(cell)?.Cell ?? default;
    int index =
      kind == RailingCell.PartKind.Straight
        ? RailingCell.EdgeAt(x, z)
        : RailingCell.CornerAt(x, z);
    if (
      player != null
      && world.Claims.TestAccess(
        player,
        cell,
        EnumBlockAccessFlags.BuildOrBreak
      ) != EnumWorldAccessResponse.Granted
    )
      return (before, index, before, ClaimedCode);
    if (
      Railing(world) is not { } railing
      || (
        blocks.GetBlockEntity<BlockEntityCastIronRailing>(cell) == null
        && !blocks.GetBlock(cell).IsReplacableBy(railing)
      )
    )
      return (before, index, before, OccupiedCode);
    string? refusal = before.TryAdd(kind, index, out RailingCell after);
    return (before, index, after, refusal);
  }

  /// <summary>The railing cell block.</summary>
  /// <returns>Null when it is not registered.</returns>
  public static Block? Railing(IWorldAccessor world) =>
    world.GetBlock(new AssetLocation("iiex:castiron-railing"));

  /// <summary>Adds a part to a cell.</summary>
  /// <param name="player">The player placing; null skips the claim.</param>
  /// <param name="apply">Whether to change the world; false only decides.</param>
  /// <returns>Null when the part is taken, else the failure code.</returns>
  public static string? Place(
    IWorldAccessor world,
    IPlayer? player,
    BlockPos cell,
    RailingCell.PartKind kind,
    double x,
    double z,
    bool apply
  ) {
    (_, _, RailingCell after, string? refusal) = Decide(
      world,
      player,
      cell,
      kind,
      x,
      z
    );
    if (refusal != null || !apply)
      return refusal;
    IBlockAccessor blocks = world.BlockAccessor;
    BlockEntityCastIronRailing? be =
      blocks.GetBlockEntity<BlockEntityCastIronRailing>(cell);
    if (be == null) {
      blocks.SetBlock(Railing(world)!.BlockId, cell);
      be = blocks.GetBlockEntity<BlockEntityCastIronRailing>(cell);
    }
    be?.Set(after);
    return null;
  }
}
