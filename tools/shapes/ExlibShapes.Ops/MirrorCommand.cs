using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops;

/// <summary><c>mirror shape|layout SRC DST [--plane z|x]</c>: writes SRC reflected across the plane z = 8 (the
/// default) or x = 8 of the principal cell to DST. Element names, stages and control ids are kept. A shape keeps
/// the texel at every reflected corner, at rest and through its clips; a shape with <c>attachmentpoints</c> is
/// refused. A layout's doors and clip moving parts have their boxes reflected and a cell's
/// <c>attachFaces</c> letters swap sides; a layout with a moving part of another source is refused.</summary>
internal static class MirrorCommand {
  internal static readonly string[] Values = ["--plane"];

  private static readonly string[] Axes = ["X", "Y", "Z"];

  // CubeMeshUtil.CubeVertices and CubeUvCoords: the four corners of each face, in the game's order.
  private static readonly Dictionary<string, (int X, int Y, int Z)[]> Corners =
    new() {
      ["north"] = [(-1, -1, -1), (-1, 1, -1), (1, 1, -1), (1, -1, -1)],
      ["east"] = [(1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1)],
      ["south"] = [(1, -1, 1), (1, 1, 1), (-1, 1, 1), (-1, -1, 1)],
      ["west"] = [(-1, -1, 1), (-1, 1, 1), (-1, 1, -1), (-1, -1, -1)],
      ["up"] = [(1, 1, 1), (1, 1, -1), (-1, 1, -1), (-1, 1, 1)],
      ["down"] = [(-1, -1, 1), (-1, -1, -1), (1, -1, -1), (1, -1, 1)],
    };

  private static readonly (double U, double V)[] Uvs =
  [
    (1, 0),
    (1, 1),
    (0, 1),
    (0, 0),
  ];

  public static Outcome Run(Args args, TextWriter output) {
    string kind = args.Required(0, "shape or layout");
    string source = args.Required(1, "SRC");
    string target = args.Required(2, "DST");
    args.AtMost(3);
    int axis = (args.Option("--plane") ?? "z") switch {
      "z" => 2,
      "x" => 0,
      string other => throw new CliUsageException(
        $"--plane is z or x, not {other}"
      ),
    };
    if (kind is not ("shape" or "layout"))
      throw new CliUsageException($"mirror takes shape or layout, not {kind}");
    var document = JObject.Parse(File.ReadAllText(source));
    JToken mirrored =
      kind == "shape" ? Shape(document, axis) : Layout(document, axis);
    AtomicFile.WriteAllText(target, CanonicalWriter.Write(mirrored));
    output.WriteLine($"{target}: {source} mirrored");
    return new Outcome(0, new Dictionary<string, int>());
  }

  private static JObject Shape(JObject shape, int axis) {
    var result = (JObject)shape.DeepClone();
    result["elements"] = new JArray(
      shape["elements"]!.Select(e => Element((JObject)e, axis, 16))
    );
    foreach (JToken clip in result["animations"] ?? new JArray())
      foreach (JToken frame in clip["keyframes"]!)
        foreach (JProperty posed in ((JObject)frame["elements"]!).Properties()) {
          var pose = (JObject)posed.Value;
          foreach (JProperty value in pose.Properties().ToList())
            if (
              value.Name == "offset" + Axes[axis]
              || value.Name == "origin" + Axes[axis]
              || IsTurnAcross(value.Name, axis)
            )
              pose[value.Name] = Negated(value.Value);
        }
    return result;
  }

  // A turn about an axis lying in the mirror plane changes sense; one about its normal does not.
  private static bool IsTurnAcross(string key, int axis) =>
    Enumerable.Range(0, 3).Any(i => i != axis && key == "rotation" + Axes[i]);

  private static JValue Negated(JToken value) {
    double v = (double)value;
    return new JValue(v == 0 ? 0 : -v);
  }

  /// <param name="depth">The parent's extent along the mirrored axis, the frame the element's offsets sit
  /// in; 16 for a root.</param>
  private static JObject Element(JObject element, int axis, double depth) {
    double own =
      (double)element["to"]![axis]! - (double)element["from"]![axis]!;
    var result = new JObject();
    foreach (var (key, value) in element) {
      if (key == "attachmentpoints")
        throw new InvalidOperationException(
          $"attachmentpoints of {element["name"]} are not mirrored"
        );
      result[key] = key switch {
        "from" => Across(element["to"]!, value!, axis, depth),
        "to" => Across(element["from"]!, value!, axis, depth),
        "rotationOrigin" => Across(value!, value!, axis, depth),
        "faces" => Faces((JObject)value!, axis),
        "children" => new JArray(
          value!.Select(c => Element((JObject)c, axis, own))
        ),
        _ when IsTurnAcross(key, axis) => Negated(value!),
        _ => value!.DeepClone(),
      };
    }
    // An absent origin is the parent's 0, which reflects to the parent's far side.
    if (result["rotationOrigin"] == null) {
      var origin = new JArray(0, 0, 0);
      origin[axis] = depth;
      result["rotationOrigin"] = origin;
    }
    return result;
  }

  /// <summary><paramref name="rest"/> with its value on <paramref name="axis"/> taken from
  /// <paramref name="point"/> and reflected in <paramref name="depth"/>.</summary>
  private static JArray Across(
    JToken point,
    JToken rest,
    int axis,
    double depth
  ) {
    var result = (JArray)rest.DeepClone();
    result[axis] = depth - (double)point[axis]!;
    return result;
  }

  private static JObject Faces(JObject faces, int axis) {
    var result = new JObject();
    foreach (var (name, face) in faces) {
      string target = (axis, name) switch {
        (2, "north") => "south",
        (2, "south") => "north",
        (0, "east") => "west",
        (0, "west") => "east",
        _ => name,
      };
      result[target] = Face(name, target, (JObject)face!, axis);
    }
    return result;
  }

  /// <summary>The face <paramref name="name"/> as the face <paramref name="target"/> of the mirrored element
  /// shows it: the same texel at every reflected corner.</summary>
  /// <exception cref="InvalidOperationException">No order of the uv rectangle does that.</exception>
  private static JObject Face(
    string name,
    string target,
    JObject face,
    int axis
  ) {
    var result = (JObject)face.DeepClone();
    if (face["uv"] is not JArray uv)
      return result;
    int turn = (int)((double?)face["rotation"] ?? 0) / 90;
    double[] r = [.. uv.Select(v => (double)v)];
    var wanted = CornerUvs(name, r, turn)
      .ToDictionary(c => Reflected(c.Key, axis), c => c.Value);
    foreach (
      double[] candidate in new[]
      {
        new[] { r[2], r[1], r[0], r[3] },
        [r[0], r[3], r[2], r[1]],
      }
    )
      if (CornerUvs(target, candidate, turn).All(c => wanted[c.Key] == c.Value)) {
        result["uv"] = new JArray(candidate.Cast<object>().ToArray());
        return result;
      }
    throw new InvalidOperationException(
      $"no reflected uv for the {name} face {face.ToString(Newtonsoft.Json.Formatting.None)}"
    );
  }

  private static (int, int, int) Reflected((int X, int Y, int Z) c, int axis) =>
    axis == 0 ? (-c.X, c.Y, c.Z) : (c.X, c.Y, -c.Z);

  /// <summary>The (u, v) the game gives each corner of a face, keyed by the corner's signs.</summary>
  private static Dictionary<(int, int, int), (double, double)> CornerUvs(
    string face,
    double[] uv,
    int turn
  ) =>
    Corners[face]
      .Select(
        (corner, j) => {
          var (u, v) = Uvs[(turn + j) % 4];
          // Rounded: the two ends of a flipped span differ in the last bit.
          return (
            Key: (corner.X, corner.Y, corner.Z),
            Value: (
              Math.Round(uv[0] + (uv[2] - uv[0]) * u, 6),
              Math.Round(uv[3] + (uv[1] - uv[3]) * v, 6)
            )
          );
        }
      )
      .ToDictionary(c => c.Key, c => c.Value);

  private static JToken Layout(JToken value, int axis) {
    if (value is JArray array)
      return new JArray(array.Select(v => Layout(v, axis)));
    if (value is not JObject map)
      return value.DeepClone();
    var result = new JObject();
    foreach (var (key, child) in map) {
      if (key == "doors") {
        result[key] = new JArray(child!.Select(d => Door((JObject)d, axis)));
        continue;
      }
      if (key == "moving")
        result[key] = Moving((JObject)child!, axis);
      else if (key == "at") {
        var at = (JArray)child!.DeepClone();
        at[axis] = -(int)at[axis];
        result[key] = at;
      } else if (key == "box" && child is JArray box)
        result[key] = Box(box, axis);
      else if (key == "attachFaces")
        result[key] = Letters((string)child!, axis);
      else
        result[key] = Layout(child!, axis);
    }
    return result;
  }

  // Face letters in the order neswud, which exlib's own mirror writes.
  private static string Letters(string faces, int axis) {
    string pair = axis == 0 ? "ew" : "ns";
    return string.Concat(
      "neswud".Where(c =>
        faces.Contains(
          c == pair[0] ? pair[1]
          : c == pair[1] ? pair[0]
          : c
        )
      )
    );
  }

  // A value or spin part states angles and travel of its own, and an attachment part follows the shape's points.
  private static JObject Door(JObject door, int axis) {
    var result = (JObject)door.DeepClone();
    foreach (string state in new[] { "shut", "open", "opening" })
      if (door[state] is JArray boxes)
        result[state] = new JArray(boxes.Select(b => Box((JArray)b, axis)));
    return result;
  }

  private static JObject Moving(JObject parts, int axis) {
    var result = (JObject)parts.DeepClone();
    foreach (var (name, part) in result) {
      if ((string?)part!["source"] != "clip")
        throw new InvalidOperationException(
          $"the moving part {name} is not a clip part and is not mirrored"
        );
      if (part["boxes"] is JObject lists)
        foreach (JProperty list in lists.Properties())
          list.Value = new JArray(
            list.Value.Select(box => Box((JArray)box, axis))
          );
    }
    return result;
  }

  // Six voxel numbers, one corner then its opposite.
  private static JArray Box(JArray box, int axis) {
    var across = (JArray)box.DeepClone();
    across[axis] = 16 - (double)box[axis + 3];
    across[axis + 3] = 16 - (double)box[axis];
    return across;
  }
}
