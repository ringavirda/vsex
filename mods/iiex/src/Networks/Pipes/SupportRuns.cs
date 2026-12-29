using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Pipes;

/// <summary>Walks a run of cells joined to each other and decides which of them draw a support, whatever the cells are.</summary>
internal static class SupportRuns {
  /// <summary>The longest run, in cells, that is walked; a longer run draws one support a cell.</summary>
  public const int MaxCells = 64;

  private static readonly object SignatureLock = new();

  /// <summary>The run <paramref name="pos"/> belongs to in walk order with the support each cell draws: the walk starts at the end with the lowest (x, y, z), or at the lowest cell of a ring, and at the first cell not carried puts the support on the next cell if that can hold one and no port carries it, else on the cell itself, else goes on. A cell is carried when it draws, when a joined cell draws, or when <paramref name="carriedByPort"/> says so.</summary>
  /// <typeparam name="TPick">The support a cell can hold.</typeparam>
  /// <param name="pos">A member of the run.</param>
  /// <param name="joined">The members joined to a cell, at most two; the join must hold in both directions.</param>
  /// <param name="pick">The support a cell can hold, or null when it has none to stand against.</param>
  /// <param name="carriedByPort">Whether a cell, given its joined cells, has a port facing something that carries it.</param>
  /// <param name="maxCells">The longest run walked.</param>
  /// <returns>The cells of the run with what each draws (null for none), or null when the run has more than <paramref name="maxCells"/> cells.</returns>
  public static IReadOnlyList<(BlockPos Pos, TPick? Pick)>? Walk<TPick>(
    BlockPos pos,
    System.Func<BlockPos, IReadOnlyList<BlockPos>> joined,
    System.Func<BlockPos, TPick?> pick,
    System.Func<BlockPos, IReadOnlyList<BlockPos>, bool> carriedByPort,
    int maxCells
  )
    where TPick : struct {
    List<BlockPos>? cells = Gather(pos, joined, maxCells);
    if (cells == null)
      return null;

    int n = cells.Count;
    bool ring = n > 2 && cells.All(c => joined(c).Count == 2);
    var picks = new TPick?[n];
    var stands = new bool[n];
    var portCarried = new bool[n];
    for (int i = 0; i < n; i++) {
      picks[i] = pick(cells[i]);
      stands[i] = picks[i] != null;
      portCarried[i] = carriedByPort(cells[i], joined(cells[i]));
    }
    bool[] carried = [.. portCarried];

    var drawn = new TPick?[n];
    int Next(int i) =>
      ring ? (i + 1) % n
      : i + 1 < n ? i + 1
      : -1;
    int Prev(int i) => ring ? (i + n - 1) % n : i - 1;
    void Carry(int i) {
      if (i >= 0 && i < n)
        carried[i] = true;
    }
    for (int i = 0; i < n; i++) {
      if (carried[i])
        continue;
      int next = Next(i);
      if (next >= 0 && stands[next] && !portCarried[next]) {
        drawn[next] = picks[next];
        Carry(i);
        Carry(next);
        Carry(Next(next));
      } else if (stands[i]) {
        drawn[i] = picks[i];
        Carry(Prev(i));
        Carry(i);
        Carry(next);
      }
    }

    var result = new (BlockPos, TPick?)[n];
    for (int i = 0; i < n; i++)
      result[i] = (cells[i], drawn[i]);
    return result;
  }

  /// <summary>Marks one cell of each other chunk a run crosses for redraw when its signature differs from the one last seen for its first cell, so cells in a neighbouring chunk follow a change made here.</summary>
  /// <param name="capi">The client; the signatures last seen live in its object cache under <paramref name="cacheKey"/>.</param>
  /// <param name="cacheKey">The object cache key of the kind of run, one signature map a key.</param>
  /// <param name="start">The first cell of the run in walk order.</param>
  /// <param name="signature">A hash of the run's cells and picks.</param>
  /// <param name="cells">Every cell of the run.</param>
  /// <param name="pos">The cell being drawn, whose chunk is not marked.</param>
  public static void Announce(
    ICoreClientAPI capi,
    string cacheKey,
    BlockPos start,
    int signature,
    IEnumerable<BlockPos> cells,
    BlockPos pos
  ) {
    ConcurrentDictionary<BlockPos, int> seen = Signatures(capi, cacheKey);
    if (seen.TryGetValue(start, out int last) && last == signature)
      return;
    seen[start.Copy()] = signature;
    var marked = new HashSet<(int, int, int, int)> { Chunk(pos) };
    foreach (BlockPos cell in cells) {
      if (!marked.Add(Chunk(cell)))
        continue;
      BlockPos at = cell.Copy();
      capi.Event.EnqueueMainThreadTask(
        () => capi.World.BlockAccessor.MarkBlockDirty(at),
        "iiexsupportrun"
      );
    }
  }

  private static (int, int, int, int) Chunk(BlockPos pos) =>
    (pos.X >> 5, pos.Y >> 5, pos.Z >> 5, pos.dimension);

  private static ConcurrentDictionary<BlockPos, int> Signatures(
    ICoreClientAPI capi,
    string cacheKey
  ) {
    lock (SignatureLock) {
      if (
        capi.ObjectCache.TryGetValue(cacheKey, out object? existing)
        && existing is ConcurrentDictionary<BlockPos, int> map
      )
        return map;
      var created = new ConcurrentDictionary<BlockPos, int>();
      capi.ObjectCache[cacheKey] = created;
      return created;
    }
  }

  private static int Compare(BlockPos a, BlockPos b) {
    int c = a.X.CompareTo(b.X);
    if (c == 0)
      c = a.Y.CompareTo(b.Y);
    return c == 0 ? a.Z.CompareTo(b.Z) : c;
  }

  // The run of pos in walk order, or null when it has more than maxCells cells.
  private static List<BlockPos>? Gather(
    BlockPos pos,
    System.Func<BlockPos, IReadOnlyList<BlockPos>> joined,
    int maxCells
  ) {
    var seen = new Dictionary<BlockPos, IReadOnlyList<BlockPos>> {
      [pos.Copy()] = joined(pos),
    };
    var open = new Stack<BlockPos>();
    open.Push(pos.Copy());
    while (open.Count > 0) {
      foreach (BlockPos next in seen[open.Pop()]) {
        if (seen.ContainsKey(next))
          continue;
        if (seen.Count >= maxCells)
          return null;
        seen[next] = joined(next);
        open.Push(next);
      }
    }

    BlockPos[] ends =
    [
      .. seen.Where(e => e.Value.Count < 2).Select(e => e.Key),
    ];
    BlockPos start = (ends.Length > 0 ? ends : [.. seen.Keys]).Aggregate(
      (a, b) => Compare(a, b) <= 0 ? a : b
    );
    var order = new List<BlockPos> { start };
    BlockPos? previous = null;
    BlockPos current = start;
    while (true) {
      BlockPos? step = seen[current]
        .Where(p => previous == null || !p.Equals(previous))
        .OrderBy(p => p, Comparer<BlockPos>.Create(Compare))
        .Cast<BlockPos?>()
        .FirstOrDefault();
      if (step == null || step.Equals(start))
        break;
      order.Add(step);
      previous = current;
      current = step;
    }
    return order;
  }
}
