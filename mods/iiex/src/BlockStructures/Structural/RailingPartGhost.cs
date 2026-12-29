using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Structural;

/// <summary>The ghost of a held railing or newel post: the pieces the click would add, in the cell it adds them to,
/// as the placement decides it. Client side.</summary>
internal static class RailingPartGhost {
  /// <summary>What a click with a part of <paramref name="kind"/> at <paramref name="selection"/> would add.</summary>
  /// <param name="player">The local player aiming; its eye and look aim a side face.</param>
  /// <returns>The railing cell or the stair holding the parts, the pieces added (on a refusal the part alone,
  /// drawn refused) and the refusal; null when the stair aimed at has no block entity to hold a newel.</returns>
  public static AimedPlacement? Of(
    ICoreClientAPI capi,
    IPlayer player,
    BlockSelection selection,
    RailingCell.PartKind kind
  ) {
    IWorldAccessor world = capi.World;
    if (
      kind == RailingCell.PartKind.Newel
      && StairNewelPlacement.Holder(world.BlockAccessor, selection.Position)
        != null
    )
      return OnStair(capi, player, selection);
    (BlockPos cell, double x, double z) = RailingCellPlacement.Aim(
      world.BlockAccessor,
      selection,
      Eye(player.Entity),
      Look(player.Entity)
    );
    if (RailingCellPlacement.Railing(world) is not { } railing)
      return null;
    (RailingCell before, int index, RailingCell after, string? refusal) =
      RailingCellPlacement.Decide(world, player, cell, kind, x, z);
    List<StairRails.Piece> pieces =
      refusal == null
        ? RailingPartMesh.Added(
          BlockEntityCastIronRailing.PiecesAt(
            world.BlockAccessor,
            cell,
            before
          ),
          BlockEntityCastIronRailing.PiecesAt(world.BlockAccessor, cell, after)
        )
        : Alone(kind, index);
    return new(railing, cell, refusal, Mesh(capi, railing, pieces));
  }

  /// <summary>The eye of <paramref name="entity"/> in the world.</summary>
  public static Vec3d Eye(EntityAgent entity) =>
    entity.SidedPos.XYZ.Add(entity.LocalEyePos);

  /// <summary>The unit look direction of <paramref name="entity"/>.</summary>
  public static Vec3d Look(EntityAgent entity) {
    Vec3f view = entity.SidedPos.GetViewVector();
    return new Vec3d(view.X, view.Y, view.Z);
  }

  private static AimedPlacement? OnStair(
    ICoreClientAPI capi,
    IPlayer player,
    BlockSelection selection
  ) {
    (
      BlockEntityCastIronStair? holder,
      StairRails.PartKind kind,
      int side,
      StairRails after,
      string? refusal
    ) = StairNewelPlacement.Decide(capi.World, player, selection);
    if (holder == null)
      return null;
    List<StairRails.Piece> pieces =
      refusal == null
        ? RailingPartMesh.Added(
          holder.PiecesOf(holder.Held),
          holder.PiecesOf(after)
        )
        : holder.PiecesOf(default(StairRails).With(kind, side));
    return new(
      holder.Block,
      holder.Pos,
      refusal,
      Mesh(capi, holder.Block, pieces)
    );
  }

  private static List<StairRails.Piece> Alone(
    RailingCell.PartKind kind,
    int index
  ) =>
    (
      kind == RailingCell.PartKind.Straight
        ? new RailingCell(1 << index, 0)
        : new RailingCell(0, 1 << index)
    )
      .Pieces(0, 0)
      .ConvertAll(p => new StairRails.Piece(p.Name, p.RotationY, 0));

  // One instance per set of pieces, so the ghost uploads each once.
  private static MeshData? Mesh(
    ICoreClientAPI capi,
    Block block,
    List<StairRails.Piece> pieces
  ) =>
    pieces.Count == 0
      ? null
      : ExMeshCache.GetOrCreate(
        capi,
        block,
        "ghost|"
          + string.Join(
            ",",
            pieces.ConvertAll(p => $"{p.Name}{p.RotationY}@{p.Lift}")
          ),
        () => RailingPartMesh.Compose(capi, capi.Tesselator, block, pieces)
      );
}
