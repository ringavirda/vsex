using System.Collections.Generic;
using ExpandedLib.Migrations;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ExpandedLib.Blocks;

/// <summary>Bares the snowed blocks that hold a block entity and that nothing melts
/// (<see cref="SnowCoverPatch.BareOfStuckSnow"/>) as their chunk column loads on the server, such as
/// the game's shingled roof beams snowed in by an older exlib. The block is exchanged, so its entity
/// and what it holds stay.</summary>
internal sealed class StuckSnowAtLoad : ChunkColumnSweeperModSystem {
  private const int RunIntervalMs = 200;

  private readonly Dictionary<int, int> _bare = [];
  private readonly List<BlockPos> _due = [];

  // A column is noted before its chunks can be read through the accessor, so the work waits for a tick.
  protected override void OnStartedServer(ICoreServerAPI api) =>
    api.Event.RegisterGameTickListener(_ => Run(), RunIntervalMs);

  protected override bool BuildWork() {
    foreach (Block block in _sapi.World.Blocks)
      if (
        block?.Code != null
        && SnowCoverPatch.BareOfStuckSnow(block, _sapi) is { } bare
      )
        _bare[block.BlockId] = bare.BlockId;
    return _bare.Count > 0;
  }

  private protected override bool MayHold(IWorldChunk chunk) => false;

  protected override int VisitCell(
    IBlockAccessor ba,
    BlockPos pos,
    int blockId
  ) => 0;

  protected override int VisitChunkEntities(IWorldChunk chunk) {
    foreach ((BlockPos pos, BlockEntity entity) in chunk.BlockEntities)
      if (entity?.Block != null && _bare.ContainsKey(entity.Block.BlockId))
        _due.Add(pos.Copy());
    return 0;
  }

  internal void Run() {
    if (_due.Count == 0)
      return;
    IBlockAccessor ba = _sapi.World.BlockAccessor;
    // A position whose chunk has gone reads as air and is noted again when it loads.
    foreach (BlockPos pos in _due)
      if (_bare.TryGetValue(ba.GetBlock(pos).BlockId, out int bare))
        ba.ExchangeBlock(bare, pos);
    _due.Clear();
  }
}
