using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lap of every shaft-joint lip in a shipped iiex shape is drawn in the turned cast-iron texture and
/// every other face of the lip in the cast one: the lap is the one filed face, the flat that meets the mate's lip;
/// the lip's sides, ends and the barrel it ends stay as cast. The line shaft shapes, the main shaft's wall box and
/// the take-off are plain cast iron, their laps too; only the flanks and gaps of cut teeth, a line gear's
/// or the take-off pinion's, are turned.</summary>
public class ShaftLipTextureGuards {
  private const string Turned = "iiex:block/metal/castiron-turned";
  private const string Cast = "iiex:block/metal/castiron";

  private static readonly Regex Lip = new(
    @"^(Coupling|End|Port)[NSEW](Lip[NS]|Lap)$"
  );

  private static readonly Regex CutTooth = new(
    @"^/(Wheel/(Rim/Rim\d+/up|Teeth/Tooth\d+/(east|west))"
      + @"|MainShaft/Pinion/(PinionRim/PinionRim\d+/up|PinionTeeth/PinionTooth\d+/(east|west)))$"
  );

  private static bool Plain(string rel) =>
    rel.StartsWith("mpenergy/shaft")
    || rel.StartsWith("mpenergy/wallbox-main")
    || rel == "mpenergy/takeoff.json"
    || rel.StartsWith("item/takeoff");

  /// <summary>The path of every face of <paramref name="shape"/> whose texture resolves to the turned cast iron.</summary>
  public static List<string> TurnedFaces(JObject shape) {
    var textures = shape["textures"] as JObject;
    var turned = new List<string>();

    void Walk(JToken? elements, string path) {
      foreach (var element in elements ?? new JArray()) {
        string at = $"{path}/{element["name"]}";
        if (element["faces"] is JObject faces)
          foreach (var face in faces.Properties()) {
            string? key = ((string?)face.Value["texture"])?.TrimStart('#');
            if (key != null && (string?)textures?[key] == Turned)
              turned.Add($"{at}/{face.Name}");
          }
        Walk(element["children"], at);
      }
    }

    Walk(shape["elements"], "");
    return turned;
  }

  /// <summary>The turned faces of a plain shape that no cut accounts for: all of them, less the tooth flanks and
  /// gap bottoms of the wheel in a line gear shaft and of the take-off's pinion.</summary>
  /// <param name="rel">The shape's path under the shapes folder, with forward slashes.</param>
  public static List<string> UncutTurnedFaces(string rel, JObject shape) =>
    [
      .. TurnedFaces(shape)
        .Where(f =>
          !(
            (
              rel.StartsWith("mpenergy/shaft-linegear")
              || rel == "mpenergy/takeoff.json"
            ) && CutTooth.IsMatch(f)
          )
        ),
    ];

  public static readonly string[] Lipped =
  [
    "mpenergy/shaft.json",
    "mpenergy/shaft-pulley1.json",
    "mpenergy/shaft-pulley2.json",
    "mpenergy/bevelgear.json",
    "mpenergy/breastwheel.json",
    "mpenergy/breastwheellarge.json",
    "mpenergy/breastwheel-mirror.json",
    "mpenergy/breastwheellarge-mirror.json",
    "mpenergy/disengagingcoupling.json",
    "mpenergy/disengagingcoupling-mirror.json",
    "mpenergy/flywheel.json",
    "mpenergy/flywheel-large.json",
    "mpenergy/takeoff.json",
    "forming/bellyhelve.json",
    "forming/boltcutter.json",
    "forming/drillingpress.json",
    "forming/lathe.json",
    "forming/lathemirror.json",
    "forming/nailcutter.json",
    "forming/nailcuttermirror.json",
    "forming/riveter.json",
    "forming/rollingmill.json",
    "forming/shaper.json",
    "forming/shapermirror.json",
    "forming/shear.json",
    "forming/shearmirror.json",
  ];

  private static readonly (string Name, int Axis, bool Far)[] Sides =
  [
    ("north", 2, false),
    ("east", 0, true),
    ("south", 2, true),
    ("west", 0, false),
    ("up", 1, true),
    ("down", 1, false),
  ];

  private sealed record Face(
    string Path,
    JToken Spec,
    float Area,
    string Plane
  );

  /// <summary>One line per face under a lip or lap of <paramref name="shape"/> drawn in the wrong texture, and the
  /// number of lip and lap groups found. The lap plane of a group is the outward-facing plane, at rest, holding the
  /// most face area of the group's elements: the half-lap flat runs the lip's full width and length. A face on it
  /// must be the turned cast iron, every other face, zero-area ones included, the cast iron; faces with no texture
  /// are skipped. With <paramref name="plain"/> every face, the lap too, must be the cast iron.</summary>
  public static (List<string> Faces, int Lips) Findings(
    JObject shape,
    bool plain = false
  ) {
    var textures = shape["textures"] as JObject;
    var wrong = new List<string>();
    int lips = 0;

    void Collect(JToken element, float[] parent, string path, List<Face> faces) {
      float[] transform = Mat4f.Mul(Mat4f.Create(), parent, Local(element));
      float[] size = Size(element);
      if (element["faces"] is JObject byFace)
        foreach ((string name, int axis, bool far) in Sides) {
          if (byFace[name] is not JObject spec)
            continue;
          int a = (axis + 1) % 3,
            b = (axis + 2) % 3;
          float area = size[a] * size[b];
          var local = new float[3];
          local[axis] = far ? 1f : -1f;
          float[] n = Mat4f.MulWithVec4(
            transform,
            local[0],
            local[1],
            local[2],
            0f
          );
          var corner = new float[3];
          corner[axis] = far ? size[axis] : 0f;
          float[] at = Mat4f.MulWithVec4(
            transform,
            corner[0],
            corner[1],
            corner[2],
            1f
          );
          float offset = n[0] * at[0] + n[1] * at[1] + n[2] * at[2];
          string plane =
            $"{Round(n[0], 3)},{Round(n[1], 3)},{Round(n[2], 3)}|{Round(offset, 2)}";
          faces.Add(
            new Face($"{path}/{name}", spec, area > 1e-6f ? area : 0f, plane)
          );
        }
      foreach (var child in element["children"] ?? new JArray())
        Collect(child, transform, $"{path}/{child["name"]}", faces);
    }

    void Walk(JToken? elements, float[] parent, string path) {
      foreach (var element in elements ?? new JArray()) {
        string at = $"{path}/{element["name"]}";
        if (Lip.IsMatch((string?)element["name"] ?? "")) {
          lips++;
          var faces = new List<Face>();
          Collect(element, parent, at, faces);
          string? lap = faces
            .Where(f => f.Area > 0f)
            .GroupBy(f => f.Plane)
            .OrderByDescending(g => g.Sum(f => f.Area))
            .FirstOrDefault()
            ?.Key;
          foreach (var face in faces) {
            string? key = ((string?)face.Spec["texture"])?.TrimStart('#');
            if (key == null)
              continue;
            bool onLap = face.Area > 0f && face.Plane == lap;
            string want = onLap && !plain ? Turned : Cast;
            if ((string?)textures?[key] != want)
              wrong.Add($"{face.Path}: #{key}, {(onLap ? "lap" : "not lap")}");
          }
        } else
          Walk(
            element["children"],
            Mat4f.Mul(Mat4f.Create(), parent, Local(element)),
            at
          );
      }
    }

    Walk(shape["elements"], Mat4f.Create(), "");
    return (wrong, lips);
  }

  private static float Round(float value, int digits) =>
    (float)System.Math.Round(value, digits) + 0f;

  internal static float[] Local(JToken element) {
    float[] from = Point(element["from"]);
    float[] origin = Point(element["rotationOrigin"]);
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, origin[0], origin[1], origin[2]);
    Mat4f.RotateX(m, m, Degrees(element["rotationX"]) * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, Degrees(element["rotationY"]) * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, Degrees(element["rotationZ"]) * GameMath.DEG2RAD);
    Mat4f.Translate(
      m,
      m,
      from[0] - origin[0],
      from[1] - origin[1],
      from[2] - origin[2]
    );
    return m;
  }

  internal static float[] Size(JToken element) {
    float[] from = Point(element["from"]);
    float[] to = Point(element["to"]);
    return [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
  }

  private static float[] Point(JToken? point) =>
    point == null
      ? [0f, 0f, 0f]
      : [.. Enumerable.Range(0, 3).Select(i => (float)point[i]!)];

  private static float Degrees(JToken? node) => node == null ? 0f : (float)node;

  [Fact]
  public void Only_the_lap_of_a_shaft_lip_takes_the_turned_finish() {
    string root = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    var files = Directory
      .GetFiles(root, "*.json", SearchOption.AllDirectories)
      .Where(f => !f.EndsWith("-proposed.json"))
      .ToArray();
    Premise.NotEmpty(files, "shipped shapes");

    var found = new List<string>();
    var lipless = new List<string>();
    foreach (string file in files) {
      string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
      var (faces, lips) = Findings(
        JObject.Parse(File.ReadAllText(file)),
        Plain(rel)
      );
      found.AddRange(faces.Select(f => $"{rel}: {f}"));
      if (lips == 0 && Lipped.Contains(rel))
        lipless.Add(rel);
    }

    Assert.True(
      lipless.Count == 0,
      "no lip found in: " + string.Join(", ", lipless)
    );
    Assert.True(found.Count == 0, string.Join("\n", found.Take(40)));
  }

  [Fact]
  public void The_shaft_family_and_takeoff_carry_no_turned_face() {
    string root = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    var files = Directory
      .GetFiles(root, "*.json", SearchOption.AllDirectories)
      .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
      .Where(Plain)
      .ToArray();
    Premise.NotEmpty(files, "shaft family and take-off shapes");

    var found = files.SelectMany(rel =>
      UncutTurnedFaces(
          rel,
          JObject.Parse(File.ReadAllText(Path.Combine(root, rel)))
        )
        .Select(f => $"{rel}: {f}")
    );
    Assert.True(
      !found.Any(),
      "turned faces in: " + string.Join("\n", found.Take(40))
    );
  }

  // Fails when TurnedFaces misses a turned face or names a cast one.
  [Fact]
  [PlantedDefect(typeof(ShaftLipTextureGuards), nameof(TurnedFaces))]
  public void A_turned_face_outside_a_lip_is_named() {
    var shape = JObject.Parse(
      """
      {"textures":{"a":"iiex:block/metal/castiron-turned","b":"iiex:block/metal/castiron"},
       "elements":[{"name":"Hub","faces":{"up":{"texture":"#a"},"down":{"texture":"#b"}},
         "children":[{"name":"Bore","faces":{"north":{"texture":"#a"}}}]}]}
      """
    );
    Assert.Equal(["/Hub/up", "/Hub/Bore/north"], TurnedFaces(shape));
  }

  // Fails when UncutTurnedFaces passes a tooth tip, a rim's end or a shaft face, or any turned face of a shaft with no
  // gear.
  [Fact]
  [PlantedDefect(typeof(ShaftLipTextureGuards), nameof(UncutTurnedFaces))]
  public void A_turned_face_of_a_line_gear_that_no_cutter_reached_is_named() {
    var shape = JObject.Parse(
      """
      {"textures":{"t":"iiex:block/metal/castiron-turned"},
       "elements":[
        {"name":"Shaft1","faces":{"east":{"texture":"#t"}}},
        {"name":"Wheel","children":[
          {"name":"Rim","children":[{"name":"Rim01","faces":{"up":{"texture":"#t"},"north":{"texture":"#t"}}}]},
          {"name":"Teeth","children":[{"name":"Tooth01","faces":{"east":{"texture":"#t"},"up":{"texture":"#t"}}}]}]}]}
      """
    );

    Assert.Equal(
      ["/Shaft1/east", "/Wheel/Rim/Rim01/north", "/Wheel/Teeth/Tooth01/up"],
      UncutTurnedFaces("mpenergy/shaft-linegear11.json", shape)
    );
    Assert.Equal(5, UncutTurnedFaces("mpenergy/shaft.json", shape).Count);
  }

  // Fails when Findings passes an outer lip face turned or a turned lap in a plain shape, or names a right one.
  [Fact]
  [PlantedDefect(typeof(ShaftLipTextureGuards), nameof(Findings))]
  public void A_turned_lap_and_a_turned_outer_face_are_named() {
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          "shaft.json"
        )
      )
    );
    JToken lip = shape
      .SelectTokens(
        "$.elements[0].children[?(@.name == 'EndNLipN')].children[?(@.name == 'EndNLipNSideW')]"
      )
      .Single();
    shape["textures"]!["cast-iron-turned1"] = Turned;
    lip["faces"]!["west"]!["texture"] = "#cast-iron-turned1";

    var (faces, lips) = Findings(shape, plain: true);

    Assert.Equal(8, lips);
    Assert.Equal(
      ["/Shaft1/EndNLipN/EndNLipNSideW/west: #cast-iron-turned1, not lap"],
      faces
    );

    lip["faces"]!["west"]!["texture"] = "#cast-iron1";
    lip["faces"]!["up"]!["texture"] = "#cast-iron-turned1";

    Assert.Equal(
      ["/Shaft1/EndNLipN/EndNLipNSideW/up: #cast-iron-turned1, lap"],
      Findings(shape, plain: true).Faces
    );
  }
}
