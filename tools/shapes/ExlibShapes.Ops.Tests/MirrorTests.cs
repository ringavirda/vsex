using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests;

public sealed class MirrorTests : IDisposable {
  private static readonly string[] FaceNames =
  [
    "north",
    "east",
    "south",
    "west",
    "up",
    "down",
  ];

  private readonly string dir = Directory
    .CreateTempSubdirectory("mirror")
    .FullName;

  public void Dispose() => Directory.Delete(dir, recursive: true);

  private static string Faces() =>
    "{"
    + string.Join(
      ",",
      FaceNames.Select(f =>
        $"\"{f}\": {{\"texture\": \"#{f}\", \"uv\": [0.03, 0, 15.97, 3.5]}}"
      )
    )
    + "}";

  private static string Drawing =>
    $$"""
      {"textures": {"a": "game:a"},
       "elements": [{"name": "Root", "from": [1, 2, 3], "to": [5, 6, 9], "rotationOrigin": [2, 3, 4],
         "rotationX": 10, "rotationY": 20, "rotationZ": 30, "faces": {{Faces()}},
         "children": [{"name": "Child", "from": [0, 0, 1], "to": [1, 1, 2], "faces": {} }]}],
       "animations": [{"code": "turn", "keyframes": [{"frame": 0, "elements": {"Root": {
         "offsetX": 1, "offsetY": 2, "offsetZ": 3, "rotationX": 4, "rotationY": 5, "rotationZ": 6} } } ] } ] }
      """;

  private const string LayoutText = """
    {"schema": 1, "stages": [{"name": "bed", "elements": ["Root"]}],
     "cells": [{"at": [1, 2, 3], "collision": [{"box": [1, 2, 3, 4, 5, 6], "stage": "bed"}],
       "controls": [{"id": "wheel", "box": {"box": [0, 0, -4, 16, 16, 8]}}]}]}
    """;

  private (int Exit, string Error, string Target) Mirror(
    string kind,
    string text,
    params string[] options
  ) {
    string source = Path.Combine(dir, $"{Guid.NewGuid():N}.json");
    string target = Path.Combine(dir, $"{Guid.NewGuid():N}.json");
    File.WriteAllText(source, text);
    var error = new StringWriter();
    int exit = ShapeToolCli.Run(
      ["mirror", kind, source, target, .. options],
      new StringWriter(),
      error,
      name => name == "XDG_STATE_HOME" ? dir : null
    );
    return (exit, error.ToString(), target);
  }

  private JObject Mirrored(string kind, string text, params string[] options) {
    var (exit, error, target) = Mirror(kind, text, options);
    Assert.True(exit == 0, error);
    return JObject.Parse(File.ReadAllText(target));
  }

  private static void Same(string expected, JToken? actual) =>
    Assert.True(
      JToken.DeepEquals(JToken.Parse(expected), actual),
      $"expected {expected}, got {actual?.ToString(Newtonsoft.Json.Formatting.None)}"
    );

  [Fact]
  public void A_shape_is_reflected_across_z() {
    JObject shape = Mirrored("shape", Drawing);
    JToken root = shape["elements"]![0]!;
    Same("[1, 2, 7]", root["from"]);
    Same("[5, 6, 13]", root["to"]);
    Same("[2, 3, 12]", root["rotationOrigin"]);
    Same("-10", root["rotationX"]);
    Same("-20", root["rotationY"]);
    Same("30", root["rotationZ"]);
    JToken child = root["children"]![0]!;
    // The root is 6 deep on z, the frame of its child.
    Same("[0, 0, 4]", child["from"]);
    Same("[1, 1, 5]", child["to"]);
    Same("[0, 0, 6]", child["rotationOrigin"]);
    Same(
      """{"offsetX": 1, "offsetY": 2, "offsetZ": -3, "rotationX": -4, "rotationY": -5, "rotationZ": 6}""",
      shape["animations"]![0]!["keyframes"]![0]!["elements"]!["Root"]
    );
  }

  [Fact]
  public void Side_faces_change_places_along_the_plane_and_flip_u_and_up_and_down_flip_v() {
    JToken faces = Mirrored("shape", Drawing)["elements"]![0]!["faces"]!;
    Same(
      """{"texture": "#north", "uv": [15.97, 0, 0.03, 3.5]}""",
      faces["south"]
    );
    Same(
      """{"texture": "#south", "uv": [15.97, 0, 0.03, 3.5]}""",
      faces["north"]
    );
    Same(
      """{"texture": "#east", "uv": [15.97, 0, 0.03, 3.5]}""",
      faces["east"]
    );
    Same("""{"texture": "#up", "uv": [0.03, 3.5, 15.97, 0]}""", faces["up"]);
    Same(
      """{"texture": "#down", "uv": [0.03, 3.5, 15.97, 0]}""",
      faces["down"]
    );
  }

  [Fact]
  public void A_shape_is_reflected_across_x() {
    JObject shape = Mirrored("shape", Drawing, "--plane", "x");
    JToken root = shape["elements"]![0]!;
    Same("[11, 2, 3]", root["from"]);
    Same("[15, 6, 9]", root["to"]);
    Same("[14, 3, 4]", root["rotationOrigin"]);
    Same("10", root["rotationX"]);
    Same("-20", root["rotationY"]);
    Same("-30", root["rotationZ"]);
    Same("\"#east\"", root["faces"]!["west"]!["texture"]);
    Same("\"#north\"", root["faces"]!["north"]!["texture"]);
    Same(
      """{"offsetX": -1, "offsetY": 2, "offsetZ": 3, "rotationX": 4, "rotationY": -5, "rotationZ": -6}""",
      shape["animations"]![0]!["keyframes"]![0]!["elements"]!["Root"]
    );
  }

  [Theory]
  [InlineData("z")]
  [InlineData("x")]
  public void Mirrored_twice_a_shape_is_the_drawing(string plane) {
    JObject once = Mirrored("shape", Drawing, "--plane", plane);
    JObject twice = Mirrored("shape", once.ToString(), "--plane", plane);
    var drawing = JObject.Parse(Drawing);
    // The child gains the origin its absent one stood for.
    drawing["elements"]![0]!["children"]![0]!["rotationOrigin"] = new JArray(
      0,
      0,
      0
    );
    Assert.True(JToken.DeepEquals(drawing, twice), twice.ToString());
  }

  [Fact]
  public void A_layout_negates_its_cells_and_reflects_its_boxes() {
    JObject layout = Mirrored("layout", LayoutText);
    JToken cell = layout["cells"]![0]!;
    Same("[1, 2, -3]", cell["at"]);
    Same(
      """[{"box": [1, 2, 10, 4, 5, 13], "stage": "bed"}]""",
      cell["collision"]
    );
    Same("[0, 0, 8, 16, 16, 20]", cell["controls"]![0]!["box"]!["box"]);
    Same("""[{"name": "bed", "elements": ["Root"]}]""", layout["stages"]);
    Same(
      "[-1, 2, 3]",
      Mirrored("layout", LayoutText, "--plane", "x")["cells"]![0]!["at"]
    );
  }

  [Theory]
  [InlineData("x", "eu", "wu")]
  [InlineData("x", "nw", "ne")]
  [InlineData("z", "nu", "su")]
  [InlineData("z", "es", "ne")]
  public void A_layouts_face_letters_swap_sides(
    string plane,
    string drawn,
    string mirrored
  ) {
    string text = $$"""
      {"schema": 1, "cells": [{"at": [0, 0, 0], "attachFaces": "{{drawn}}"}]}
      """;
    Assert.Equal(
      mirrored,
      (string?)
        Mirrored("layout", text, "--plane", plane)["cells"]![0]!["attachFaces"]
    );
  }

  [Fact]
  public void A_layout_reflects_the_boxes_of_its_clip_moving_parts() {
    const string text = """
      {"moving": {"turret": {"source": "clip", "boxes": {
         "selection": [[10, 1, -13, 17, 15, 2], [0, 0, 0, 4, 4, 4]], "collision": [[-3, 0, 1, 5, 2, 3]]}},
         "bare": {"source": "clip"}},
       "cells": []}
      """;
    JToken moving = Mirrored("layout", text, "--plane", "x")["moving"]!;
    Same(
      """{"selection": [[-1, 1, -13, 6, 15, 2], [12, 0, 0, 16, 4, 4]], "collision": [[11, 0, 1, 19, 2, 3]]}""",
      moving["turret"]!["boxes"]
    );
    Same("""{"source": "clip"}""", moving["bare"]);
    Same(
      "[10, 1, 14, 17, 15, 29]",
      Mirrored("layout", text)["moving"]!["turret"]!["boxes"]!["selection"]![0]
    );
  }

  // Fails when a door's boxes are copied as they stand.
  [Fact]
  public void A_layouts_door_boxes_are_reflected() {
    string text = """
      {"cells": [{"at": [1, 0, 0], "doors": [{"control": "cover",
        "shut": [[2, 9, 3, 3, 22, 17]], "open": [[-2, -1, 1, 0, 13, 15]], "opening": []}]}]}
      """;
    Same(
      """
      {"at": [-1, 0, 0], "doors": [{"control": "cover",
        "shut": [[13, 9, 3, 14, 22, 17]], "open": [[16, -1, 1, 18, 13, 15]], "opening": []}]}
      """,
      Mirrored("layout", text, "--plane", "x")["cells"]![0]!
    );
  }

  [Theory]
  [InlineData(
    "layout",
    """{"moving": {"arm": {"source": "value"}}, "cells": []}""",
    "the moving part arm is not a clip part"
  )]
  public void A_file_with_parts_it_cannot_mirror_is_refused(
    string kind,
    string text,
    string message
  ) {
    var (exit, error, target) = Mirror(kind, text);
    Assert.Equal(1, exit);
    Assert.Contains(message, error);
    Assert.False(File.Exists(target));
  }

  // Fails when an element's attachment points are copied as they stand.
  [Fact]
  public void A_shape_with_attachment_points_is_refused() {
    var (exit, error, target) = Mirror(
      "shape",
      """{"elements": [{"name": "Arm", "from": [0, 0, 0], "to": [1, 1, 1], "attachmentpoints": []}]}"""
    );
    Assert.Equal(1, exit);
    Assert.Contains("attachmentpoints of Arm are not mirrored", error);
    Assert.False(File.Exists(target));
  }

  [Theory]
  [InlineData("block", "z", "shape or layout")]
  [InlineData("shape", "y", "--plane is z or x")]
  public void A_bad_kind_or_plane_is_a_usage_error(
    string kind,
    string plane,
    string message
  ) {
    var (exit, error, target) = Mirror(kind, Drawing, "--plane", plane);
    Assert.Equal(2, exit);
    Assert.Contains(message, error);
    Assert.False(File.Exists(target));
  }
}
