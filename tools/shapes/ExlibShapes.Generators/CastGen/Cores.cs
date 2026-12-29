using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Generators;

/// <summary>Step 10: the dry sand core of a cored feature.</summary>
public static partial class Cores {
  /// <summary>The length of each print along the run, in voxels, where the spec's print names none.</summary>
  public const double DefaultPrint = 2;

  [GeneratedRegex("^Print")]
  private static partial Regex PrintName();

  /// <summary>The core of a cored feature: its elements as the sand's role texture, prints, elements over 16 cut as
  /// the cast's are, flush pairs among its elements resolved. With no <paramref name="walls"/>, each end of the run
  /// gets a print of the feature's section.
  /// With walls, a face is what the feature's elements cover of its bounds' plane, so a stepped feature's face is
  /// the elements that reach that plane and a print never stands where the feature does not. A face no wall of
  /// <paramref name="walls"/> stands over, at an end of the run, gets a print of that face; a face walls stand over
  /// in part gets a print through each opening, which reaches past the walls that bound it by the print length; a
  /// run end the walls close entirely gets none. When both run ends are closed, a side face no wall stands over is
  /// an opening too and gets a print of the face reaching outward by the print length; with an open run end such a
  /// face gets none. A wall stands over a face only where it meets the face's plane, within
  /// <see cref="Corefit.Meet"/>. The run is the feature's longest axis (x before y before z on a
  /// tie) unless the print names one. The record carries the <c>core</c> slot (<c>of</c>, <c>feature</c>,
  /// <c>run</c>, <c>prints</c>) the corefit gate reads.</summary>
  /// <param name="ctx">The context; its settings give the core role's texture.</param>
  /// <param name="item">The core item's name.</param>
  /// <param name="cast">The code of the cast item the feature belongs to.</param>
  /// <param name="handoff">The cored feature step 2 handed on. Its print is a number, the print length in
  /// voxels, or an object with <c>length</c> and <c>run</c> (<c>x</c>, <c>y</c> or <c>z</c>); null gives
  /// <see cref="DefaultPrint"/> on the longest axis.</param>
  /// <param name="spec">The spec text the provenance hash is taken over.</param>
  /// <param name="walls">The cast leaves around the feature, in the feature's frame; null or empty leaves every
  /// face open.</param>
  /// <param name="allowance">One allowance step in voxels, for the flush pass over the feature's elements.</param>
  /// <exception cref="CastGenException">The feature has no elements, the print is malformed, an element is named
  /// like a print, walls are given and leave the feature no opening, or no rule resolves a flush pair of its
  /// elements.</exception>
  public static GenOutput Make(
    GenContext ctx,
    string item,
    string cast,
    CoreHandoff handoff,
    string spec,
    IReadOnlyList<Leaf>? walls = null,
    double allowance = Spec.DefaultAllowance
  ) {
    if (handoff.Elements.Count == 0)
      throw new CastGenException(
        $"{item}: core \"{handoff.Feature}\" has no elements"
      );
    foreach (Leaf l in handoff.Elements)
      if (PrintName().IsMatch(l.Name))
        throw new CastGenException(
          $"{item}: element \"{l.Name}\" is named like a print"
        );
    (double length, int run) = ReadPrint(item, handoff);
    Box all = Bounds(handoff.Elements.Select(l => l.Box));
    string key = "#" + ctx.Settings.RoleKey("core");

    List<Leaf> leaves =
    [
      .. Flush
        .Resolve(
          [
            .. handoff.Elements.Select(l =>
              Styled(l.Name, l.Element, key, "core")
            ),
          ],
          new HashSet<string>(),
          allowance,
          false,
          []
        )
        .Leaves,
    ];
    List<(double[] From, double[] To)> seats = Seat(
      all,
      [.. handoff.Elements.Select(l => l.Box)],
      run,
      length,
      walls ?? []
    );
    if (seats.Count == 0)
      throw new CastGenException(
        $"{item}: core \"{handoff.Feature}\" is walled on every face, no print can leave it"
      );
    for (int i = 0; i < seats.Count; i++) {
      string name = $"Print{i + 1}";
      var e = new Element {
        Name = name,
        From = seats[i].From,
        To = seats[i].To,
      };
      foreach (string face in FaceAxes.Names)
        e.Faces.Add(new(face, new Face()));
      leaves.Add(Styled(name, e, key, "core"));
    }
    leaves = Splits.Apply(leaves);
    leaves = Uvs.Assign(ctx, item, leaves);

    var rec = new PartRecord { Shape = item + ".json", Owner = "generated" };
    rec.Kinds.Add("core");
    var shape = new Shape();
    foreach (Leaf l in leaves) {
      rec.Elements[l.Name] = new ElementPart { Stage = "cast", Role = "core" };
      shape.Elements.Add(Named(l));
    }
    Textures(ctx, shape, leaves);
    rec.Carried["core"] = new JObject {
      ["of"] = cast,
      ["feature"] = handoff.Feature,
      ["run"] = "xyz"[run].ToString(),
      ["prints"] = new JArray("Print*"),
    };

    string hash = Provenance.InputHash(
      spec,
      "",
      Provenance.Sha256Of(
        CanonicalWriter.Write(Flush.ShapeOf(handoff.Elements))
          + $"\n{handoff.Feature} {run} {length.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
          + string.Concat(
            seats.Select(t =>
              string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"\n{string.Join(",", t.From)} {string.Join(",", t.To)}"
              )
            )
          )
      ),
      Provenance.Sha256Of(key)
    );
    return new GenOutput(item, rec.Kinds, shape, rec, hash);
  }

  private const double Eps = 1e-9;

  private static bool Over(Box w, Box all, int a, bool hi, double plane) =>
    (
      hi
        ? w.Hi[a] > plane + Eps && w.Lo[a] <= plane + Corefit.Meet + Eps
        : w.Lo[a] < plane - Eps && w.Hi[a] >= plane - Corefit.Meet - Eps
    )
    && Enumerable
      .Range(0, 3)
      .Where(k => k != a)
      .All(k => w.Hi[k] > all.Lo[k] + Eps && w.Lo[k] < all.Hi[k] - Eps);

  private static List<(double[] From, double[] To)> Seat(
    Box all,
    IReadOnlyList<Box> body,
    int run,
    double length,
    IReadOnlyList<Leaf> walls
  ) {
    var prints = new List<(double[] From, double[] To)>();
    int closedEnds = 0;
    int[] axes = [run, .. Enumerable.Range(0, 3).Where(k => k != run)];
    foreach (int a in axes)
      for (int side = 0; side < 2; side++) {
        bool hi = side == 1;
        double plane = hi ? all.Hi[a] : all.Lo[a];
        List<Box> over =
        [
          .. walls.Select(l => l.Box).Where(w => Over(w, all, a, hi, plane)),
        ];
        if (over.Count == 0 && a != run && closedEnds < 2)
          continue;
        List<Box> face =
          walls.Count == 0
            ? [all]
            :
            [
              .. body.Where(l =>
                hi
                  ? l.Hi[a] >= plane - Corefit.Tol
                  : l.Lo[a] <= plane + Corefit.Tol
              ),
            ];
        List<double[]> holes = Openings(all, a, over, face);
        if (holes.Count == 0 && a == run)
          closedEnds++;
        int b = (a + 1) % 3,
          c = (a + 2) % 3;
        foreach (double[] h in holes) {
          double reach = over.Where(w =>
              w.Lo[b] <= h[1] + Eps
              && w.Hi[b] >= h[0] - Eps
              && w.Lo[c] <= h[3] + Eps
              && w.Hi[c] >= h[2] - Eps
            )
            .Select(w => hi ? w.Hi[a] - plane : plane - w.Lo[a])
            .DefaultIfEmpty(0)
            .Max();
          double[] from = new double[3],
            to = new double[3];
          from[b] = h[0];
          to[b] = h[1];
          from[c] = h[2];
          to[c] = h[3];
          from[a] = hi ? plane : plane - reach - length;
          to[a] = hi ? plane + reach + length : plane;
          prints.Add((from, to));
        }
      }
    return prints;
  }

  /// <summary>The rectangles that tile the cells of a grid whose <paramref name="label"/> is not negative, equal
  /// labels together: from each cell not yet taken, along the first index while the label holds, then along the
  /// second while it holds across the whole span. Each is (first index low, high, second index low, high), ends
  /// included.</summary>
  internal static List<(int I0, int I1, int J0, int J1)> Rectangles(
    int ni,
    int nj,
    Func<int, int, int> label
  ) {
    var rects = new List<(int, int, int, int)>();
    var seen = new bool[ni, nj];
    for (int i = 0; i < ni; i++)
      for (int j = 0; j < nj; j++) {
        int l = label(i, j);
        if (l < 0 || seen[i, j])
          continue;
        int i1 = i;
        while (i1 + 1 < ni && !seen[i1 + 1, j] && label(i1 + 1, j) == l)
          i1++;
        int j1 = j;
        while (
          j1 + 1 < nj
          && Enumerable
            .Range(i, i1 - i + 1)
            .All(p => !seen[p, j1 + 1] && label(p, j1 + 1) == l)
        )
          j1++;
        for (int p = i; p <= i1; p++)
          for (int q = j; q <= j1; q++)
            seen[p, q] = true;
        rects.Add((i, i1, j, j1));
      }
    return rects;
  }

  /// <summary>The rectangles of the plane of <paramref name="all"/> on <paramref name="a"/> that a box of
  /// <paramref name="face"/> covers and no box of <paramref name="over"/> stands over, each as lo and hi on the next
  /// axis after <paramref name="a"/> and then on the one after.</summary>
  private static List<double[]> Openings(
    Box all,
    int a,
    List<Box> over,
    List<Box> face
  ) {
    int b = (a + 1) % 3,
      c = (a + 2) % 3;
    double[] bs = Breaks(all, b, [.. over, .. face]),
      cs = Breaks(all, c, [.. over, .. face]);
    bool On(Box w, int i, int j) =>
      w.Lo[b] < bs[i + 1] - Eps
      && w.Hi[b] > bs[i] + Eps
      && w.Lo[c] < cs[j + 1] - Eps
      && w.Hi[c] > cs[j] + Eps;
    bool Open(int i, int j) =>
      face.Any(w => On(w, i, j)) && !over.Any(w => On(w, i, j));
    return
    [
      .. Rectangles(bs.Length - 1, cs.Length - 1, (i, j) => Open(i, j) ? 0 : -1)
        .Select(r => new[] { bs[r.I0], bs[r.I1 + 1], cs[r.J0], cs[r.J1 + 1] }),
    ];
  }

  private static double[] Breaks(Box all, int k, List<Box> over) {
    var cuts = new List<double> { all.Lo[k], all.Hi[k] };
    foreach (Box w in over)
      foreach (double v in new[] { w.Lo[k], w.Hi[k] })
        if (v > all.Lo[k] + Eps && v < all.Hi[k] - Eps)
          cuts.Add(v);
    cuts.Sort();
    var kept = new List<double>();
    foreach (double v in cuts)
      if (kept.Count == 0 || v - kept[^1] > Eps)
        kept.Add(v);
    return [.. kept];
  }

  private static (double Length, int Run) ReadPrint(
    string item,
    CoreHandoff handoff
  ) {
    Box all = Bounds(handoff.Elements.Select(l => l.Box));
    Vec3 size = all.Hi - all.Lo;
    int run = Enumerable.Range(0, 3).MaxBy(a => size[a]);
    double length = DefaultPrint;
    switch (handoff.Print) {
      case null:
        break;
      case JValue { Type: JTokenType.Integer or JTokenType.Float } v:
        length = (double)v;
        break;
      case JObject o:
        foreach (JProperty p in o.Properties())
          switch (p.Name) {
            case "length"
              when p.Value
                is JValue { Type: JTokenType.Integer or JTokenType.Float } n:
              length = (double)n;
              break;
            case "run" when (string?)p.Value is "x" or "y" or "z":
              run = "xyz".IndexOf((string)p.Value!, StringComparison.Ordinal);
              break;
            default:
              throw new CastGenException(
                $"{item}: core \"{handoff.Feature}\" print has no valid \"{p.Name}\""
              );
          }
        break;
      default:
        throw new CastGenException(
          $"{item}: core \"{handoff.Feature}\" print is a number or an object of length and run"
        );
    }
    if (!(length > 0))
      throw new CastGenException(
        $"{item}: core \"{handoff.Feature}\" print length {length} is not positive"
      );
    return (length, run);
  }

  internal static Box Bounds(IEnumerable<Box> boxes) {
    List<Box> list = [.. boxes];
    return new Box(
      new Vec3(
        list.Min(b => b.Lo.X),
        list.Min(b => b.Lo.Y),
        list.Min(b => b.Lo.Z)
      ),
      new Vec3(
        list.Max(b => b.Hi.X),
        list.Max(b => b.Hi.Y),
        list.Max(b => b.Hi.Z)
      )
    );
  }

  internal static Leaf Styled(
    string name,
    Element element,
    string key,
    string role
  ) {
    Element e = Select.Clone(element, true);
    e.Name = name;
    foreach (KeyValuePair<string, Face> kv in e.Faces)
      kv.Value.Texture = key;
    return new Leaf(name, name, name, e, "cast", role);
  }

  internal static Element Named(Leaf l) {
    Element e = Select.Clone(l.Element, false);
    e.Name = l.Name;
    return e;
  }

  internal static void Textures(
    GenContext ctx,
    Shape shape,
    IEnumerable<Leaf> leaves
  ) {
    foreach (
      string key in leaves
        .SelectMany(l => l.Element.Faces)
        .Select(kv => (kv.Value.Texture ?? "").TrimStart('#'))
        .Distinct()
        .Order(StringComparer.Ordinal)
    )
      shape.Textures.Add(new(key, ctx.Settings.EditablePath(key)));
  }
}
