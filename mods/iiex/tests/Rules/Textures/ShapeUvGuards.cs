using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No face of a shipped shape takes its picture from outside its texture: a face that reads past the edge shows
/// whatever lies next to the texture in the game's atlas.</summary>
public class ShapeUvGuards {
  /// <summary>One line per face of <paramref name="shape"/> with a corner of its <c>uv</c> outside the texture the face
  /// names, 0 to the shape's texture size, and the number of faces that carry a <c>uv</c>.</summary>
  /// <param name="shape">A shape file; a face with no <c>uv</c> takes its picture from the element and is not read. The
  /// size is <c>textureWidth</c> by <c>textureHeight</c>, 16 by 16 when absent, and <c>textureSizes</c> sets it for the
  /// textures it names.</param>
  public static (List<string> Faces, int Read) Outside(JObject shape) {
    int width = (int?)shape["textureWidth"] ?? 16;
    int height = (int?)shape["textureHeight"] ?? 16;
    var sizes = shape["textureSizes"] as JObject;
    var outside = new List<string>();
    int read = 0;

    void Walk(JToken? elements, string path) {
      foreach (var element in elements ?? new JArray()) {
        string at = $"{path}/{element["name"]}";
        if (element["faces"] is JObject faces)
          foreach (var face in faces.Properties()) {
            if (face.Value["uv"] is not JArray uv || uv.Count != 4)
              continue;
            read++;
            string key = ((string?)face.Value["texture"] ?? "").TrimStart('#');
            float w = (float?)sizes?[key]?[0] ?? width;
            float h = (float?)sizes?[key]?[1] ?? height;
            float[] c = [.. uv.Select(v => (float)v)];
            if (
              c[0] < 0f
              || c[2] < 0f
              || c[1] < 0f
              || c[3] < 0f
              || c[0] > w
              || c[2] > w
              || c[1] > h
              || c[3] > h
            )
              outside.Add($"{at}/{face.Name}: [{string.Join(", ", c)}]");
          }
        Walk(element["children"], at);
      }
    }

    Walk(shape["elements"], "");
    return (outside, read);
  }

  // Fails when a shape under iiex's shapes names a face whose uv corner lies below 0 or past the texture's width or
  // height (mutant: a uv corner of a face in drillingpress.json set to 17.5), or when no shape is read.
  [Fact]
  public void No_face_of_a_shipped_shape_reads_outside_its_texture() {
    string root = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    var files = Directory
      .GetFiles(root, "*.json", SearchOption.AllDirectories)
      .Where(f => !f.EndsWith("-proposed.json"))
      .ToArray();
    Premise.NotEmpty(files, "shipped shapes");

    var found = new List<string>();
    foreach (string file in files) {
      if (JToken.Parse(File.ReadAllText(file)) is not JObject shape)
        continue;
      string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
      found.AddRange(Outside(shape).Faces.Select(f => $"{rel}: {f}"));
    }

    Assert.True(found.Count == 0, string.Join("\n", found.Take(40)));
  }

  // Fails when Outside misses a corner past either edge or names a face inside, or ignores a texture's own size.
  [Fact]
  [PlantedDefect(typeof(ShapeUvGuards), nameof(Outside))]
  public void A_face_reading_past_an_edge_is_named() {
    var shape = JObject.Parse(
      """
      {"textureWidth":16,"textureHeight":16,"textureSizes":{"big":[32,32]},
       "elements":[{"name":"Hub","faces":{
           "north":{"texture":"#a","uv":[0,0,16,16]},
           "south":{"texture":"#a","uv":[0,-1.5,4,0.98]},
           "east":{"texture":"#a","uv":[15.02,2,17.5,4]},
           "up":{"texture":"#big","uv":[20,20,32,32]},
           "down":{"texture":"#a","uv":[20,20,32,32]},
           "west":{"texture":"#a"}},
         "children":[{"name":"Pin","faces":{"north":{"texture":"#a","uv":[2,2,3,16.5]}}}]}]}
      """
    );

    var (faces, read) = Outside(shape);

    Assert.Equal(6, read);
    Assert.Equal(
      [
        "/Hub/south: [0, -1.5, 4, 0.98]",
        "/Hub/east: [15.02, 2, 17.5, 4]",
        "/Hub/down: [20, 20, 32, 32]",
        "/Hub/Pin/north: [2, 2, 3, 16.5]",
      ],
      faces
    );
  }
}
