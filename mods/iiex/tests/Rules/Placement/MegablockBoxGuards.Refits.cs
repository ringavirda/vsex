using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

public partial class MegablockBoxGuards {
  // Voxels a box's face may stand off the drawing under it.
  private const int StandOff = 4;

  // Voxels a drawn part measures on its second longest axis before a hand would look for its box.
  private const int HandSize = 4;

  // Square voxels of a face over nothing, or voxels of a part without a box, that make a finding.
  private const int LeastFound = 16;

  // The hood's slope is boxed in coarse steps.
  private static int Allowed(string? machine, string stage, float[] box) =>
    machine == "iiex.BlockHollowFire"
    && stage is "iiex:flue/hood" or "iiex:flue/irons"
    && box[1] == 38
    && box[4] == 44
    && ((int)Math.Floor(box[0] / 16), (int)Math.Floor(box[2] / 16))
      is (-1 or 1, 0 or 1)
      ? box[2] < 16
        ? 102
        : 78
      : LeastFound - 1;

  /// <summary>A machine at one stage: its composed boxes and the voxels its drawing passes through, both in the
  /// plan's north frame and in voxels.</summary>
  private sealed record Frame(
    string Name,
    List<(string Of, float[] Box)> Selection,
    List<(string Of, float[] Box)> Collision,
    HashSet<(int X, int Y, int Z)> Drawn
  );

  private static JObject? Construction(JObject def) =>
    (JObject?)
      (def["entityBehaviors"] as JArray)
        ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable")
        ?["properties"];

  /// <summary>The boxes the cells of <paramref name="attributes"/> give at a built stage with every leaf shut.</summary>
  /// <param name="key">The built stages as <see cref="StagePoint"/> packs them.</param>
  private static (
    List<(string, float[])> Selection,
    List<(string, float[])> Collision
  ) Composed(JObject attributes, int key) {
    var selection = new List<(string, float[])>();
    var collision = new List<(string, float[])>();
    void Add(Vec3i at, CellBoxes boxes) {
      (Cuboidf[] solid, Cuboidf[] aimed) = ControlBoxes.Compose(
        boxes.Turned(0),
        _ => ControlState.Shown,
        key
      );
      foreach (
        (Cuboidf[] from, List<(string, float[])> to) in new[]
        {
          (aimed, selection),
          (solid, collision),
        }
      )
        foreach (Cuboidf b in from)
          to.Add(
            (
              $"{(b as CuboidfWithId)?.Id ?? "body"} in ({at.X}, {at.Y}, {at.Z})",
              [
                16 * (at.X + b.X1),
              16 * (at.Y + b.Y1),
              16 * (at.Z + b.Z1),
              16 * (at.X + b.X2),
              16 * (at.Y + b.Y2),
              16 * (at.Z + b.Z2),
              ]
            )
          );
    }
    if (
      attributes["principalCell"] is JObject principal
      && CellBoxes.Read(new JsonObject(principal)) is { } own
    )
      Add(new Vec3i(0, 0, 0), own);
    foreach (
      FillerOffset cell in StructureFillers.ReadOffsets(
        new JsonObject(attributes["fillerOffsets"])
      )
    )
      Add(cell.Offset, cell.Boxes ?? new CellBoxes(cell.CollisionBoxes));
    return (selection, collision);
  }

  private static bool Under(string path, JToken name) {
    string top = ((string)name!).Replace("/*", "");
    return path == top || path.StartsWith(top + "/", StringComparison.Ordinal);
  }

  /// <summary>The finished machine, then each refit it declares built alone, one frame a stage.</summary>
  /// <param name="def">The resolved blocktype.</param>
  /// <param name="elements">The shape's elements with their surfaces sampled at half a voxel.</param>
  /// <returns>One list a refit, the bare machine first in each; the bare machine alone when it has none.</returns>
  private static List<List<Frame>> Frames(
    JObject def,
    IReadOnlyList<ShapeExtents.DrawnElement> elements,
    int turn = 0,
    int[]? anchor = null
  ) {
    var attributes = (JObject)def["attributes"]!;
    JObject build = Construction(def) ?? new JObject();
    JToken[] stages = [.. build["stages"] ?? new JArray()];
    JToken[] refits = [.. build["refits"] ?? new JArray()];

    Frame At(string name, int key, IEnumerable<JToken> paid) {
      var names = new HashSet<string>();
      foreach (JToken stage in paid) {
        foreach (ShapeExtents.DrawnElement e in elements) {
          if (
            (stage["removeElements"] ?? new JArray()).Any(n => Under(e.Path, n))
          )
            names.Remove(e.Path);
          if ((stage["addElements"] ?? new JArray()).Any(n => Under(e.Path, n)))
            names.Add(e.Path);
        }
      }
      var drawn = new HashSet<(int, int, int)>();
      foreach (
        ShapeExtents.DrawnElement e in elements.Where(e =>
          names.Contains(e.Path) && Extent(e.Points)[1] > 0
        )
      )
        foreach (float[] point in e.Points) {
          float[] at = InPlan(point, e.Middle, turn, anchor ?? [0, 0, 0]);
          drawn.Add(Voxel(at));
        }
      (var selection, var collision) = Composed(attributes, key);
      return new Frame(name, selection, collision, drawn);
    }

    int whole = Math.Max(0, stages.Length - 1);
    Frame bare = At("bare", whole, stages);
    if (refits.Length == 0)
      return
      [
        [bare],
      ];
    return
    [
      .. refits.Select(
        (refit, r) =>
        {
          JToken[] its = [.. refit["stages"]!];
          return Enumerable
            .Range(1, its.Length)
            .Select(n =>
              At(
                $"{refit["name"]}/{its[n - 1]["name"]}",
                StagePoint.With(whole, r, n),
                stages.Concat(its.Take(n))
              )
            )
            .Prepend(bare)
            .ToList();
        }
      ),
    ];
  }

  private static (int X, int Y, int Z) Voxel(float[] at) =>
    ((int)Math.Floor(at[0]), (int)Math.Floor(at[1]), (int)Math.Floor(at[2]));

  // The three sizes of the points' bounds, longest first.
  private static float[] Extent(IReadOnlyCollection<float[]> points) =>
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i => points.Max(p => p[i]) - points.Min(p => p[i]))
        .OrderDescending(),
    ];

  private static bool Holds(float[] box, float[] at, float wider) =>
    Enumerable
      .Range(0, 3)
      .All(i => at[i] >= box[i] - wider && at[i] <= box[i + 3] + wider);

  private static string Key(string of, float[] box) =>
    $"{of} [{string.Join(", ", box.Select(v => $"{v:0.##}"))}]";

  /// <summary>The one-voxel squares of a frame's box faces with no drawing within <see cref="StandOff"/> voxels
  /// inward or one outward.</summary>
  /// <param name="open">Only the squares no other box of the frame covers.</param>
  private static Dictionary<string, HashSet<(int, float, float, float)>> Bare(
    List<(string Of, float[] Box)> boxes,
    HashSet<(int X, int Y, int Z)> drawn,
    bool open
  ) {
    var found = new Dictionary<string, HashSet<(int, float, float, float)>>();
    foreach ((string of, float[] box) in boxes) {
      string key = Key(of, box);
      if (found.ContainsKey(key))
        continue;
      var squares = found[key] = [];
      for (int axis = 0; axis < 3; axis++) {
        int a = (axis + 1) % 3,
          b = (axis + 2) % 3;
        foreach (int side in new[] { -1, 1 })
          for (float u = box[a] + 0.5f; u < box[a + 3]; u++)
            for (float v = box[b] + 0.5f; v < box[b + 3]; v++) {
              float face = side < 0 ? box[axis] : box[axis + 3];
              float[] At(float inward) {
                var at = new float[3];
                at[axis] = face - side * inward;
                at[a] = u;
                at[b] = v;
                return at;
              }
              if (open && boxes.Any(o => Holds(o.Box, At(-0.01f), 0)))
                continue;
              if (
                !Enumerable
                  .Range(-1, StandOff + 1)
                  .Any(k => drawn.Contains(Voxel(At(k + 0.5f))))
              )
                squares.Add((side * (axis + 1), face, u, v));
            }
      }
    }
    return found;
  }

  /// <summary>The boxes of <paramref name="frame"/> that stand over nothing drawn.</summary>
  /// <param name="bare">The machine without the refit: a square of a face already over nothing there, as on a box
  /// across an open mouth, is not counted. Null counts every square.</param>
  /// <param name="machine">The blocktype's class.</param>
  /// <returns>One line a box with more squares of open face over nothing than <see cref="Allowed"/> gives it.</returns>
  private static List<string> OverNothing(
    Frame frame,
    Frame? bare,
    string? machine
  ) {
    var found = new List<string>();
    foreach (
      (string kind, Func<Frame, List<(string, float[])>> boxes) in new (
        string,
        Func<Frame, List<(string, float[])>>
      )[]
      {
        ("selection", f => f.Selection),
        ("collision", f => f.Collision),
      }
    ) {
      HashSet<(int, float, float, float)> before =
      [
        .. bare == null
          ? []
          : Bare(boxes(bare), bare.Drawn, false).Values.SelectMany(s => s),
      ];
      List<(string Of, float[] Box)> all = boxes(frame);
      foreach ((string box, var squares) in Bare(all, frame.Drawn, true)) {
        int over = squares.Count(s => !before.Contains(s));
        float[] at = all.First(b => Key(b.Of, b.Box) == box).Box;
        if (over > Allowed(machine, frame.Name, at))
          found.Add(
            $"{frame.Name}: {kind} box {box} has {over} square voxels over nothing drawn"
          );
      }
    }
    return found;
  }

  /// <summary>The connected drawn parts of <paramref name="frame"/> no selection box comes within a voxel of.</summary>
  /// <param name="bare">The machine without the refit, whose own voxels without a box are not counted; null counts
  /// every voxel.</param>
  /// <returns>One line a part of <see cref="LeastFound"/> or more voxels at least <see cref="HandSize"/> across on
  /// two axes.</returns>
  private static List<string> Unboxed(Frame frame, Frame? bare) {
    static HashSet<(int X, int Y, int Z)> Free(Frame f) =>
      [
        .. f.Drawn.Where(v =>
          !f.Selection.Any(b =>
            Holds(b.Box, [v.X + 0.5f, v.Y + 0.5f, v.Z + 0.5f], 1)
          )
        ),
      ];
    HashSet<(int X, int Y, int Z)> left = Free(frame);
    if (bare != null)
      left.ExceptWith(Free(bare));
    var found = new List<string>();
    while (left.Count > 0) {
      var part = new List<float[]>();
      var next = new Queue<(int X, int Y, int Z)>([left.First()]);
      left.Remove(next.Peek());
      while (next.TryDequeue(out var v)) {
        part.Add([v.X, v.Y, v.Z]);
        for (int i = 0; i < 27; i++) {
          var near = (v.X + i % 3 - 1, v.Y + i / 3 % 3 - 1, v.Z + i / 9 - 1);
          if (left.Remove(near))
            next.Enqueue(near);
        }
      }
      if (part.Count < LeastFound || Extent(part)[1] + 1 < HandSize)
        continue;
      string corner(Func<IEnumerable<float>, float> end) =>
        string.Join(
          ", ",
          Enumerable.Range(0, 3).Select(i => end(part.Select(p => p[i])))
        );
      found.Add(
        $"{frame.Name}: {part.Count} drawn voxels from ({corner(p => p.Min())}) to ({corner(p => p.Max())}) have no selection box"
      );
    }
    return found;
  }

  private static List<string> RefitFindings(
    JObject def,
    IReadOnlyList<ShapeExtents.DrawnElement> elements,
    int turn = 0,
    int[]? anchor = null
  ) =>
    [
      .. Frames(def, elements, turn, anchor)
        .SelectMany(r =>
          r.Skip(1)
            .SelectMany(f =>
              OverNothing(f, r[0], (string?)def["class"])
                .Concat(Unboxed(f, r[0]))
            )
        ),
    ];

  /// <summary>The class of every shipped blocktype that declares refits, read from the mods' asset files.</summary>
  private static string[] Refitted() =>
    [
      .. Directory
        .EnumerateDirectories(Path.Combine(RepoPaths.Root, "mods"))
        .Select(m => Path.Combine(m, "assets"))
        .Where(Directory.Exists)
        .SelectMany(a =>
          Directory.EnumerateFiles(a, "*.json", SearchOption.AllDirectories)
        )
        .Where(f =>
          f.Contains(
            $"{Path.DirectorySeparatorChar}blocktypes{Path.DirectorySeparatorChar}"
          )
          && File.ReadAllText(f)
            .Contains("\"refits\"", StringComparison.Ordinal)
        )
        .Select(f =>
          ((string)JObject.Parse(File.ReadAllText(f))["class"]!).Split('.')[^1]
        )
        .Distinct(),
    ];

  private static IReadOnlyList<ShapeExtents.DrawnElement> Surfaces(Row row) =>
    ShapeExtents.Surfaces(Path.Combine(RepoPaths.Root, row.Copy!), 0.5f);

  private static JObject Built(Row row) =>
    DefinitionLayouts.Resolved(Defs[row.Machine]());

  // Fails when a stage of a refit leaves a box over nothing, or draws a part a hand would aim at and gives it none
  // (mutant: a hood box of the hollow fire's layout moved to the mouth's stage).
  [Fact]
  public void Every_stage_of_a_refit_has_its_boxes_where_it_draws() {
    string[] refitted = Refitted();
    Row[] rows =
    [
      .. Planned.Where(r => refitted.Contains(r.Machine.Split(':', '/')[0])),
    ];
    Premise.NotEmpty(rows, "megablocks with refits");

    Assert.Empty(
      refitted.Except(rows.Select(r => r.Machine.Split(':', '/')[0]))
    );
    Assert.Empty(
      rows.SelectMany(r =>
        RefitFindings(Built(r), Surfaces(r), r.Turn, r.Anchor)
          .Select(f => $"{r.Machine} {f}")
      )
    );
  }

  private static Row HollowFire =>
    Planned.Single(r => r.Machine == "BlockHollowFire:hollowfire");

  /// <summary>The findings of the hollow fire's refits with one cell of its resolved blocktype changed.</summary>
  private static List<string> Planted(Vec3i at, Action<JObject> change) {
    JObject def = Built(HollowFire);
    var attributes = (JObject)def["attributes"]!;
    change(
      Cells(attributes)
        .Single(c => c.At[0] == at.X && c.At[1] == at.Y && c.At[2] == at.Z)
        .Cell
    );
    return RefitFindings(def, Surfaces(HollowFire));
  }

  private static readonly int Hood = StagePoint.Of(0, 2);

  // Fails when a box's open faces are not looked at (mutant: OverNothing gives no
  // finding).
  [Fact]
  public void A_box_beside_the_hood_is_a_finding_from_the_hoods_stage() {
    JObject beside = Box(0, 0.75f, 0, 0.3125f, 1, 0.5f);
    beside["stage"] = Hood;

    List<string> found =
    [
      .. Planted(
          new Vec3i(-1, 2, 1),
          c => ((JArray)c["selectionBoxes"]!).Add(beside)
        )
        .Except(Planted(new Vec3i(-1, 2, 1), _ => { })),
    ];

    Assert.Equal(2, found.Count);
    Assert.StartsWith(
      "iiex:flue/hood: selection box body in (-1, 2, 1) [-16, 44, 16, -11, 48, 24] has ",
      found[0]
    );
    Assert.StartsWith(
      "iiex:flue/irons: selection box body in (-1, 2, 1)",
      found[1]
    );
  }

  // Fails when a drawn part's voxels far from every box are not joined to a part (mutant: Unboxed gives no finding).
  [Fact]
  public void A_hood_without_the_boxes_of_a_cell_is_a_finding() {
    List<string> found = Planted(
      new Vec3i(1, 2, 0),
      c => {
        c["selectionBoxes"] = new JArray();
        c["controls"] = new JArray();
      }
    );

    Assert.Contains(
      found,
      f =>
        f.StartsWith("iiex:flue/hood: ") && f.EndsWith("have no selection box")
    );
    Assert.DoesNotContain(found, f => f.Contains("iiex:flue/mouth"));
  }

  // Fails when the elements a refit's stage removes stay drawn (mutant: the removeElements line dropped).
  [Fact]
  public void A_roof_box_left_over_the_cut_mouth_is_a_finding() {
    List<string> found = Planted(
      new Vec3i(0, 1, 1),
      c => {
        foreach (string key in new[] { "selectionBoxes", "collisionBoxes" })
          foreach (JToken box in c[key]!)
            (box as JObject)!.Remove("until");
      }
    );

    Assert.Contains(
      found,
      f => f.StartsWith("iiex:flue/mouth: selection box body in (0, 1, 1)")
    );
    Assert.Contains(
      found,
      f => f.StartsWith("iiex:flue/mouth: collision box body in (0, 1, 1)")
    );
  }
}
