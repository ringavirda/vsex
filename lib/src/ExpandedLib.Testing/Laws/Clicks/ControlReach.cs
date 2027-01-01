using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

/// <summary>Every control box and door leaf box of a block can be clicked by a player: in each control state, from some
/// standing place round the block, a look at a point of the box meets that control before any other control or the body.
/// The look walks the cells along its ray as the game's selection walk does: in each cell only the boxes that cell
/// carries are tried, a reach box in the cell it reaches into, and the walk stops at the first cell with a hit.</summary>
/// <remarks>A standing place is the middle of a cell column, its feet on a whole level from the block's lowest cell to
/// the top of its highest, where a standing player meets no box of the block. The eye is at the standing or the
/// sneaking height and reaches the game's picking range. A point counts only when the looks
/// <see cref="Spread"/> beside it, to both sides, above and below, meet the control too. A box a shut door covers is
/// reached when it is with that door open. A control of kind <c>part</c> is hit as the body: one of its boxes in one
/// state is enough.</remarks>
internal static class ControlReach {
  private const double EyeHeight = 1.7;
  private const double SneakingShare = 0.8;
  private const double PlayerHalfWidth = 0.3;
  private const double PlayerHeight = 1.85;

  /// <summary>How far, in blocks, an aim may be off the point and still meet the control.</summary>
  private const double Spread = 0.02;

  /// <summary>Points cast at along each side of a face.</summary>
  private const int Points = 4;

  private const int BlockersNamed = 4;
  private const double Tolerance = 1e-5;

  /// <summary>One selection box of a composed block, in the principal's frame, and the cell the look walk
  /// meets it in.</summary>
  internal sealed record Placed(
    string Cell,
    string? Id,
    Cuboidf Box,
    Vec3i Walk
  );

  // How much farther than the picking range, and wider than its box, a box is still asked about.
  private const double Slack = 0.001;

  // A box as one eye sees it: the direction to its middle and the half angle of the cone round its bounding
  // sphere. Cos is -1 when the eye is inside the sphere.
  internal readonly record struct Sight(
    double X,
    double Y,
    double Z,
    double Cos,
    double Sin
  ) {
    internal static Sight Of(Vec3d eye, Cuboidf box, double wider) {
      double x = (box.X1 + box.X2) / 2 - eye.X,
        y = (box.Y1 + box.Y2) / 2 - eye.Y,
        z = (box.Z1 + box.Z2) / 2 - eye.Z;
      double w = box.X2 - box.X1,
        h = box.Y2 - box.Y1,
        l = box.Z2 - box.Z1;
      double radius = Math.Sqrt(w * w + h * h + l * l) / 2 + wider;
      double far = Math.Sqrt(x * x + y * y + z * z);
      if (far <= radius)
        return new Sight(0, 0, 0, -1, 0);
      double sin = radius / far;
      return new Sight(
        x / far,
        y / far,
        z / far,
        Math.Sqrt(1 - sin * sin),
        sin
      );
    }

    internal bool Overlaps(in Sight other) =>
      Cos < 0
      || other.Cos < 0
      || X * other.X + Y * other.Y + Z * other.Z
        >= Cos * other.Cos - Sin * other.Sin - 1e-9;
  }

  /// <summary>The boxes of one composed state and the eyes that look at them. Several threads may look into one
  /// scene at once.</summary>
  internal sealed class Scene(List<Placed> boxes, List<Vec3d> eyes) {
    private readonly (int Box, Sight Sight)[]?[] _near = new (int, Sight)[]?[
      eyes.Count
    ];

    internal List<Placed> Boxes { get; } = boxes;
    internal List<Vec3d> Eyes { get; } = eyes;

    // The boxes a look from the eye can hit, in the order of Boxes.
    internal void Ahead(int eye, in Sight target, List<Placed> into) {
      into.Clear();
      foreach ((int box, Sight sight) in _near[eye] ??= Near(Eyes[eye]))
        if (target.Overlaps(sight))
          into.Add(Boxes[box]);
    }

    private (int, Sight)[] Near(Vec3d eye) {
      var near = new List<(int, Sight)>();
      for (int i = 0; i < Boxes.Count; i++) {
        Cuboidf box = Boxes[i].Box;
        Vec3i w = Boxes[i].Walk;
        if (
          InRange(eye, box.X1, box.Y1, box.Z1, box.X2, box.Y2, box.Z2)
          && InRange(eye, w.X, w.Y, w.Z, w.X + 1, w.Y + 1, w.Z + 1)
        )
          near.Add((i, Sight.Of(eye, box, Slack)));
      }
      return [.. near];
    }
  }

  private static bool InRange(
    Vec3d eye,
    double x1,
    double y1,
    double z1,
    double x2,
    double y2,
    double z2
  ) {
    double x = Math.Max(0, Math.Max(x1 - eye.X, eye.X - x2)),
      y = Math.Max(0, Math.Max(y1 - eye.Y, eye.Y - y2)),
      z = Math.Max(0, Math.Max(z1 - eye.Z, eye.Z - z2));
    double range = GlobalConstants.DefaultPickingRange + Slack;
    return x * x + y * y + z * z <= range * range;
  }

  /// <summary>Composes every cell of <paramref name="block"/> in north orientation, at its offset from the
  /// principal, in the states <c>placed</c> (controls with a stage above 0 hidden, the structure unbuilt),
  /// <c>all open</c> and each door open alone (every control composed, staged ones included), and tests every id-carrying box that is not a moving control's. For each stage of a
  /// refit from which a box stands the finished base build is composed with that refit built so far, the block's other
  /// refits left off, shut, all open and each door open alone, and every box is asked for anew.</summary>
  /// <returns>One finding per unreachable box and state, and one per part no look meets in any state, naming the cell,
  /// the state, the control id and the boxes most looks at it meet first, at most <see cref="BlockersNamed"/>.</returns>
  /// <param name="absent">The parts a player sets by hand after the block is placed and the finishes of one place, each
  /// reached with the others hidden.</param>
  /// <param name="neighbours">Blocks standing round the structure in every state: each cell's offset from the principal
  /// and its boxes, in that cell's 0..1 space. Null for none.</param>
  internal static IEnumerable<string> Findings(
    Block block,
    HashSet<string> absent,
    IReadOnlyList<(Vec3i At, Cuboidf[] Boxes)>? neighbours = null
  ) {
    IReadOnlyList<BlockControl> table = BlockControls.Of(block);
    HashSet<string> hidden =
    [
      .. table.Where(c => c.Stage > 0).Select(c => c.Id),
    ];
    HashSet<string> moving =
    [
      .. table.Where(c => MovingBoxes.Carries(block, c.Id)).Select(c => c.Id),
    ];
    List<(string Label, Vec3i At, CellBoxes? Boxes, Cuboidf[]? Body)> cells =
      Cells(block);
    cells.AddRange(
      (neighbours ?? []).Select(n =>
        (
          $"neighbour ({n.At.X}, {n.At.Y}, {n.At.Z})",
          n.At,
          (CellBoxes?)null,
          (Cuboidf[]?)n.Boxes
        )
      )
    );
    string[] doors =
    [
      .. cells
        .SelectMany(c => c.Boxes?.Doors ?? [])
        .Select(d => d.Control)
        .Distinct(),
    ];

    var opens = new List<(string Name, System.Func<string, ControlState> Of)>
    {
      ("all open", id => ControlState.Open),
    };
    foreach (string door in doors)
      opens.Add(
        (
          $"{door} open",
          id => id == door ? ControlState.Open : ControlState.Shown
        )
      );

    HashSet<string> parts =
    [
      .. table.Where(c => c.Kind == BlockControls.PartKind).Select(c => c.Id),
    ];
    foreach (
      string line in Judged(
        cells,
        [
          (
            "placed",
            id => hidden.Contains(id) ? ControlState.Hidden : ControlState.Shown
          ),
          .. opens,
        ],
        "any state"
      )
    )
      yield return line;

    foreach (
      int point in cells
        .SelectMany(c => c.Boxes?.Starts() ?? [])
        .Where(StagePoint.IsRefit)
        .Distinct()
        .Order()
    ) {
      int refit = StagePoint.RefitOf(point),
        stage = point & byte.MaxValue;
      int key = StagePoint.With(byte.MaxValue, refit, stage);
      string with = $"with refit {refit} at stage {stage}";
      List<(string Label, Vec3i At, CellBoxes? Boxes, Cuboidf[]? Body)> built =
      [
        .. cells.Select(c => (c.Label, c.At, c.Boxes?.At(key), c.Body)),
      ];
      foreach (
        string line in Judged(
          built,
          [
            ($"shut {with}", id => ControlState.Shown),
            .. opens.Select(o => ($"{o.Name} {with}", o.Of)),
          ],
          $"any state {with}"
        )
      )
        yield return line;
    }

    IEnumerable<string> Judged(
      List<(string Label, Vec3i At, CellBoxes? Boxes, Cuboidf[]? Body)> cells,
      List<(string Name, System.Func<string, ControlState> Of)> states,
      string any
    ) {
      var opened = new Dictionary<(string, string), Scene>();
      var met = new HashSet<string>();
      var unmet = new Dictionary<string, (Placed Box, List<Placed> Blockers)>();

      foreach ((string state, System.Func<string, ControlState> of) in states) {
        Scene scene = SceneOf(cells, of);
        List<Placed> asked = scene.Boxes.FindAll(b =>
          b.Id != null && !moving.Contains(b.Id) && !met.Contains(b.Id)
        );
        var answers = new (bool Reached, List<Placed> Blockers)[asked.Count];
        Parallel.For(
          0,
          asked.Count,
          i =>
            answers[i] = (
              Reached(scene, asked[i], out List<Placed> found),
              found
            )
        );
        for (int i = 0; i < asked.Count; i++) {
          Placed target = asked[i];
          // A part met by an earlier box of this state is not judged again.
          if (met.Contains(target.Id!))
            continue;
          (bool reached, List<Placed> blockers) = answers[i];
          if (parts.Contains(target.Id!)) {
            if (reached)
              met.Add(target.Id!);
            else
              unmet.TryAdd(target.Id!, (target, blockers));
          } else if (!reached && !BehindADoor(state, of, target))
            yield return Unreached(block, target, $"state {state}", blockers);
        }
      }
      foreach ((string id, (Placed box, List<Placed> blockers)) in unmet)
        if (!met.Contains(id) && !(absent.Contains(id) && ReachedAlone(id)))
          yield return Unreached(block, box, any, blockers);

      bool ReachedAlone(string id) {
        Scene scene = SceneOf(
          cells,
          other =>
            other != id && absent.Contains(other)
              ? ControlState.Hidden
              : ControlState.Shown
        );
        return scene.Boxes.Any(b => b.Id == id && Reached(scene, b, out _));
      }

      // Whether opening one more door that is shut in the state brings the box within reach.
      bool BehindADoor(
        string state,
        System.Func<string, ControlState> of,
        Placed target
      ) {
        foreach (string door in doors) {
          if (door == target.Id || of(door) != ControlState.Shown)
            continue;
          if (!opened.TryGetValue((state, door), out Scene? scene))
            opened[(state, door)] = scene = SceneOf(
              cells,
              id => id == door ? ControlState.Open : of(id)
            );
          if (
            scene.Boxes.Find(b =>
              b.Id == target.Id
              && b.Cell == target.Cell
              && b.Box.Equals(target.Box)
            )
              is { } bared
            && Reached(scene, bared, out _)
          )
            return true;
        }
        return false;
      }
    }
  }

  private static string Unreached(
    Block block,
    Placed target,
    string state,
    List<Placed> blockers
  ) =>
    $"{block.Code} control {target.Id} in {target.Cell} {Describe(target.Box)} cannot be reached in {state}: a player's aim meets "
    + (
      blockers.Count == 0
        ? "nothing"
        : string.Join(
          ", ",
          blockers.Select(b =>
            $"{b.Id ?? "body"} in {b.Cell} {Describe(b.Box)}"
          )
        )
    );

  private static List<(
    string Label,
    Vec3i At,
    CellBoxes? Boxes,
    Cuboidf[]? Body
  )> Cells(Block block) {
    var cells = new List<(string, Vec3i, CellBoxes?, Cuboidf[]?)>();
    CellBoxes? principal = ControlBoxes.PrincipalRow(block);
    cells.Add(
      (
        "principal",
        new Vec3i(0, 0, 0),
        principal,
        principal == null ? block.SelectionBoxes : null
      )
    );
    if (block is IFillerHost host)
      foreach (
        FillerOffset cell in StructureFillers.ReadOffsets(host.FillerOffsets)
      )
        cells.Add(
          (
            $"({cell.Offset.X}, {cell.Offset.Y}, {cell.Offset.Z})",
            cell.Offset,
            cell.Boxes,
            cell.CollisionBoxes
          )
        );
    return cells;
  }

  private static List<Placed> Compose(
    List<(string Label, Vec3i At, CellBoxes? Boxes, Cuboidf[]? Body)> cells,
    System.Func<string, ControlState> state
  ) {
    var all = new List<Placed>();
    foreach (
      (string label, Vec3i at, CellBoxes? boxes, Cuboidf[]? body) in cells
    ) {
      Cuboidf[] selection =
        boxes != null
          ? ControlBoxes.Compose(boxes.Turned(0), state).Selection
          : ControlBoxes.BodyBox(body ?? [new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f)]);
      foreach (Cuboidf box in selection) {
        var reach = (box as ReachBox)?.Reach;
        all.Add(
          new Placed(
            label,
            (box as CuboidfWithId)?.Id,
            box.Clone().Translate(at.X, at.Y, at.Z),
            reach == null
              ? at
              : new Vec3i(at.X + reach.X, at.Y + reach.Y, at.Z + reach.Z)
          )
        );
      }
    }
    return all;
  }

  private static Scene SceneOf(
    List<(string Label, Vec3i At, CellBoxes? Boxes, Cuboidf[]? Body)> cells,
    System.Func<string, ControlState> state
  ) {
    List<Placed> boxes = Compose(cells, state);
    return new Scene(boxes, Eyes(cells, boxes));
  }

  private static List<Vec3d> Eyes(
    List<(string Label, Vec3i At, CellBoxes? Boxes, Cuboidf[]? Body)> cells,
    List<Placed> boxes
  ) {
    int range = (int)Math.Ceiling(GlobalConstants.DefaultPickingRange);
    var eyes = new List<Vec3d>();
    int top = cells.Max(c => c.At.Y) + 1;
    for (int y = cells.Min(c => c.At.Y); y <= top; y++)
      for (
        int x = cells.Min(c => c.At.X) - range;
        x <= cells.Max(c => c.At.X) + range;
        x++
      )
        for (
          int z = cells.Min(c => c.At.Z) - range;
          z <= cells.Max(c => c.At.Z) + range;
          z++
        )
          foreach (double share in new[] { 1.0, SneakingShare })
            if (!Standing(boxes, x + 0.5, y, z + 0.5, PlayerHeight * share))
              eyes.Add(new Vec3d(x + 0.5, y + EyeHeight * share, z + 0.5));
    return eyes;
  }

  // Whether a player with the feet at the point would stand in a box.
  private static bool Standing(
    List<Placed> boxes,
    double x,
    double y,
    double z,
    double height
  ) =>
    boxes.Any(b =>
      b.Box.X1 < x + PlayerHalfWidth
      && b.Box.X2 > x - PlayerHalfWidth
      && b.Box.Z1 < z + PlayerHalfWidth
      && b.Box.Z2 > z - PlayerHalfWidth
      && b.Box.Y1 < y + height
      && b.Box.Y2 > y
    );

  /// <summary>Whether a look of one of the scene's eyes meets <paramref name="target"/>.</summary>
  /// <param name="scene">The composed state.</param>
  /// <param name="target">A box with an id.</param>
  /// <param name="blockers">Empty when reached; else the boxes most looks at it meet first, at most
  /// <see cref="BlockersNamed"/>.</param>
  internal static bool Reached(
    Scene scene,
    Placed target,
    out List<Placed> blockers
  ) {
    var met = new Dictionary<Placed, int>(ReferenceEqualityComparer.Instance);
    List<(Vec3d At, int Axis, int Sign)> points = Surface(target.Box);
    Cuboidf t = target.Box;
    var middle = new Vec3d(
      (t.X1 + t.X2) / 2,
      (t.Y1 + t.Y2) / 2,
      (t.Z1 + t.Z2) / 2
    );
    var ahead = new List<Placed>(scene.Boxes.Count);
    Vec3d look = new(),
      aim = new(),
      side = new(),
      up = new();
    foreach (
      int index in Enumerable
        .Range(0, scene.Eyes.Count)
        .Where(i => InRange(scene.Eyes[i], t.X1, t.Y1, t.Z1, t.X2, t.Y2, t.Z2))
        .OrderBy(i => scene.Eyes[i].SquareDistanceTo(middle))
    ) {
      Vec3d eye = scene.Eyes[index];
      bool sorted = false;
      // The points come face by face, and an eye sees all of a face or none of it.
      for (int face = 0; face < points.Count; face += Points * Points) {
        (Vec3d corner, int axis, int sign) = points[face];
        if ((eye[axis] - corner[axis]) * sign <= 0)
          continue;
        if (!sorted) {
          scene.Ahead(index, Sight.Of(eye, t, Spread + Slack), ahead);
          sorted = true;
        }
        for (int point = face; point < face + Points * Points; point++) {
          Vec3d at = points[point].At;
          look.Set(at.X - eye.X, at.Y - eye.Y, at.Z - eye.Z);
          if (look.Length() > GlobalConstants.DefaultPickingRange)
            continue;
          look.Normalize();
          Placed? first = FirstHit(ahead, eye, look);
          if (first != null && first.Id != target.Id)
            met[first] = met.GetValueOrDefault(first) + 1;
          else if (first != null && MetBeside(at)) {
            blockers = [];
            return true;
          }
        }
      }

      // Whether the looks beside the one at the point meet the control too.
      bool MetBeside(Vec3d at) {
        if (Math.Abs(look.Y) > 0.99)
          side.Set(1, 0, 0);
        else
          side.Set(look.Z, 0, -look.X).Normalize();
        up.Set(
            side.Y * look.Z - side.Z * look.Y,
            side.Z * look.X - side.X * look.Z,
            side.X * look.Y - side.Y * look.X
          )
          .Normalize();
        return Meets(at, side, Spread)
          && Meets(at, side, -Spread)
          && Meets(at, up, Spread)
          && Meets(at, up, -Spread);
      }

      bool Meets(Vec3d at, Vec3d way, double by) {
        aim.Set(
            at.X + way.X * by - eye.X,
            at.Y + way.Y * by - eye.Y,
            at.Z + way.Z * by - eye.Z
          )
          .Normalize();
        return FirstHit(ahead, eye, aim)?.Id == target.Id;
      }
    }
    blockers =
    [
      .. met.OrderByDescending(m => m.Value)
        .Take(BlockersNamed)
        .Select(m => m.Key),
    ];
    return false;
  }

  private static List<(Vec3d At, int Axis, int Sign)> Surface(Cuboidf box) {
    double[] low = [box.X1, box.Y1, box.Z1];
    double[] high = [box.X2, box.Y2, box.Z2];
    var points = new List<(Vec3d, int, int)>();
    for (int axis = 0; axis < 3; axis++)
      foreach (int sign in new[] { 1, -1 })
        for (int i = 0; i < Points; i++)
          for (int j = 0; j < Points; j++) {
            int u = (axis + 1) % 3,
              v = (axis + 2) % 3;
            double[] at = new double[3];
            at[axis] = sign > 0 ? high[axis] : low[axis];
            at[u] = low[u] + (high[u] - low[u]) * (i + 0.5) / Points;
            at[v] = low[v] + (high[v] - low[v]) * (j + 0.5) / Points;
            points.Add((new Vec3d(at[0], at[1], at[2]), axis, sign));
          }
    return points;
  }

  private static Placed? FirstHit(List<Placed> boxes, Vec3d eye, Vec3d look) {
    Placed? best = null;
    double bestCell = 0,
      bestAt = 0;
    foreach (Placed other in boxes) {
      Vec3i w = other.Walk;
      double? cell = Entry(eye, look, w.X, w.Y, w.Z, w.X + 1, w.Y + 1, w.Z + 1);
      if (
        cell is not { } entered
        || entered > GlobalConstants.DefaultPickingRange
        || (best != null && entered >= bestCell + Tolerance)
      )
        continue;
      Cuboidf b = other.Box;
      double? at = Entry(eye, look, b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2);
      if (
        at is not { } hit
        || hit < 0
        || hit > GlobalConstants.DefaultPickingRange
      )
        continue;
      if (
        best == null
        || entered < bestCell - Tolerance
        || (entered < bestCell + Tolerance && hit < bestAt)
      ) {
        best = other;
        bestCell = entered;
        bestAt = hit;
      }
    }
    return best;
  }

  // The distance at which the ray enters the box, below 0 when the eye is inside it, null when the ray misses it
  // or it lies behind.
  private static double? Entry(
    Vec3d eye,
    Vec3d look,
    double x1,
    double y1,
    double z1,
    double x2,
    double y2,
    double z2
  ) {
    double near = double.NegativeInfinity,
      far = double.PositiveInfinity;
    if (
      !Slab(eye.X, look.X, x1, x2, ref near, ref far)
      || !Slab(eye.Y, look.Y, y1, y2, ref near, ref far)
      || !Slab(eye.Z, look.Z, z1, z2, ref near, ref far)
      || far < 0
    )
      return null;
    return near;
  }

  private static bool Slab(
    double eye,
    double look,
    double low,
    double high,
    ref double near,
    ref double far
  ) {
    if (Math.Abs(look) < Tolerance)
      return eye > low && eye < high;
    double a = (low - eye) / look,
      b = (high - eye) / look;
    near = Math.Max(near, Math.Min(a, b));
    far = Math.Min(far, Math.Max(a, b));
    return near <= far;
  }

  private static string Describe(Cuboidf b) =>
    FormattableString.Invariant(
      $"[{b.X1:0.###}, {b.Y1:0.###}, {b.Z1:0.###} - {b.X2:0.###}, {b.Y2:0.###}, {b.Z2:0.###}]"
    );
}
