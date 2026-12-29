using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>Drops the cells of a stretch of main shaft that lost its support: all of it when it holds fewer than
/// <see cref="ShaftSupports.MinPoints"/> carrying points, else the cells past <see cref="ShaftSupports.MaxSpan"/> or
/// <see cref="ShaftSupports.MaxOverhang"/>. Cells queued by a neighbour removal are judged every <see cref="PeriodMs"/>,
/// each stretch once per pass; the player whose break or take-off queued one is told what went. Server side only.</summary>
public sealed class ShaftDropSystem : ModSystem {
  /// <summary>The longest stretch walked, in cells; a longer one holds and leaves the queue.</summary>
  internal const int MaxStretch = 256;

  /// <summary>The period of the judging tick, in milliseconds.</summary>
  internal const int PeriodMs = 250;

  /// <summary>The player whose action queued a cell and the support block that went; the line names it in the player's language.</summary>
  internal readonly record struct Cause(IServerPlayer Player, Block Support);

  private readonly object _lock = new();
  private readonly HashSet<BlockPos> _pending = [];
  private readonly Dictionary<BlockPos, Cause> _causes = [];
  private readonly Dictionary<BlockPos, Cause> _broken = [];
  private Cause? _current;
  private ICoreServerAPI? _api;

  /// <summary>How many stretches the passes have walked, one per stretch per pass.</summary>
  internal int Walks { get; private set; }

  /// <summary>The cells waiting to be judged: shaft and bevel cells whose neighbour was removed, and cells of a stretch
  /// that reached an unloaded chunk. A cell leaves the set when it is judged, when its own chunk is unloaded, and when its
  /// stretch is longer than <see cref="MaxStretch"/>.</summary>
  internal IReadOnlyCollection<BlockPos> Pending {
    get {
      lock (_lock)
        return [.. _pending];
    }
  }

  /// <inheritdoc/>
  public override bool ShouldLoad(EnumAppSide forSide) =>
    forSide == EnumAppSide.Server;

  /// <inheritdoc/>
  public override void StartServerSide(ICoreServerAPI api) {
    _api = api;
    api.Event.RegisterGameTickListener(_ => Pass(api.World), PeriodMs);
    api.Event.BreakBlock += (
      IServerPlayer player,
      BlockSelection selection,
      ref float _,
      ref EnumHandling _
    ) =>
      NoteBreak(
        selection.Position,
        player,
        api.World.BlockAccessor.GetBlock(selection.Position)
      );
  }

  /// <inheritdoc/>
  public override void Dispose() {
    lock (_lock) {
      _pending.Clear();
      _causes.Clear();
      _broken.Clear();
    }
    _api = null;
    base.Dispose();
  }

  /// <summary>Queues the cell at <paramref name="pos"/> when the block now at <paramref name="neibpos"/> is gone: air or
  /// replaceable at 6000 or more. Does nothing on the client, with no system loaded, or when that block is still there.</summary>
  /// <param name="world">The world of the callback.</param>
  /// <param name="pos">The shaft or bevel cell whose neighbour changed.</param>
  /// <param name="neibpos">The neighbour that changed.</param>
  internal static void Notify(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    if (world.Side != EnumAppSide.Server)
      return;
    Block now = world.BlockAccessor.GetBlock(neibpos);
    if (now.Id != 0 && now.Replaceable < 6000)
      return;
    ShaftDropSystem? system =
      world.Api.ModLoader.GetModSystem<ShaftDropSystem>();
    system?.Enqueue(pos, system.BrokenAt(neibpos));
  }

  /// <summary>Adds a cell to the pending set.</summary>
  /// <param name="pos">The cell; copied.</param>
  /// <param name="cause">The player to tell when the cell's stretch falls; null for none. An earlier cause of the same
  /// cell stands.</param>
  internal void Enqueue(BlockPos pos, Cause? cause = null) {
    lock (_lock) {
      _pending.Add(pos.Copy());
      if (cause is { } c)
        _causes.TryAdd(pos.Copy(), c);
    }
  }

  /// <summary>Records that a player is breaking the block at a cell, until the next judging pass.</summary>
  /// <param name="pos">The cell; copied.</param>
  /// <param name="player">The player breaking it.</param>
  /// <param name="support">The block there.</param>
  internal void NoteBreak(BlockPos pos, IServerPlayer player, Block support) {
    lock (_lock)
      _broken[pos.Copy()] = new Cause(player, support);
  }

  private Cause? BrokenAt(BlockPos pos) {
    lock (_lock)
      return _broken.TryGetValue(pos, out Cause c) ? c : null;
  }

  private enum Verdict {
    Stays,
    Falls,
    Waits,
  }

  /// <summary>Judges every pending cell once, the cells queued by a judgement of the pass included. A cell of a stretch
  /// already walked in this pass takes that stretch's verdict.</summary>
  /// <param name="world">The server world.</param>
  internal void Pass(IWorldAccessor world) {
    var seen = new Dictionary<BlockPos, Verdict>();
    var judged = new HashSet<BlockPos>();
    while (true) {
      BlockPos[] batch;
      lock (_lock)
        batch = [.. _pending.Where(p => !judged.Contains(p))];
      if (batch.Length == 0)
        break;
      foreach (BlockPos pos in batch) {
        judged.Add(pos);
        JudgeOne(world, pos, seen);
      }
    }
    lock (_lock)
      _broken.Clear();
  }

  private void JudgeOne(
    IWorldAccessor world,
    BlockPos pos,
    Dictionary<BlockPos, Verdict> seen
  ) {
    Verdict verdict;
    if (seen.TryGetValue(pos, out Verdict known)) {
      verdict = known;
    } else {
      lock (_lock)
        _current = _causes.TryGetValue(pos, out Cause c) ? c : null;
      verdict = Judge(world, pos, seen);
      _current = null;
    }
    if (verdict != Verdict.Waits)
      lock (_lock) {
        _pending.Remove(pos);
        _causes.Remove(pos);
      }
  }

  private Verdict Judge(
    IWorldAccessor world,
    BlockPos pos,
    Dictionary<BlockPos, Verdict> seen
  ) {
    Block block = world.BlockAccessor.GetBlock(pos);
    if (block is BlockCastIronBevel bevel)
      return JudgeBevel(world, pos, bevel, seen);
    if (!ShaftSupports.IsMember(block))
      return Verdict.Stays;
    Verdict verdict = Evaluate(world.BlockAccessor, pos, seen, out var cells);
    if (verdict == Verdict.Falls) {
      List<BlockPos> broken = LeaveBevels(world, cells, null);
      Fall(world, broken);
      Record(seen, broken, verdict);
    }
    return verdict;
  }

  private Verdict JudgeBevel(
    IWorldAccessor world,
    BlockPos pos,
    BlockCastIronBevel bevel,
    Dictionary<BlockPos, Verdict> seen
  ) {
    IBlockAccessor accessor = world.BlockAccessor;
    if (!SurroundingsLoaded(accessor, pos))
      return Verdict.Waits;
    BlockFacing positive = BevelJunction.Positive(
      BevelJunction.AxisOf(bevel.Orientation)
    );
    bool nests = Nests(accessor, pos);
    if (nests && Carries(accessor, pos))
      return Verdict.Stays;
    BlockFacing[] through = [positive, positive.Opposite];
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      if (
        face.Axis == positive.Axis
          ? ShaftEnds.Kind(accessor, pos, face) == EndKind.Joined
          : BevelJunction.Connected(accessor, pos, face)
      )
        Enqueue(pos.AddCopy(face), _current);
    if (nests)
      return Verdict.Stays;
    foreach (BlockFacing face in through)
      switch (ShaftEnds.Kind(accessor, pos, face)) {
        case EndKind.Port
          when accessor.GetBlock(pos.AddCopy(face)) is not BlockCastIronBevel:
          return Verdict.Stays;
        case EndKind.Box:
          return Verdict.Stays;
      }
    var cells = new List<BlockPos>();
    bool joined = false;
    bool takesBevel = false;
    foreach (BlockFacing face in through) {
      if (ShaftEnds.Kind(accessor, pos, face) != EndKind.Joined)
        continue;
      joined = true;
      Verdict verdict = Evaluate(
        accessor,
        pos.AddCopy(face),
        seen,
        out var stretch
      );
      if (verdict != Verdict.Falls) {
        if (!takesBevel && cells.Count > 0) {
          List<BlockPos> partial = LeaveBevels(world, cells, pos);
          Fall(world, partial);
          Record(seen, partial, Verdict.Falls);
        }
        return verdict;
      }
      takesBevel |= stretch.Contains(pos);
      cells.AddRange(stretch.Where(c => !cells.Contains(c)));
    }
    if ((takesBevel || !joined) && !cells.Contains(pos))
      cells.Add(pos.Copy());
    List<BlockPos> broken = LeaveBevels(world, cells, pos);
    Fall(world, broken);
    Record(seen, broken, Verdict.Falls);
    return Verdict.Falls;
  }

  private Verdict Evaluate(
    IBlockAccessor accessor,
    BlockPos start,
    Dictionary<BlockPos, Verdict> seen,
    out List<BlockPos> cells
  ) {
    cells = [];
    if (seen.TryGetValue(start, out Verdict known))
      return known;
    Walks++;
    List<BlockPos> stretch = Stretch(accessor, start, out bool overBound);
    if (overBound) {
      Record(seen, stretch, Verdict.Stays);
      return Verdict.Stays;
    }
    Verdict verdict;
    if (stretch.Any(c => !SurroundingsLoaded(accessor, c))) {
      verdict = Verdict.Waits;
    } else if (stretch.Any(c => ShaftSupports.Supported(accessor, c))) {
      List<BlockPos> line =
      [
        .. stretch
          .Where(c => ShaftSupports.IsMember(accessor.GetBlock(c)))
          .OrderBy(c => c.X)
          .ThenBy(c => c.Y)
          .ThenBy(c => c.Z),
      ];
      cells = ShaftSupports.Overspan(accessor, line);
      verdict = cells.Count > 0 ? Verdict.Falls : Verdict.Stays;
    } else {
      verdict = Verdict.Falls;
      cells = stretch;
    }
    if (verdict != Verdict.Falls)
      Record(seen, stretch, verdict);
    return verdict;
  }

  private static Verdict Record(
    Dictionary<BlockPos, Verdict> seen,
    IEnumerable<BlockPos> cells,
    Verdict verdict
  ) {
    foreach (BlockPos cell in cells)
      seen[cell] = verdict;
    return verdict;
  }

  private static bool Nests(IBlockAccessor accessor, BlockPos cell) =>
    accessor.GetBlock(cell) is BlockCastIronBevel
    && BevelJunction
      .Plan(
        accessor,
        cell,
        ((BlockCastIronBevel)accessor.GetBlock(cell)).Orientation,
        (accessor.GetBlockEntity(cell) as BlockEntityCastIronBevel)?.ThroughEnd,
        (accessor.GetBlockEntity(cell) as BlockEntityCastIronBevel)?.BranchGears
          ?? []
      )
      .Arm != null;

  private static bool Carries(IBlockAccessor accessor, BlockPos cell) =>
    (accessor.GetBlockEntity(cell) as BlockEntityCastIronBevel)?.ThroughEnd
    != null;

  private static bool SurroundingsLoaded(
    IBlockAccessor accessor,
    BlockPos cell
  ) =>
    BlockFacing.ALLFACES.All(face =>
      accessor.GetChunkAtBlockPos(cell.AddCopy(face)) != null
    );

  /// <summary>The shaft cells joined in line from <paramref name="start"/> and the bevels at their through ends.</summary>
  /// <returns>The cells; when the stretch is longer than <see cref="MaxStretch"/>, the <see cref="MaxStretch"/> cells
  /// walked and <paramref name="overBound"/> is true.</returns>
  private static List<BlockPos> Stretch(
    IBlockAccessor accessor,
    BlockPos start,
    out bool overBound
  ) {
    overBound = false;
    var cells = new List<BlockPos> { start.Copy() };
    var queue = new Queue<BlockPos>();
    queue.Enqueue(start.Copy());
    while (queue.Count > 0) {
      BlockPos cell = queue.Dequeue();
      BlockFacing north = ShaftEnds.NorthFace(accessor.GetBlock(cell));
      foreach (BlockFacing face in new[] { north, north.Opposite }) {
        BlockPos beside = cell.AddCopy(face);
        switch (ShaftEnds.Kind(accessor, cell, face)) {
          case EndKind.Joined when !cells.Contains(beside):
            if (cells.Count >= MaxStretch) {
              overBound = true;
              return cells;
            }
            cells.Add(beside);
            queue.Enqueue(beside);
            break;
          case EndKind.Port
            when accessor.GetBlock(beside) is BlockCastIronBevel bevel
              && BevelJunction.AxisOf(bevel.Orientation) == face.Axis
              && !cells.Contains(beside):
            cells.Add(beside);
            break;
        }
      }
    }
    return cells;
  }

  private List<BlockPos> LeaveBevels(
    IWorldAccessor world,
    List<BlockPos> cells,
    BlockPos? judged
  ) {
    var broken = new List<BlockPos>();
    foreach (BlockPos cell in cells)
      if (
        world.BlockAccessor.GetBlock(cell) is BlockCastIronBevel
        && !cell.Equals(judged)
      )
        Enqueue(cell);
      else
        broken.Add(cell);
    return broken;
  }

  private void Fall(IWorldAccessor world, List<BlockPos> cells) {
    foreach (BlockPos cell in cells)
      world.BlockAccessor.BreakBlock(cell, null);
    if (cells.Count > 0 && _current is { } cause)
      cause.Player.SendLocalisedMessage(
        GlobalConstants.GeneralChatGroup,
        cause.Support is BlockCastIronShaft
          ? "iiex:shaftdrop-cut"
          : "iiex:shaftdrop-fell",
        Lang.GetMatchingL(
          cause.Player.LanguageCode,
          cause.Support.Code.Domain + ":block-" + cause.Support.Code.Path
        )
      );
  }
}
