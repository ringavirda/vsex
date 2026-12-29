using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Lining;

/// <summary>Redraws the laid bricks a changed cell stands behind, over or under across an edge of the chunk, for
/// <see cref="LiningLedgeMesh"/>. The game redraws a changed block's chunk and the chunks on its faces only.</summary>
internal sealed class LiningLedgeRedraw : ModSystem {
  private bool _marking;

  public override bool ShouldLoad(EnumAppSide forSide) =>
    forSide == EnumAppSide.Client;

  public override void StartClientSide(ICoreClientAPI api) =>
    api.Event.BlockChanged += (pos, _) => OnBlockChanged(api, pos);

  /// <summary>Marks the banded and hooped bricks one up or down and one aside of <paramref name="pos"/> dirty where
  /// both steps leave its chunk. Marking raises the event again, which is not answered.</summary>
  internal void OnBlockChanged(ICoreClientAPI capi, BlockPos pos) {
    if (_marking)
      return;
    _marking = true;
    try {
      foreach (BlockFacing level in BlockFacing.VERTICALS) {
        if (!Leaves(pos.Y, level.Normali.Y))
          continue;
        foreach (BlockFacing side in BlockFacing.HORIZONTALS) {
          if (!Leaves(pos.X, side.Normali.X) && !Leaves(pos.Z, side.Normali.Z))
            continue;
          BlockPos at = pos.AddCopy(level).Add(side);
          if (
            capi.World.BlockAccessor.GetBlock(at)
            is BlockBandedBrick
              or BlockHoopedBrick
          )
            capi.World.BlockAccessor.MarkBlockDirty(at);
        }
      }
    } finally {
      _marking = false;
    }
  }

  private static bool Leaves(int at, int step) =>
    step != 0
    && at / GlobalConstants.ChunkSize
      != (at + step) / GlobalConstants.ChunkSize;
}
