using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Migrations;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ExpandedLib.Structures;

/// <summary>Brings the filler cells of a standing footprint up to what its block declares, as the principal's
/// or a cell's chunk column loads on the server: a cell that differs is laid, and a filler the principal no
/// longer reserves, or whose principal's cell holds air, is cleared. A declared cell that is gone or holds
/// something else is left and logged, but for the cells <see cref="OlderFootprint"/> gives back. The fillers of an
/// <see cref="OlderFillerHost"/> are otherwise left as they stand.</summary>
internal sealed class FootprintAtLoad : ChunkColumnSweeperModSystem {
  private const int RunIntervalMs = 200;

  private readonly HashSet<int> _principalIds = [];
  private int _fillerId;

  // Principals and filler cells noted and not yet looked at, and those that wait for another column.
  private readonly HashSet<BlockPos> _due = [];
  private readonly HashSet<BlockPos> _waiting = [];
  private readonly HashSet<BlockPos> _logged = [];

  // A footprint may reach into a column that loads after this one, so the work waits for a tick, and for a
  // later column where one is still missing.
  protected override void OnStartedServer(ICoreServerAPI api) {
    api.Event.ChunkColumnLoaded += (_, _) => {
      _due.UnionWith(_waiting);
      _waiting.Clear();
    };
    api.Event.RegisterGameTickListener(_ => Run(), RunIntervalMs);
  }

  protected override bool BuildWork() {
    _fillerId = _sapi.World.GetBlock(StructureFillers.FillerCode)?.BlockId ?? 0;
    foreach (Block block in _sapi.World.Blocks)
      if (
        block is { Code: not null }
        && block is IFillerHost host
        && (
          StructureFillers.Offsets(host.FillerOffsets).Count > 0
          || !RefitCells.None(block)
        )
      )
        _principalIds.Add(block.BlockId);
    return _fillerId != 0 && _principalIds.Count > 0;
  }

  protected override bool ShouldVisit(int blockId) =>
    blockId == _fillerId || _principalIds.Contains(blockId);

  private protected override bool MayHold(IWorldChunk chunk) =>
    chunk.Data.ContainsBlock(_fillerId)
    || _principalIds.Any(chunk.Data.ContainsBlock);

  protected override int VisitCell(IBlockAccessor ba, BlockPos pos, int blockId) {
    _due.Add(pos);
    return 0;
  }

  internal void Run() {
    if (_due.Count == 0)
      return;
    BlockPos[] due = [.. _due];
    _due.Clear();
    var reserved = new Dictionary<BlockPos, HashSet<BlockPos>>();
    IBlockAccessor ba = _sapi.World.BlockAccessor;
    // A position whose chunk has gone reads as air and is noted again when it loads.
    foreach (BlockPos pos in due) {
      try {
        if (ba.GetBlockEntity(pos) is BlockEntityStructureFiller filler)
          ClearUnreserved(filler, reserved);
        else
          BringUpToDate(pos);
      } catch (Exception e) {
        _sapi.Logger.Warning(
          "[exlib] {0} at {1}: its footprint is left as it is. {2}",
          ba.GetBlock(pos).Code,
          pos,
          e
        );
      }
    }
  }

  private void BringUpToDate(BlockPos principal) {
    IWorldAccessor world = _sapi.World;
    Block block = world.BlockAccessor.GetBlock(principal);
    if (!_principalIds.Contains(block.BlockId))
      return;
    if (
      OlderFootprint.MayHaveLostCells(block)
      && !OlderFootprint.Heal(_sapi, block, principal)
    ) {
      _waiting.Add(principal);
      return;
    }
    if (OlderFillerHost.Is(block))
      return;

    var host = (IFillerHost)block;
    // Cells a block reserves beyond its declaration are laid by its own code and are not compared.
    HashSet<BlockPos> declared =
    [
      .. StructureFillers
        .FootprintCells(host, principal, host.StructureAngle)
        .Select(c => c.Pos),
      .. RefitCells.All(block, principal).Select(c => c.Cell.Pos),
    ];

    List<FillerCell> extra = [];
    bool changed = false;
    foreach (FillerCell cell in Reserved(block, principal)) {
      if (!declared.Contains(cell.Pos))
        continue;
      if (world.BlockAccessor.GetChunkAtBlockPos(cell.Pos) == null) {
        _waiting.Add(principal);
        continue;
      }
      if (
        world.BlockAccessor.GetBlockEntity(cell.Pos)
          is BlockEntityStructureFiller be
        && principal.Equals(be.Principal)
      )
        changed |= StructureFillers.Lay(be, cell);
      else if (_logged.Add(cell.Pos)) {
        Block there = world.BlockAccessor.GetBlock(cell.Pos);
        _sapi.Logger.Notification(
          "[exlib] {0} at {1}: its cell at {2} {3}; left as it is.",
          block.Code,
          principal,
          cell.Pos,
          there.Id == 0 ? "is gone" : "holds " + there.Code
        );
      }
    }
    if (changed)
      CellSplitBlocks.Restand(world.BlockAccessor, principal);
  }

  private List<FillerCell> Reserved(Block block, BlockPos principal) =>
    MegablockFootprint.Of(block)?.ReservedCellsAt(_sapi.World, principal)
    ?? StructureFillers.FootprintCells(
      (IFillerHost)block,
      principal,
      ((IFillerHost)block).StructureAngle
    );

  private void ClearUnreserved(
    BlockEntityStructureFiller filler,
    Dictionary<BlockPos, HashSet<BlockPos>> reserved
  ) {
    if (filler.Principal is not { } principal)
      return;
    IWorldAccessor world = _sapi.World;
    if (world.BlockAccessor.GetChunkAtBlockPos(principal) == null) {
      _waiting.Add(filler.Pos);
      return;
    }
    Block block = world.BlockAccessor.GetBlock(principal);
    // Air is a principal broken while this cell was not loaded; any other block, an unknown one among them,
    // keeps its fillers.
    if (block.Id != 0) {
      if (!_principalIds.Contains(block.BlockId) || OlderFillerHost.Is(block))
        return;
      if (!reserved.TryGetValue(principal, out HashSet<BlockPos>? held))
        reserved[principal] = held = [
          .. Reserved(block, principal).Select(c => c.Pos),
        ];
      if (held.Contains(filler.Pos))
        return;
    }
    StructureFillers.RemoveFillers(
      world,
      principal,
      [new FillerCell(filler.Pos, false, null)]
    );
  }
}
