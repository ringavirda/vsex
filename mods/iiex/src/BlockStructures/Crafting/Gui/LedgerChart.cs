using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;

namespace IronIndustryExpanded.BlockStructures.Crafting.Gui;

/// <summary>A thing of a <see cref="LedgerChart"/>.</summary>
/// <param name="Line">The index of its bill line.</param>
/// <param name="Column">Its column from the left, 0 for the farthest from a product.</param>
/// <param name="Row">Its row from the top, below <see cref="LedgerChart.Rows"/>.</param>
public sealed record LedgerNode(int Line, int Column, int Row);

/// <summary>A need drawn between two things.</summary>
/// <param name="From">The node index of the thing taken.</param>
/// <param name="To">The node index of the thing that needs it, in a column further right.</param>
public sealed record LedgerLink(int From, int To);

/// <summary>A level or upright stretch of a link, in GUI units from the chart's top left corner; one of
/// <paramref name="Width"/> and <paramref name="Height"/> is 0.</summary>
public readonly record struct LedgerStroke(
  double X,
  double Y,
  double Width,
  double Height
);

/// <summary>A bill laid out in columns: the products at the right, each other thing one column left of the
/// nearest thing that needs it. Kept tools, byproducts and headings have no node.</summary>
public sealed class LedgerChart {
  /// <summary>The side of a node in GUI units.</summary>
  public const double NodeSize = 32;

  private const double Gap = 5;
  private const double Exit = 5;
  private const double LaneStep = 5;

  private LedgerChart(
    IReadOnlyList<LedgerNode> nodes,
    IReadOnlyList<LedgerLink> links
  ) {
    Nodes = nodes;
    Links = links;
    Columns = nodes.Count == 0 ? 0 : nodes.Max(n => n.Column) + 1;
    Rows =
      nodes.Count == 0 ? 0 : nodes.GroupBy(n => n.Column).Max(c => c.Count());
  }

  /// <summary>The things, in the order of their bill lines.</summary>
  public IReadOnlyList<LedgerNode> Nodes { get; }

  /// <summary>The needs between them.</summary>
  public IReadOnlyList<LedgerLink> Links { get; }

  /// <summary>The number of columns; 0 for a chart without nodes.</summary>
  public int Columns { get; }

  /// <summary>The number of things in the fullest column; 0 for a chart without nodes.</summary>
  public int Rows { get; }

  /// <summary>Lays a bill out. A column starts in the order of the departments and is then sorted by the mean
  /// row of what its things are made of, and once more by the mean row of what they go into.</summary>
  /// <param name="lines">The lines of a bill in department order, null for a heading.</param>
  public static LedgerChart Of(IReadOnlyList<BillLine?> lines) {
    int[] shown =
    [
      .. Enumerable
        .Range(0, lines.Count)
        .Where(i =>
          lines[i] is { } line
          && line.Department != BillDepartment.Kept
          && line.Kind is not (BillLineKind.Kept or BillLineKind.Byproduct)
        ),
    ];
    var at = new Dictionary<(BillDepartment, BillLineKind, string), int>();
    for (int node = 0; node < shown.Length; node++) {
      BillLine line = lines[shown[node]]!;
      at.TryAdd((line.Department, line.Kind, line.Code), node);
    }
    LedgerLink[] links =
    [
      .. shown.SelectMany(
        (line, node) =>
          (lines[line]!.For ?? [])
            .Where(f => at.ContainsKey((f.Department, f.Kind, f.Code)))
            .Select(f => new LedgerLink(
              node,
              at[(f.Department, f.Kind, f.Code)]
            ))
            .Where(l => l.To != node)
            .Distinct()
      ),
    ];
    ILookup<int, int> parents = links.ToLookup(l => l.From, l => l.To);
    ILookup<int, int> children = links.ToLookup(l => l.To, l => l.From);

    var steps = new Dictionary<int, int>();
    int Steps(int node) {
      if (steps.TryGetValue(node, out int known))
        return known;
      steps[node] = 0;
      return steps[node] = parents[node]
        .Select(p => Steps(p) + 1)
        .DefaultIfEmpty(0)
        .Max();
    }

    int last = shown.Length == 0 ? 0 : shown.Select((_, n) => Steps(n)).Max();
    List<int>[] columns =
    [
      .. Enumerable
        .Range(0, last + 1)
        .Select(c =>
          Enumerable.Range(0, shown.Length).Where(n => last - steps[n] == c)
        )
        .Select(c => c.ToList()),
    ];
    int rows = columns.Max(c => c.Count);
    var row = new int[shown.Length];
    void Place(List<int> column) {
      for (int i = 0; i < column.Count; i++)
        row[column[i]] = ((rows - column.Count) / 2) + i;
    }
    void Sort(int column, ILookup<int, int> beside) {
      columns[column] =
      [
        .. columns[column]
          .OrderBy(n =>
            beside[n]
              .Select(b => (double)row[b])
              .DefaultIfEmpty(row[n])
              .Average()
          ),
      ];
      Place(columns[column]);
    }
    foreach (List<int> column in columns)
      Place(column);
    for (int c = 1; c <= last; c++)
      Sort(c, children);
    for (int c = last - 1; c >= 0; c--)
      Sort(c, parents);

    return new LedgerChart(
      [
        .. shown.Select(
          (line, node) => new LedgerNode(line, last - steps[node], row[node])
        ),
      ],
      links
    );
  }

  /// <summary>What lights with a node: itself, all it is made of down to the raw goods and all it goes into up
  /// to the products, with the links between.</summary>
  /// <param name="node">A node index.</param>
  /// <returns>For each node and each link whether it is lit.</returns>
  public (bool[] Nodes, bool[] Links) Lit(int node) {
    var nodes = new bool[Nodes.Count];
    var links = new bool[Links.Count];
    Follow(l => l.To, l => l.From);
    Follow(l => l.From, l => l.To);
    return (nodes, links);

    void Follow(
      System.Func<LedgerLink, int> near,
      System.Func<LedgerLink, int> far
    ) {
      var met = new HashSet<int> { node };
      var queue = new Queue<int>(met);
      while (queue.TryDequeue(out int from)) {
        nodes[from] = true;
        for (int i = 0; i < Links.Count; i++) {
          if (near(Links[i]) != from)
            continue;
          links[i] = true;
          if (met.Add(far(Links[i])))
            queue.Enqueue(far(Links[i]));
        }
      }
    }
  }

  /// <summary>The elbowed strokes of each link. Links between neighbouring columns share an upright
  /// with the others of whichever end has more of them; a link past several columns runs between the
  /// rows.</summary>
  /// <param name="columnPitch">From one column's left edge to the next, in GUI units, more than
  /// <see cref="NodeSize"/>.</param>
  /// <param name="rowPitch">From one row's top to the next, in GUI units, more than
  /// <see cref="NodeSize"/>.</param>
  /// <returns>For each link its strokes, from the thing taken to the thing that needs it.</returns>
  public IReadOnlyList<IReadOnlyList<LedgerStroke>> Strokes(
    double columnPitch,
    double rowPitch
  ) {
    double gutter = columnPitch - NodeSize - (2 * Gap);
    LedgerLink[] near =
    [
      .. Links.Where(l => Nodes[l.To].Column == Nodes[l.From].Column + 1),
    ];
    ILookup<int, LedgerLink> into = near.ToLookup(l => l.To);
    ILookup<int, LedgerLink> outOf = near.ToLookup(l => l.From);
    int Shared(LedgerLink link) =>
      into[link.To].Count() > outOf[link.From].Count() ? link.To : link.From;

    var leave = new Dictionary<int, double>();
    var arrive = new Dictionary<(int Node, int Column), double>();
    for (int c = 0; c < Columns; c++) {
      int[] leaving =
      [
        .. Links
          .Where(l => Nodes[l.From].Column == c)
          .Select(l => Nodes[l.To].Column == c + 1 ? Shared(l) : l.From)
          .Distinct()
          .OrderBy(n => Nodes[n].Column)
          .ThenBy(n => Nodes[n].Row),
      ];
      int[] arriving =
      [
        .. Links
          .Where(l => Nodes[l.To].Column == c + 1 && Nodes[l.From].Column < c)
          .Select(l => l.From)
          .Distinct()
          .OrderBy(n => Nodes[n].Row),
      ];
      double step = Math.Min(
        LaneStep,
        gutter / Math.Max(1, leaving.Length + arriving.Length)
      );
      double left = (c * columnPitch) + NodeSize + Gap;
      foreach (
        (int node, int lane) in leaving.Select((node, lane) => (node, lane))
      )
        if (Nodes[node].Column == c)
          leave[node] = left + (lane * step);
        else
          arrive[(node, c + 1)] = left + (lane * step);
      for (int i = 0; i < arriving.Length; i++)
        arrive[(arriving[i], c + 1)] = left + gutter - (i * step);
    }
    return [.. Links.Select(Route)];

    IReadOnlyList<LedgerStroke> Route(LedgerLink link) {
      LedgerNode from = Nodes[link.From];
      LedgerNode to = Nodes[link.To];
      double start = (from.Column * columnPitch) + NodeSize;
      double end = to.Column * columnPitch;
      double middle = NodeSize / 2;
      double fromY = (from.Row * rowPitch) + middle + Exit;
      double toY = (to.Row * rowPitch) + middle - Exit;
      if (to.Column == from.Column + 1) {
        double shared =
          Shared(link) == link.From
            ? leave[link.From]
            : arrive[(link.To, to.Column)];
        return
        [
          Level(start, shared, fromY),
          Upright(shared, fromY, toY),
          Level(shared, end, toY),
        ];
      }
      double x = leave[link.From];
      double spare = rowPitch - NodeSize;
      double lane =
        ((to.Row + (from.Row > to.Row ? 1 : 0)) * rowPitch)
        - (spare * (1 + (link.From % 3)) / 4);
      double near = arrive[(link.From, to.Column)];
      return
      [
        Level(start, x, fromY),
        Upright(x, fromY, lane),
        Level(x, near, lane),
        Upright(near, lane, toY),
        Level(near, end, toY),
      ];
    }

    static LedgerStroke Level(double from, double to, double y) =>
      new(Math.Min(from, to), y, Math.Abs(to - from), 0);

    static LedgerStroke Upright(double x, double from, double to) =>
      new(x, Math.Min(from, to), 0, Math.Abs(to - from));
  }
}
