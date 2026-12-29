using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Checks;

/// <summary>
/// Whether a core, its box and its seats in the sand fit. A core record (<c>core</c> slot, with the drawing and its
/// record the cast item was made from, and the cast leaves around the feature in <c>core.walls</c>): the body runs
/// the length of the cored feature along <c>core.run</c> with no gap, spans its section across, and a print lies at
/// each end of the run unless the walls meeting that end's plane (within 1/4) cover every part of the plane the feature's leaves reach; with no walls
/// every end wants one. A core box record (<c>corebox</c> slot, with the core in <c>Cores[0]</c>): each tray's pocket,
/// the space its walls and floor close in, fill or void, spans the core's longest side on x and its middle one on z;
/// the trays' pockets are alike across and together as deep as the core is thick; the core is parted at the middle of
/// its thinnest side, and over each cell of its plan cut at every leaf face the tray's void is as deep as the core
/// reaches from the parting plane, Tray1 below it and Tray2 above it with its plan mirrored on x; each tray's outer plan
/// is its pocket grown by a wall of 1; the boards of the up and down faces run along the pocket's long side. A filling
/// with <c>pour.cores</c>: each placed core's prints hold no sand and each print's end face lies within 1/32 of the
/// seat's sand. One line per fault, opening with the rule: <c>length</c>, <c>section</c>, <c>prints</c>,
/// <c>pocket</c>, <c>extent</c>, <c>grain</c> or <c>seat</c>; lengths agree within 0.001. The core and seat rules read
/// the world bounds of a turned leaf, the seat's sand overlap its 1/32 lattice cells; a core box's rules read a turned
/// leaf of the core by its world bounds, as the box is built, and the box's own leaves on the axes only.
/// </summary>
public sealed partial class Corefit : ICheck {
  internal const double Tol = 1e-3;
  internal const double Wall = 1;

  /// <summary>How far a wall may stand off a face's plane, in voxels, and still close that face.</summary>
  internal const double Meet = 0.25;
  internal const double SeatTol = 1.0 / 32;

  /// <inheritdoc />
  public string Id => "corefit";

  /// <inheritdoc />
  public Profile Profile => Profile.Structural;

  /// <inheritdoc />
  public CheckResult Run(CheckInput input) {
    if (input.Shape == null)
      return CheckResult.Of(Id, 0, false, []);
    PartRecord record =
      input.Record
      ?? throw new CheckUsageException(
        "corefit reads the part record, none given"
      );
    var lines = new List<string>();
    int counted = 0;
    bool read = false;
    if (record.Carried["core"] is JObject core) {
      read = true;
      counted += CoreRules(input, core, lines);
    }
    if (record.Carried["corebox"] is JObject box) {
      read = true;
      counted += CoreboxRules(input, box, lines);
    }
    if (Applies(record)) {
      read = true;
      counted += Seats(input, lines);
    }
    if (!read)
      throw new CheckUsageException(
        "corefit reads a core, a core box or a filling with cores; the record has none"
      );
    bool faults = lines.Count > 0;
    lines.Add($"corefit: {counted} rules read");
    return CheckResult.Of(Id, counted, faults, lines);
  }

  /// <summary>Whether <paramref name="record"/> holds a core, a core box or a pour that sets cores.</summary>
  internal static bool Reads(PartRecord? record) =>
    record != null
    && (
      record.Carried["core"] is JObject
      || record.Carried["corebox"] is JObject
      || Applies(record)
    );

  private static bool Applies(PartRecord record) {
    if (record.Carried["pour"] is not JObject || Pour.IsCope(record))
      return false;
    try {
      return Pour.Read(record).Cores.Count > 0;
    } catch (CheckUsageException) {
      return false;
    }
  }

  /// <summary>The prints globs, run axis and feature id of a <c>core</c> slot.</summary>
  internal static (IReadOnlyList<string> Prints, int Axis, string Feature) Slot(
    JObject core
  ) =>
    (
      [.. (core["prints"] as JArray ?? []).Select(t => (string?)t ?? "")],
      CoreParts.Axis((string?)core["run"]),
      (string?)core["feature"]
        ?? throw new CheckUsageException("corefit: core.feature is missing")
    );

  private static int CoreRules(
    CheckInput input,
    JObject slot,
    List<string> lines
  ) {
    (IReadOnlyList<string> prints, int a, string feature) = Slot(slot);
    Shape source =
      input.Source
      ?? throw new CheckUsageException(
        "corefit reads the drawing the cast item was made from, none given"
      );
    PartRecord sourceRecord =
      input.SourceRecord
      ?? throw new CheckUsageException(
        "corefit reads the cast item's record, none given"
      );
    if (!sourceRecord.Features.TryGetValue(feature, out Feature? f))
      throw new CheckUsageException(
        $"corefit: the cast item's record has no feature '{feature}'"
      );
    var sourceTree = new Tree(source);
    var sourceFrames = new Frames(source);
    List<Box> cored =
    [
      .. sourceTree
        .Leaves.Where(n => CoreParts.Matches(n, f.Elements))
        .Select(n => WorldBox.Of(sourceFrames.Mat(n), n.Size)),
    ];
    if (cored.Count == 0)
      throw new CheckUsageException(
        $"corefit: feature '{feature}' names no element of the drawing"
      );
    CoreParts parts = CoreParts.Of(input.Shape!, prints, null);
    if (parts.Body.Count == 0)
      throw new CheckUsageException("corefit: the core has only prints");
    string name = "xyz"[a].ToString();
    double lo = CoreParts.Lo(parts.Body, a),
      hi = CoreParts.Hi(parts.Body, a);
    double flo = CoreParts.Lo(cored, a),
      fhi = CoreParts.Hi(cored, a);
    if (Math.Abs(lo - flo) > Tol || Math.Abs(hi - fhi) > Tol)
      lines.Add(
        $"length: the body runs {name} {Fmt.G(lo)} to {Fmt.G(hi)}, the feature {Fmt.G(flo)} to {Fmt.G(fhi)}"
      );
    double reach = double.NegativeInfinity;
    foreach (Box b in parts.Body.OrderBy(b => b.Lo[a])) {
      if (b.Lo[a] > reach + Tol && !double.IsNegativeInfinity(reach))
        lines.Add(
          $"length: a gap in the body on {name} from {Fmt.G(reach)} to {Fmt.G(b.Lo[a])}"
        );
      reach = Math.Max(reach, b.Hi[a]);
    }
    foreach (int s in Enumerable.Range(0, 3).Where(i => i != a)) {
      double slo = CoreParts.Lo(parts.Body, s),
        shi = CoreParts.Hi(parts.Body, s);
      double fslo = CoreParts.Lo(cored, s),
        fshi = CoreParts.Hi(cored, s);
      if (Math.Abs(slo - fslo) > Tol || Math.Abs(shi - fshi) > Tol)
        lines.Add(
          $"section: the body spans {"xyz"[s]} {Fmt.G(slo)} to {Fmt.G(shi)}, the feature {Fmt.G(fslo)} to {Fmt.G(fshi)}"
        );
    }
    List<Box> walls = [];
    if (input.Walls is Shape drawn) {
      var wallTree = new Tree(drawn);
      var wallFrames = new Frames(drawn);
      walls =
      [
        .. wallTree.Leaves.Select(n => WorldBox.Of(wallFrames.Mat(n), n.Size)),
      ];
    }
    Box featureBox = Bounds(cored);
    if (
      !Closes(walls, cored, featureBox, a, false)
      && !parts.Prints.Any(p => Math.Abs(p.Box.Hi[a] - lo) <= Tol)
    )
      lines.Add($"prints: no print at the low end of {name}");
    if (
      !Closes(walls, cored, featureBox, a, true)
      && !parts.Prints.Any(p => Math.Abs(p.Box.Lo[a] - hi) <= Tol)
    )
      lines.Add($"prints: no print at the high end of {name}");
    if (parts.Prints.Count == 0)
      lines.Add("prints: the core has no print");
    return 5;
  }

  /// <summary>Whether the walls meeting the plane of the feature's low or high end on axis <paramref name="a"/>
  /// cover every part of that plane a leaf of <paramref name="cored"/> reaches.</summary>
  private static bool Closes(
    IReadOnlyList<Box> walls,
    IReadOnlyList<Box> cored,
    Box feature,
    int a,
    bool hi
  ) {
    double plane = hi ? feature.Hi[a] : feature.Lo[a];
    List<Box> meeting =
    [
      .. walls.Where(w =>
        hi
          ? w.Hi[a] > plane + Tol && w.Lo[a] <= plane + Meet + Tol
          : w.Lo[a] < plane - Tol && w.Hi[a] >= plane - Meet - Tol
      ),
    ];
    List<Box> ends =
    [
      .. cored.Where(l => hi ? l.Hi[a] >= plane - Tol : l.Lo[a] <= plane + Tol),
    ];
    int b = (a + 1) % 3,
      c = (a + 2) % 3;
    double[] bs = Cuts(feature, b, [.. meeting, .. ends]),
      cs = Cuts(feature, c, [.. meeting, .. ends]);
    for (int i = 0; i + 1 < bs.Length; i++)
      for (int j = 0; j + 1 < cs.Length; j++) {
        double mb = (bs[i] + bs[i + 1]) / 2,
          mc = (cs[j] + cs[j + 1]) / 2;
        if (
          ends.Any(l =>
            l.Lo[b] <= mb && mb <= l.Hi[b] && l.Lo[c] <= mc && mc <= l.Hi[c]
          )
          && !meeting.Any(w =>
            w.Lo[b] <= mb && mb <= w.Hi[b] && w.Lo[c] <= mc && mc <= w.Hi[c]
          )
        )
          return false;
      }
    return true;
  }

  private static double[] Cuts(Box face, int k, IEnumerable<Box> boxes) =>
    [
      .. boxes
        .SelectMany(w => new[] { w.Lo[k], w.Hi[k] })
        .Where(v => v > face.Lo[k] + Tol && v < face.Hi[k] - Tol)
        .Append(face.Lo[k])
        .Append(face.Hi[k])
        .Order(),
    ];

  private static int Seats(CheckInput input, List<string> lines) {
    Pouring p = Pouring.Of(input, "corefit");
    IReadOnlyList<Shape> cores =
      input.Cores
      ?? throw new CheckUsageException("corefit reads the cores, none given");
    IReadOnlyList<PartRecord> records =
      input.CoreRecords
      ?? throw new CheckUsageException(
        "corefit reads the cores' records, none given"
      );
    if (cores.Count != p.Pour.Cores.Count || records.Count != cores.Count)
      throw new CheckUsageException(
        $"corefit: the pour sets {p.Pour.Cores.Count} cores, {cores.Count} given with {records.Count} records"
      );
    int counted = 0;
    for (int i = 0; i < cores.Count; i++) {
      JObject slot =
        records[i].Carried["core"] as JObject
        ?? throw new CheckUsageException(
          $"corefit: core {p.Pour.Cores[i].Item} has no core slot"
        );
      (IReadOnlyList<string> prints, _, _) = Slot(slot);
      Mat4d at = p.Pour.Cores[i].At;
      CoreParts parts = CoreParts.Of(cores[i], prints, at);
      foreach (
        (string name, Box print, IReadOnlyList<Box> solid) in parts.Prints
      ) {
        int axis = Outward(parts.Body, print);
        double centre =
          (CoreParts.Lo(parts.Body, axis) + CoreParts.Hi(parts.Body, axis)) / 2;
        string who = $"{p.Pour.Cores[i].Item} {name}";
        counted += 2;
        if (p.Sand.Any(s => solid.Any(c => Overlaps(s, c, -1))))
          lines.Add($"seat: {who} holds sand");
        bool low = (print.Lo[axis] + print.Hi[axis]) / 2 < centre;
        double plane = low ? print.Lo[axis] : print.Hi[axis];
        if (
          !p.Sand.Any(s =>
            Math.Abs((low ? s.Hi[axis] : s.Lo[axis]) - plane) <= SeatTol
            && solid.Any(c => Overlaps(s, c, axis))
          )
        )
          lines.Add(
            $"seat: {who} has no sand within {Fmt.G(SeatTol)} of its end at {"xyz"[axis]} {Fmt.G(plane)}"
          );
      }
    }
    return counted;
  }

  /// <summary>The axis on which <paramref name="print"/> leaves the body: the one where it starts at the body's
  /// bound and lies outside it; the axis of the longest extent past the body when none does.</summary>
  private static int Outward(IReadOnlyList<Box> body, Box print) {
    for (int k = 0; k < 3; k++)
      if (
        Math.Abs(print.Lo[k] - CoreParts.Hi(body, k)) <= Tol
        || Math.Abs(print.Hi[k] - CoreParts.Lo(body, k)) <= Tol
      )
        return k;
    return Enumerable
      .Range(0, 3)
      .MaxBy(k =>
        Math.Max(
          print.Hi[k] - CoreParts.Hi(body, k),
          CoreParts.Lo(body, k) - print.Lo[k]
        )
      );
  }

  /// <summary>Whether the boxes overlap with positive extent on every axis but <paramref name="except"/> (-1 for none).</summary>
  private static bool Overlaps(Box a, Box b, int except) =>
    Enumerable
      .Range(0, 3)
      .Where(k => k != except)
      .All(k => Math.Min(a.Hi[k], b.Hi[k]) - Math.Max(a.Lo[k], b.Lo[k]) > 1e-6);
}
