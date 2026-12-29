using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>The axis-aligned bounds of one drawn element.</summary>
/// <param name="Path">The element's path in the shape, parents joined by <c>/</c>.</param>
/// <param name="Box">x1, y1, z1, x2, y2, z2 in sixteenths of the principal cell from its min corner, north frame.</param>
public sealed record DrawnPiece(string Path, double[] Box);

/// <summary>The coarse starting boxes of the cells no pin or edit has set, by the pattern of the pinned machines: a
/// cell with no control box has one body box, the full cube unless its drawn voxels fill less than
/// <see cref="FillBelow"/> of it, then their bounds; each control has one box per cell, the bounds of its voxels
/// there; a part has no id and an instrument no box; collision is split from selection only where a player stands, on a cell with no cell
/// above it whose topmost voxel layer covers at least <see cref="StandOn"/> of the cell's footprint.</summary>
public static class CoarseSeed {
  /// <summary>The share of a cell's 4096 voxels below which a body box takes the bounds of the drawn voxels.</summary>
  public const double FillBelow = 0.5;

  /// <summary>The share of the footprint the topmost voxel layer covers at the least for a cell to be stood on.</summary>
  public const double StandOn = 0.5;

  private const int N = 16;

  /// <summary>Seeds every unpinned cell and pins it. A cell's door boxes and flags, particle boxes and the boxes of
  /// the boxes of controls a moving part carries stay; every other box goes. A cell nothing is drawn in holds only those.</summary>
  /// <param name="doc">The document.</param>
  /// <param name="elements">The shape element paths of each control by id, from the layout file.</param>
  /// <param name="drawn">The drawn elements of the finished stage.</param>
  /// <param name="fillBelow">The fill share under which a body box takes the voxel bounds.</param>
  /// <param name="standOn">The footprint share that makes a cell one a player stands on.</param>
  /// <exception cref="BoxOpException">The document is read-only.</exception>
  public static OpResult Apply(
    BoxDoc doc,
    IReadOnlyDictionary<string, string[]> elements,
    IReadOnlyList<DrawnPiece> drawn,
    double fillBelow = FillBelow,
    double standOn = StandOn
  ) {
    if (doc.ReadOnly)
      throw new BoxOpException($"{doc.Machine} is read-only");
    return new OpResult(
      doc with {
        Cells = doc.Cells.ConvertAll(c =>
          c.Pinned ? c : SeedCell(doc, c, elements, drawn, fillBelow, standOn)
        ),
      },
      null
    );
  }

  private static Cell SeedCell(
    BoxDoc doc,
    Cell c,
    IReadOnlyDictionary<string, string[]> elements,
    IReadOnlyList<DrawnPiece> drawn,
    double fillBelow,
    double standOn
  ) {
    var kept = c
      .Boxes.Where(b =>
        b.Kind is BoxKind.Door or BoxKind.Particle
        || (
          b.Kind == BoxKind.Control
          && doc.Controls.Any(i => i.Id == b.Control && i.Tracked)
        )
      )
      .ToList();
    var openCollides = c
      .OpenCollides.Where(p =>
        kept.Any(b => b.Kind == BoxKind.Door && b.Control == p.Key)
      )
      .ToImmutableDictionary();

    var own = new Dictionary<string, List<double[]>>();
    var rest = new List<double[]>();
    foreach (DrawnPiece p in drawn) {
      double[]? at = Clip(p.Box, c);
      if (at == null)
        continue;
      string? id = Owner(doc, elements, p.Path);
      ControlInfo? info =
        id == null ? null : doc.Controls.First(i => i.Id == id);
      if (info == null || info.Kind == "part")
        rest.Add(at);
      else if (info.Kind is not ("door" or "instrument") && !info.Tracked) {
        if (!own.TryGetValue(id!, out List<double[]>? list))
          own[id!] = list = [];
        list.Add(at);
      }
    }

    var made = new List<(BoxKind Kind, double[] Box, string? Id)>();
    foreach ((string id, List<double[]> pieces) in own)
      made.Add((BoxKind.Body, Bounds(pieces), id));
    if (made.Count == 0 && rest.Count > 0) {
      bool[,,] fill = Voxels(rest);
      double[] bounds = Bounds(rest);
      double[] select = Share(fill) < fillBelow ? bounds : [0, 0, 0, N, N, N];
      if (
        doc.IndexOf(c.X, c.Y + 1, c.Z) < 0
        && Top(fill, bounds) >= standOn
        && !bounds.SequenceEqual(select)
      ) {
        made.Add((BoxKind.Selection, select, null));
        made.Add((BoxKind.Collision, bounds, null));
      } else
        made.Add((BoxKind.Body, select, null));
    }

    int next = c.Next;
    var boxes = new List<DocBox>(kept);
    foreach ((BoxKind kind, double[] box, string? id) in made)
      boxes.Add(new DocBox($"{c.X},{c.Y},{c.Z}/{next++}", kind, box, id));
    return c with {
      Pinned = true,
      SelectionNull = false,
      Boxes = [.. boxes],
      OpenCollides = openCollides,
      Next = next,
    };
  }

  private static string? Owner(
    BoxDoc doc,
    IReadOnlyDictionary<string, string[]> elements,
    string path
  ) {
    string? id = null;
    int length = -1;
    foreach (ControlInfo info in doc.Controls)
      foreach (string listed in elements.GetValueOrDefault(info.Id) ?? [])
        if (
          listed.Length > 0
          && listed[0] != '-'
          && Names(path, listed.StartsWith("Root/") ? listed[5..] : listed)
          && listed.Length > length
        ) {
          id = info.Id;
          length = listed.Length;
        }
    return id;
  }

  private static bool Names(string path, string element) =>
    path == element || path.StartsWith(element + "/", StringComparison.Ordinal);

  private static double[]? Clip(double[] box, Cell c) {
    double[] o = [c.X * N, c.Y * N, c.Z * N];
    var r = new double[6];
    for (int a = 0; a < 3; a++) {
      r[a] = Math.Max(box[a] - o[a], 0);
      r[a + 3] = Math.Min(box[a + 3] - o[a], N);
      if (r[a + 3] - r[a] < 1e-6)
        return null;
    }
    return r;
  }

  private static double[] Bounds(List<double[]> pieces) {
    var b = new double[6];
    for (int a = 0; a < 3; a++) {
      b[a] = Math.Floor(pieces.Min(p => p[a]) + 1e-6);
      b[a + 3] = Math.Ceiling(pieces.Max(p => p[a + 3]) - 1e-6);
    }
    return b;
  }

  private static bool[,,] Voxels(List<double[]> pieces) {
    var fill = new bool[N, N, N];
    foreach (double[] p in pieces)
      for (
        int x = (int)Math.Floor(p[0] + 1e-6);
        x < Math.Ceiling(p[3] - 1e-6);
        x++
      )
        for (
          int y = (int)Math.Floor(p[1] + 1e-6);
          y < Math.Ceiling(p[4] - 1e-6);
          y++
        )
          for (
            int z = (int)Math.Floor(p[2] + 1e-6);
            z < Math.Ceiling(p[5] - 1e-6);
            z++
          )
            fill[x, y, z] = true;
    return fill;
  }

  private static double Share(bool[,,] fill) =>
    fill.Cast<bool>().Count(v => v) / (double)(N * N * N);

  private static double Top(bool[,,] fill, double[] bounds) {
    int y = (int)bounds[4] - 1;
    int count = 0;
    for (int x = 0; x < N; x++)
      for (int z = 0; z < N; z++)
        if (fill[x, y, z])
          count++;
    return count / (double)(N * N);
  }
}
