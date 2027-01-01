using System;
using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Flue;

/// <summary>One way gas enters a flue run.</summary>
/// <param name="Cell">The cell of the opening.</param>
/// <param name="Face">The side of <paramref name="Cell"/> the way in is on.</param>
/// <param name="Opening">The boiler, hood or fire that enters here.</param>
/// <param name="Chimney">The nearest lit chimney opening along the run; null when the run reaches none or has an open end.</param>
/// <param name="Own">Flue blocks from here to <paramref name="Chimney"/> that no other way in uses; 0 without a chimney.</param>
/// <param name="Shared">Flue blocks from here to <paramref name="Chimney"/> that another way in, lit or not, uses too; 0 without a chimney.</param>
public sealed record FlueInlet(
  BlockPos Cell,
  BlockFacing Face,
  FlueOpening Opening,
  FlueOpening? Chimney,
  int Own,
  int Shared
);

/// <summary>A side of a flue run that no flue, no opening and no solid face closes.</summary>
/// <param name="Cell">The cell of the flue block that is open, or the opening's own with nothing against it.</param>
/// <param name="Face">The side of <paramref name="Cell"/> that is open.</param>
/// <param name="Block">Which flue block of the run it is, by the shortest way from where the run was read, the first being 1; 0 for
/// an opening with nothing against it.</param>
public sealed record FlueEnd(BlockPos Cell, BlockFacing Face, int Block);

// A cell a walk read. Side is the side that faces the run; null for a flue block, of the run itself or the first past its cut.
internal readonly record struct FlueSight(
  BlockPos Cell,
  Block Block,
  BlockFacing? Side = null,
  bool Solid = false,
  FlueOpening? Opening = null
);

/// <summary>What a run of joined flue blocks connects, as read at one moment.</summary>
/// <param name="Cells">Every flue block of the run; empty when two openings stand face to face.</param>
/// <param name="Inlets">The boilers, hoods and fires on the run, lit or not.</param>
/// <param name="OpenEnds">The ends no opening and no solid face closes, the nearest first. With one on a flue block nothing on the run
/// reaches a chimney.</param>
/// <param name="Chimneys">Every chimney opening on the run, lit or not.</param>
/// <param name="Cut">Whether the run is longer than <see cref="CellLimit"/> blocks: the rest of it and what stands on the rest are left
/// out, so what is held depends on the block it was read from.</param>
public sealed record FlueRun(
  IReadOnlyCollection<BlockPos> Cells,
  IReadOnlyList<FlueInlet> Inlets,
  IReadOnlyList<FlueEnd> OpenEnds,
  IReadOnlyList<FlueOpening> Chimneys,
  bool Cut = false
) {
  /// <summary>The most flue blocks a run is read to.</summary>
  public const int CellLimit = 256;

  // The changes of an opening's gas in C and of its heat in kW that have a run read again.
  private const float GasStepC = 25f;
  private const float HeatStepKw = 1f;

  private Dictionary<(BlockPos, BlockFacing?), FlueSight> Seen { get; init; } =
  [];

  /// <summary>The cells against the run that are not loaded and were never read; the run may go on there.</summary>
  internal IReadOnlyCollection<BlockPos> Unread { get; private init; } = [];

  // Of each cell that reaches a chimney, the next one towards it; null at the chimney.
  private Dictionary<BlockPos, BlockPos?> Toward { get; init; } = [];

  /// <summary>The open ends smoke leaves by: those that face up; without one those that face to a side; without one those that
  /// face down.</summary>
  internal IReadOnlyList<FlueEnd> SmokingEnds =>
    OpenEnds.GroupBy(e => -e.Face.Normali.Y).MinBy(g => g.Key)?.ToList() ?? [];

  /// <summary>Whether what enters by <paramref name="inlet"/> passes <paramref name="cell"/> on its way to its chimney.</summary>
  /// <param name="inlet">One of <see cref="Inlets"/>.</param>
  /// <param name="cell">A cell of the run.</param>
  internal bool Leads(FlueInlet inlet, BlockPos cell) {
    for (
      BlockPos? at = inlet.Cell.AddCopy(inlet.Face);
      at != null;
      at = Toward.GetValueOrDefault(at)
    )
      if (at.Equals(cell))
        return Toward.ContainsKey(cell);
    return false;
  }

  /// <summary>Whether following the run again would find the same.</summary>
  /// <param name="blocks">The accessor of the world.</param>
  /// <returns>True too for what stands in an unloaded chunk; false once a cell of <see cref="Unread"/> can be read.</returns>
  internal bool Stands(IBlockAccessor blocks) =>
    IsUnchanged(blocks)
    && !Unread.Any(cell => FlueOpenings.IsLoaded(blocks, cell));

  /// <summary>Whether every loaded cell that was read is as it was.</summary>
  /// <param name="blocks">The accessor of the world.</param>
  internal bool IsUnchanged(IBlockAccessor blocks) {
    foreach (FlueSight sight in Seen.Values) {
      if (blocks.GetChunkAtBlockPos(sight.Cell) == null)
        continue;
      if (
        blocks.GetBlock(sight.Cell).BlockId != sight.Block.BlockId
        || sight.Side is { } side
          && FlueOpenings.IsLoaded(blocks, sight.Cell)
          && !IsAlike(Survey.Look(blocks, sight.Cell, side), sight)
      )
        return false;
    }
    return true;
  }

  // Whether two looks at a cell differ in nothing but heat, and in that by less than a step.
  private static bool IsAlike(FlueSight now, FlueSight kept) =>
    now == kept
    || now.Opening is { } opening
      && kept.Opening is { } before
      && Math.Abs(opening.GasHeat - before.GasHeat) <= GasStepC
      && Math.Abs(opening.HeatKw - before.HeatKw) <= HeatStepKw
      && now with {
        Opening = opening with {
          GasHeat = before.GasHeat,
          HeatKw = before.HeatKw,
        },
      } == kept;

  /// <summary>Follows the run that stands against <paramref name="from"/>.</summary>
  /// <param name="blocks">The accessor of the world.</param>
  /// <param name="from">An opening of a boiler, a hood, a fire or a chimney; an opening face to face with another is a run of no blocks, and
  /// one with nothing against it an open end.</param>
  /// <param name="last">The result before, which what is not loaded is read from.</param>
  /// <returns>The run as it stands. Past an unloaded cell that <paramref name="last"/> does not know it is not followed, and that cell is
  /// neither an opening nor an open end.</returns>
  public static FlueRun From(
    IBlockAccessor blocks,
    FlueOpening from,
    FlueRun? last = null
  ) {
    var run = new Survey(blocks, last);
    BlockPos next = from.Cell.AddCopy(from.Face);
    BlockFacing back = from.Face.Opposite;
    if (run.FlueAt(next) is { } flue && flue.OpensTo(back) && flue.Fits(from))
      return Follow(run, next, flue);

    run.Meet(from);
    FlueSight? sight = run.See(next, back);
    if (sight?.Opening is { } across)
      run.Meet(across);
    else if (sight is { Solid: false })
      run.Ends.Add(new FlueEnd(from.Cell, from.Face, 0));
    return run.Result([], false);
  }

  /// <summary>Follows the run the flue block in <paramref name="cell"/> is part of.</summary>
  /// <param name="blocks">The accessor of the world.</param>
  /// <param name="cell">The cell of a flue block.</param>
  /// <param name="last">The result before, which what is not loaded is read from.</param>
  /// <returns>The run as <see cref="From"/> gives it, the same but for <see cref="FlueEnd.Block"/> whichever of its blocks it is asked from unless it is <see cref="Cut"/>;
  /// null when <paramref name="cell"/> holds no flue block, or is not loaded and <paramref name="last"/> does not know it.</returns>
  public static FlueRun? Through(
    IBlockAccessor blocks,
    BlockPos cell,
    FlueRun? last = null
  ) {
    var run = new Survey(blocks, last);
    return run.FlueAt(cell) is { } flue ? Follow(run, cell.Copy(), flue) : null;
  }

  /// <summary>Whether an open end once met still is one, as far as can be read.</summary>
  /// <param name="blocks">The accessor of the world.</param>
  /// <param name="cell">The cell of the flue block that ended open.</param>
  /// <param name="face">The side of <paramref name="cell"/> it was open on.</param>
  /// <returns>True too when the cell or the one past it is not loaded.</returns>
  internal static bool MayEndOpen(
    IBlockAccessor blocks,
    BlockPos cell,
    BlockFacing face
  ) {
    BlockPos next = cell.AddCopy(face);
    BlockFacing back = face.Opposite;
    if (
      blocks.GetChunkAtBlockPos(cell) == null
      || !FlueOpenings.IsLoaded(blocks, next)
    )
      return true;
    if (
      blocks.GetBlock(cell) is not BlockBrickFlue flue
      || !flue.OpensTo(face)
      || blocks.GetBlock(next) is BlockBrickFlue other && other.OpensTo(back)
    )
      return false;
    FlueSight sight = Survey.Look(blocks, next, back);
    return !sight.Solid
      && (sight.Opening is not { } opening || !flue.Fits(opening));
  }

  private static FlueRun Follow(
    Survey run,
    BlockPos start,
    BlockBrickFlue first
  ) {
    var joined = new Dictionary<BlockPos, List<BlockPos>> { [start] = [] };
    var open = new Queue<(BlockPos, BlockBrickFlue, int)>([(start, first, 1)]);
    run.Pass(start, first);
    bool cut = false;
    while (
      open.TryDequeue(out (BlockPos Cell, BlockBrickFlue Flue, int Block) at)
    )
      foreach (BlockFacing face in BlockFacing.ALLFACES) {
        if (!at.Flue.OpensTo(face))
          continue;
        BlockPos next = at.Cell.AddCopy(face);
        BlockFacing back = face.Opposite;
        if (run.FlueAt(next) is { } other && other.OpensTo(back)) {
          run.Pass(next, other);
          if (!joined.ContainsKey(next)) {
            if (joined.Count == CellLimit) {
              cut = true;
              continue;
            }
            joined[next] = [];
            open.Enqueue((next, other, at.Block + 1));
          }
          joined[at.Cell].Add(next);
          continue;
        }
        FlueSight? sight = run.See(next, back);
        if (sight?.Opening is { } opening && at.Flue.Fits(opening))
          run.Meet(opening);
        else if (sight is { Solid: false })
          run.Ends.Add(new FlueEnd(at.Cell, face, at.Block));
      }
    return run.Result(joined, cut);
  }

  private sealed class Survey(IBlockAccessor blocks, FlueRun? last) {
    public List<FlueEnd> Ends { get; } = [];
    private readonly Dictionary<(BlockPos, BlockFacing?), FlueSight> _seen = [];
    private readonly HashSet<BlockPos> _unread = [];
    private readonly List<FlueOpening> _inlets = [];
    private readonly List<FlueOpening> _chimneys = [];

    public void Meet(FlueOpening opening) =>
      (opening.Kind == FlueOpeningKind.Chimney ? _chimneys : _inlets).Add(
        opening
      );

    // The flue block in a cell, as last read while the cell is not loaded.
    public BlockBrickFlue? FlueAt(BlockPos cell) =>
      (
        blocks.GetChunkAtBlockPos(cell) != null
          ? blocks.GetBlock(cell)
          : last?.Seen.GetValueOrDefault((cell, null)).Block
      ) as BlockBrickFlue;

    public void Pass(BlockPos cell, BlockBrickFlue flue) =>
      _seen[(cell, null)] = new FlueSight(cell, flue);

    // Null for a cell not loaded that was never read, or that holds another block since.
    public FlueSight? See(BlockPos cell, BlockFacing side) {
      FlueSight sight = default;
      if (FlueOpenings.IsLoaded(blocks, cell))
        sight = Look(blocks, cell, side);
      else if (
        last?.Seen.TryGetValue((cell, side), out sight) != true
        || blocks.GetChunkAtBlockPos(cell) != null
          && blocks.GetBlock(cell).BlockId != sight.Block.BlockId
      ) {
        _unread.Add(cell);
        return null;
      }
      return _seen[(cell, side)] = sight;
    }

    public static FlueSight Look(
      IBlockAccessor blocks,
      BlockPos cell,
      BlockFacing side
    ) {
      Block block = blocks.GetBlock(cell);
      return new FlueSight(
        cell,
        block,
        side,
        block.SideIsSolid(blocks, cell, side.Index),
        FlueOpenings.At(blocks, cell, side)
      );
    }

    public FlueRun Result(Dictionary<BlockPos, List<BlockPos>> joined, bool cut) {
      // Sorted, so that of two chimneys equally far every start of the walk names the same one.
      _chimneys.Sort((a, b) => Order(a).CompareTo(Order(b)));
      var toward =
        new Dictionary<BlockPos, (BlockPos? Next, FlueOpening Chimney)>();
      var open = new Queue<BlockPos>();
      bool draws = joined.Count == 0 || Ends.Count == 0;
      foreach (FlueOpening chimney in _chimneys.Where(c => draws && c.Lit)) {
        BlockPos foot = chimney.Cell.AddCopy(chimney.Face);
        if (joined.ContainsKey(foot) && toward.TryAdd(foot, (null, chimney)))
          open.Enqueue(foot);
      }
      while (open.TryDequeue(out BlockPos? at))
        foreach (BlockPos next in joined[at])
          if (toward.TryAdd(next, (at, toward[at].Chimney)))
            open.Enqueue(next);

      List<BlockPos> Path(BlockPos entry) {
        var path = new List<BlockPos>();
        for (
          BlockPos? at = toward.ContainsKey(entry) ? entry : null;
          at != null;
          at = toward[at].Next
        )
          path.Add(at);
        return path;
      }
      BlockPos EntryOf(FlueOpening inlet) => inlet.Cell.AddCopy(inlet.Face);

      Dictionary<BlockPos, int> uses = _inlets
        .Select(EntryOf)
        .SelectMany(Path)
        .GroupBy(c => c)
        .ToDictionary(g => g.Key, g => g.Count());
      FlueOpening? direct =
        joined.Count == 0 ? _chimneys.FirstOrDefault(c => c.Lit) : null;

      FlueInlet Inlet(FlueOpening opening) {
        BlockPos entry = EntryOf(opening);
        List<BlockPos> path = Path(entry);
        int own = path.Count(c => uses[c] == 1);
        return new FlueInlet(
          opening.Cell,
          opening.Face,
          opening,
          path.Count > 0 ? toward[entry].Chimney : direct,
          own,
          path.Count - own
        );
      }

      return new FlueRun(
        joined.Keys,
        [.. _inlets.Select(Inlet)],
        Ends,
        _chimneys,
        cut
      ) {
        Seen = _seen,
        Unread = _unread,
        Toward = toward.ToDictionary(t => t.Key, t => t.Value.Next),
      };
    }

    private static (int, int, int, int) Order(FlueOpening opening) =>
      (opening.Cell.X, opening.Cell.Z, opening.Cell.Y, opening.Face.Index);
  }
}
