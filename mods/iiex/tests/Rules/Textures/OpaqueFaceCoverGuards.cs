using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A block side declared opaque has its whole 16 x 16 face covered by the drawn shape, for every variant
/// with its rotation, so the neighbour's face is never culled over a hole.</summary>
public class OpaqueFaceCoverGuards {
  // Voxels. 32 samples a side put one every half voxel.
  private const int Grid = 32;
  private const float Nudge = 0.02f;

  private static readonly string[] Faces =
  [
    "north",
    "east",
    "south",
    "west",
    "up",
    "down",
  ];

  private static readonly string[] Horizontals =
  [
    "north",
    "east",
    "south",
    "west",
  ];

  private static JToken? Pick(JObject block, string key, string code) {
    if (block.GetValue(key, StringComparison.OrdinalIgnoreCase) is JToken plain)
      return plain;
    if (
      block.GetValue(key + "ByType", StringComparison.OrdinalIgnoreCase)
      is JObject byType
    )
      return byType
        .Properties()
        .FirstOrDefault(p => WildcardUtil.Match(p.Name, code))
        ?.Value;
    return null;
  }

  private static Dictionary<string, bool> Expand(JToken? declared) {
    var map = new Dictionary<string, bool>();
    if (declared is not JObject faces)
      return map;
    foreach (JProperty p in faces.Properties())
      if (Faces.Contains(p.Name))
        map[p.Name] = (bool)p.Value;
    foreach (
      (string group, string[] members) in new[]
      {
        ("horizontals", Horizontals),
        ("verticals", new[] { "up", "down" }),
        ("all", Faces),
      }
    )
      if (faces[group] is JToken value)
        foreach (string face in members)
          map.TryAdd(face, (bool)value);
    return map;
  }

  /// <summary>The sides the game treats as opaque for one block code: <c>sideopaque</c> where it names a face,
  /// then <c>sideSolidOpaqueAo</c>, then opaque.</summary>
  /// <param name="block">The golden blocktype.</param>
  /// <param name="code">The block code without its domain.</param>
  public static List<string> OpaqueSides(JObject block, string code) {
    Dictionary<string, bool> own = Expand(Pick(block, "sideopaque", code));
    Dictionary<string, bool> shared = Expand(
      Pick(block, "sideSolidOpaqueAo", code)
    );
    return
    [
      .. Faces.Where(f =>
        own.TryGetValue(f, out bool o) ? o
        : shared.TryGetValue(f, out bool s) ? s
        : true
      ),
    ];
  }

  private static IEnumerable<(
    string Code,
    Dictionary<string, string> States
  )> Variants(JObject block) {
    var all = new List<(string, Dictionary<string, string>)>
    {
      ((string)block["code"]!, []),
    };
    foreach (JToken group in block["variantgroups"] as JArray ?? [])
      all =
      [
        .. all.SelectMany(prefix =>
          (
            group["states"] is JArray states
              ? states.Select(s => (string)s!)
              : Horizontals
          ).Select(state =>
            (
              prefix.Item1 + "-" + state,
              new Dictionary<string, string>(prefix.Item2)
              {
                [(string?)group["code"] ?? "rot"] = state,
              }
            )
          )
        ),
      ];
    string[] skips =
    [
      .. (block["skipVariants"] as JArray ?? []).Select(s => (string)s!),
    ];
    return all.Where(v =>
      !skips.Any(skip => WildcardUtil.Match(skip, v.Item1))
    );
  }

  private static IEnumerable<JToken> Shapes(JObject block, string code) {
    JToken? chosen = Pick(block, "shape", code);
    if (chosen == null)
      return [];
    return chosen["alternates"] is JArray alternates
      ? alternates.Prepend(chosen)
      : [chosen];
  }

  private static float[] Rotate(float[] p, JToken shape, string code) {
    JToken? byType = (shape["rotateYByType"] as JObject)
      ?.Properties()
      .FirstOrDefault(p => WildcardUtil.Match(p.Name, code))
      ?.Value;
    float y = (float?)byType ?? (float?)shape["rotateY"] ?? 0f;
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, 8f, 8f, 8f);
    Mat4f.RotateX(m, m, ((float?)shape["rotateX"] ?? 0f) * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, y * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, ((float?)shape["rotateZ"] ?? 0f) * GameMath.DEG2RAD);
    Mat4f.Translate(m, m, -8f, -8f, -8f);
    return Mat4f.MulWithVec4(
      Mat4f.Invert(Mat4f.Create(), m),
      p[0],
      p[1],
      p[2],
      1f
    );
  }

  private static bool Selected(string path, string[]? selective) =>
    selective == null
    || selective.Any(s =>
      s.EndsWith("/*", StringComparison.Ordinal)
        ? path == s[..^2] || path.StartsWith(s[..^1], StringComparison.Ordinal)
        : path == s
    );

  /// <summary>One line per side a block declares opaque that its drawn shape leaves uncovered, for each
  /// variant and each shape alternate.</summary>
  /// <param name="block">The golden blocktype.</param>
  /// <param name="shapeOf">The shape file of a <c>domain:path</c> base, or null when it is missing.</param>
  /// <returns>Lines <c>code: side (n of 1024 samples open)</c>. A blocktype that draws no shape, or whose drawtype
  /// is not <c>json</c> or <c>JSONAndSnowLayer</c>, fills its cell and has none; the snow layer the game adds under
  /// the second covers its down side.</returns>
  public static List<string> Holes(
    JObject block,
    Func<string, JObject?> shapeOf
  ) {
    var found = new List<string>();
    foreach (var (code, states) in Variants(block)) {
      string? drawType = (string?)Pick(block, "drawtype", code);
      bool snowLayer = "JSONAndSnowLayer".Equals(
        drawType,
        StringComparison.OrdinalIgnoreCase
      );
      if (
        drawType != null
        && !snowLayer
        && !"json".Equals(drawType, StringComparison.OrdinalIgnoreCase)
      )
        continue;
      List<string> opaque =
      [
        .. OpaqueSides(block, code).Where(f => !snowLayer || f != "down"),
      ];
      if (opaque.Count == 0)
        continue;
      foreach (JToken shape in Shapes(block, code)) {
        string baseName = (string)shape["base"]!;
        foreach ((string key, string value) in states)
          baseName = baseName.Replace("{" + key + "}", value);
        JObject? file = shapeOf(baseName);
        if (file == null) {
          found.Add($"{code}: shape {baseName} not found");
          continue;
        }
        string[]? selective = (shape["selectiveElements"] as JArray)
          ?.Select(s => (string)s!)
          .ToArray();
        List<FaceCoverGuards.Part> parts = FaceCoverGuards.Pose(
          file,
          [],
          path => Selected(path, selective)
        );
        foreach (string side in opaque) {
          int open = 0;
          for (int c = 0; c < Grid; c++)
            for (int r = 0; r < Grid; r++) {
              float u = 16f * (c + 0.5f) / Grid;
              float v = 16f * (r + 0.5f) / Grid;
              float[] at = side switch {
                "north" => [u, v, Nudge],
                "south" => [u, v, 16f - Nudge],
                "west" => [Nudge, v, u],
                "east" => [16f - Nudge, v, u],
                "down" => [u, Nudge, v],
                _ => [u, 16f - Nudge, v],
              };
              float[] local = Rotate(at, shape, code);
              if (!parts.Any(part => FaceCoverGuards.Inside(part, local)))
                open++;
            }
          if (open > 0)
            found.Add(
              $"{code}: {side} ({open} of {Grid * Grid} samples open in {baseName})"
            );
        }
      }
    }
    return found;
  }

  private static JObject? Game(string shapeBase) {
    string path = MachiningChecks.GameShapeFile(shapeBase);
    return File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : null;
  }

  [Fact]
  public void Every_side_declared_opaque_is_covered_by_the_drawn_shape() {
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");

    var found = new List<string>();
    foreach (string path in files)
      foreach (
        string line in Holes(
          JObject.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, path))),
          Game
        )
      )
        found.Add($"{path}: {line}");

    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  private static JObject Slab(string name, float depth) =>
    new() {
      ["elements"] = new JArray(
        new JObject {
          ["name"] = name,
          ["from"] = new JArray(0, 0, 0),
          ["to"] = new JArray(16, 16, depth),
          ["faces"] = new JObject { ["north"] = new JObject() },
        }
      ),
    };

  // Fails when Holes ignores an open face, a variant's rotation, selectiveElements, or the sides a declaration
  // opens (mutants: Rotate returns its input; Selected returns true; OpaqueSides returns every face).
  [Fact]
  [PlantedDefect(typeof(OpaqueFaceCoverGuards), nameof(Holes))]
  public void A_side_the_drawing_leaves_open_is_found_after_the_variant_turns() {
    JObject block = JObject.Parse(
      """
      {
        "code": "b",
        "variantgroups": [ { "code": "side", "states": ["n", "s"] } ],
        "shapebytype": {
          "*-n": { "base": "t:slab" },
          "*-s": { "base": "t:slab", "rotateY": 180 }
        },
        "sideopaque": { "all": false, "south": true }
      }
      """
    );
    JObject? Of(string name) => Slab("Slab", 15f);

    Assert.Equal(
      ["b-n: south (1024 of 1024 samples open in t:slab)"],
      Holes(block, Of)
    );
  }

  [Fact]
  [PlantedDefect(typeof(OpaqueFaceCoverGuards), nameof(Holes))]
  public void A_turned_shape_covers_the_side_it_turns_to() {
    JObject block = JObject.Parse(
      """
      {
        "code": "b",
        "shape": { "base": "t:slab", "rotateY": 180, "selectiveElements": ["Slab/*"] },
        "sideopaque": { "all": false, "south": true }
      }
      """
    );
    JObject? Of(string name) =>
      new() {
        ["elements"] = new JArray(
          Slab("Slab", 4f)["elements"]![0]!,
          new JObject {
            ["name"] = "Other",
            ["from"] = new JArray(0, 0, 0),
            ["to"] = new JArray(2, 2, 16),
            ["faces"] = new JObject { ["north"] = new JObject() },
          }
        ),
      };

    Assert.Empty(Holes(block, Of));
    Assert.Single(
      Holes(
        JObject.Parse(
          """
          { "code": "b", "shape": { "base": "t:slab", "selectiveElements": ["Other/*"] },
            "sideopaque": { "all": false, "north": true } }
          """
        ),
        Of
      )
    );
  }

  // Fails when a drawtype other than json is judged by its shape, or the snow layer's floor goes uncounted (mutants:
  // the drawtype test removed; snowLayer fixed false).
  [Fact]
  [PlantedDefect(typeof(OpaqueFaceCoverGuards), nameof(Holes))]
  public void A_cube_is_whole_and_a_snow_layer_covers_the_floor() {
    JObject? Of(string name) => Slab("Slab", 4f);
    const string Faces = """
      "shape": { "base": "t:slab" }, "sideopaque": { "all": false, "down": true }
      """;

    Assert.Empty(
      Holes(
        JObject.Parse(
          "{ \"code\": \"b\", \"drawtype\": \"cube\"," + Faces + "}"
        ),
        Of
      )
    );
    Assert.Empty(
      Holes(
        JObject.Parse(
          "{ \"code\": \"b\", \"drawtypeByType\": { \"*\": \"JSONAndSnowLayer\" },"
            + Faces
            + "}"
        ),
        Of
      )
    );
    Assert.Single(Holes(JObject.Parse("{ \"code\": \"b\"," + Faces + "}"), Of));
  }

  [Fact]
  [PlantedDefect(typeof(OpaqueFaceCoverGuards), nameof(OpaqueSides))]
  public void A_named_face_of_sideopaque_beats_sideSolidOpaqueAo() {
    JObject block = JObject.Parse(
      """
      { "code": "b",
        "sideSolidOpaqueAoByType": { "*": { "all": false, "down": true, "north": true } },
        "sideopaqueByType": { "*": { "down": false } } }
      """
    );

    Assert.Equal(["north"], OpaqueSides(block, "b"));
  }
}
