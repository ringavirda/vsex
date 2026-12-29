using System;
using System.IO;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Ops.Assets;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Assets;

public sealed class ElementRenameTests : IDisposable {
  private const string Shape = "assets/demo/shapes/m.json";
  private const string Held = "assets/demo/shapes/held.json";
  private const string Layout = "assets/demo/layouts/m.json";
  private const string Surface = "assets/demo/surfaces/m.json";
  private const string Block = "assets/demo/blocktypes/m.json";

  private const string Body = """
    {
      "elements": [
        {
          "name": "Body",
          "from": [2.0, 1.0, 2.0],
          "to": [6.0, 3.0, 8.0],
          "faces": {},
          "children": [
            {
              "name": "Arm",
              "from": [1.0, 3.0, 1.0],
              "to": [2.0, 7.0, 2.0],
              "faces": {},
              "children": [
                { "name": "Tip", "from": [0.0, 4.0, 0.0], "to": [1.0, 5.0, 1.0], "faces": {} }
              ]
            },
            { "name": "Peg", "from": [3.0, 3.0, 1.0], "to": [4.0, 5.0, 2.0], "rotationX": 45.0, "faces": {} }
          ]
        },
        {
          "name": "Lid",
          "from": [0.0, 9.0, 0.0],
          "to": [2.0, 10.0, 2.0],
          "faces": {}
        }
      ],
      "animations": [{ "code": "a", "keyframes": [{ "frame": 0, "elements": { "Arm": {} } }] }]
    }

    """;

  private const string Stages = """
    {
      "schema": 1,
      "stages": [
        { "name": "a", "elements": ["Body", "-Body/Arm/*", "Lid"] },
        { "name": "b", "elements": ["Body/Arm/Tip", "Body/A*"] }
      ]
    }
    """;

  private const string Regions = """
    { "schema": 1, "regions": [{ "name": "r", "elements": ["Body/Arm/Tip"] }] }
    """;

  private const string BlockBody = """
    {
      "code": "m",
      "attributes": { "layout": "demo:m" },
      "shape": { "base": "demo:m", "selectiveElements": ["Body/Arm/*"] }
    }
    """;

  private readonly string _root = Path.Combine(
    Path.GetTempPath(),
    "asset-rename-" + Guid.NewGuid().ToString("N")
  );
  private string _out = "";
  private string _err = "";

  public ElementRenameTests() {
    Write("modinfo.json", "{\"modid\": \"demo\"}");
    Write("assets/demo/lang/en.json", "{}");
    Write(Shape, Body);
    Write(Layout, Stages);
    Write(Surface, Regions);
    Write(Block, BlockBody);
  }

  public void Dispose() => Directory.Delete(_root, true);

  // Mutations: references through the element are not followed; the sign or the /* is lost.
  [Fact]
  public void Rename_carries_the_references_through_the_element() {
    Ok("element", "rename", Shape, "Body", "Hull");

    Assert.Equal(Body.Replace("\"Body\"", "\"Hull\""), Read(Shape));
    Assert.Equal(Stages.Replace("Body", "Hull"), Read(Layout));
    Assert.Equal(Regions.Replace("Body", "Hull"), Read(Surface));
    Assert.Equal(BlockBody.Replace("Body", "Hull"), Read(Block));
    Assert.Contains($"changed  {Shape}  /elements/0/name  Body -> Hull", _out);
    Assert.Contains(
      $"changed  {Layout}  /stages/0/elements/1  -Body/Arm/* -> -Hull/Arm/*",
      _out
    );
  }

  // Mutation: the clip key is left.
  [Fact]
  public void Rename_takes_the_clip_key_along() {
    Write(Layout, Stages.Replace("\"Body/A*\"", "\"Lid\""));

    Ok("element", "rename", Shape, "Arm", "Rod");

    Assert.Equal(
      Body.Replace("\"name\": \"Arm\"", "\"name\": \"Rod\"")
        .Replace("{ \"Arm\": {} }", "{ \"Rod\": {} }"),
      Read(Shape)
    );
    Assert.Contains("\"Body/Rod/Tip\"", Read(Surface));
  }

  // Mutation: a wildcard that stops naming the element is left as it is.
  [Fact]
  public void Rename_refuses_a_wildcard_it_would_leave_behind() =>
    Refused(
      "Body/A* cannot be rewritten",
      "element",
      "rename",
      Shape,
      "Arm",
      "Rod"
    );

  // Mutation: the leaf clash is not refused.
  [Fact]
  public void Rename_refuses_a_leaf_a_clip_cannot_tell_apart() {
    Write(Shape, Body.Replace("\"name\": \"Tip\"", "\"name\": \"Lid\""));

    Refused(
      "and these share one: Body/Arm, Body/Arm/Lid, Lid",
      "element",
      "rename",
      Shape,
      "Body/Arm",
      "Lid"
    );
  }

  // Mutation: a sibling's name is taken.
  [Fact]
  public void Rename_refuses_the_name_of_a_sibling() =>
    Refused(
      "a sibling is already named Lid",
      "element",
      "rename",
      Shape,
      "Body",
      "Lid"
    );

  // Mutation: the same name is written again, or refused as a sibling's.
  [Fact]
  public void Rename_to_the_same_name_changes_nothing() {
    Ok("element", "rename", Shape, "Lid", "Lid");

    Assert.Contains("nothing to change", _out);
  }

  // Mutation: the check of the name is dropped.
  [Theory]
  [InlineData("a/b")]
  [InlineData("a*")]
  [InlineData("-a")]
  [InlineData("")]
  public void Rename_refuses_what_is_no_name(string name) {
    Assert.Equal(2, Run("element", "rename", Shape, "Lid", name));
    Assert.Equal(Body, Read(Shape));
  }

  // Mutations: a layout shared by two shapes is rewritten under one; --with leaves the other.
  [Fact]
  public void Rename_of_a_shared_layout_takes_the_other_shape_too() {
    Write(Held, Body);
    Write(
      Block,
      BlockBody.Replace(
        "\"shape\"",
        "\"shapeInventory\": { \"base\": \"demo:held\" },\n  \"shape\""
      )
    );

    Refused(
      $"{Layout}: also draws on demo:held, which has Body",
      "element",
      "rename",
      Shape,
      "Body",
      "Hull"
    );
    Assert.Equal(Body, Read(Held));

    Ok("element", "rename", Shape, "Body", "Hull", "--with", Held);

    Assert.Equal(Body.Replace("\"Body\"", "\"Hull\""), Read(Held));
    Assert.Equal(Read(Held), Read(Shape));
    Assert.Equal(Stages.Replace("Body", "Hull"), Read(Layout));
  }

  // Mutations: a C# literal does not refuse; a leaf that two shapes use refuses.
  [Fact]
  public void Rename_refuses_on_a_literal_of_the_path() {
    const string code =
      "class A { string P = \"Body/Arm/*\"; string L = \"Arm\"; }\n";
    Write("src/A.cs", code);
    Write(Held, "{ \"elements\": [{ \"name\": \"Arm\" }] }");
    Write(Layout, Stages.Replace("\"Body/A*\"", "\"Lid\""));

    Refused(
      "src/A.cs:1: C# names what this takes away",
      "element",
      "rename",
      Shape,
      "Arm",
      "Rod"
    );
    Ok("element", "rename", Shape, "Arm", "Rod", "--code-seen");

    Assert.Contains("see  src/A.cs:1", _out);
    Assert.Equal(code, Read("src/A.cs"));
  }

  // Mutation: a leaf that several shapes use refuses.
  [Fact]
  public void Rename_only_lists_a_leaf_that_two_shapes_use() {
    Write("src/A.cs", "class A { string L = \"Arm\"; }\n");
    Write(Held, "{ \"elements\": [{ \"name\": \"Arm\" }] }");
    Write(Layout, Stages.Replace("\"Body/A*\"", "\"Lid\""));

    Ok("element", "rename", Shape, "Arm", "Rod");

    Assert.Contains("see  src/A.cs:1", _out);
  }

  // Mutation: a made file is written.
  [Fact]
  public void Rename_leaves_a_made_blocktype_and_names_what_makes_it() {
    Write(
      "m.csproj",
      "<Project><ExpandProviderDefinitions>true</ExpandProviderDefinitions></Project>"
    );

    Ok("element", "rename", Shape, "Body", "Hull");

    Assert.Equal(BlockBody, Read(Block));
    Assert.Contains($"built  {Block}  written by the build", _out);
  }

  // Mutation: a job or catalogue string that spells the leaf is not listed.
  [Fact]
  public void Rename_lists_a_catalogue_string_that_spells_the_leaf() {
    Write("assets/demo/config/kit/things.json", "{ \"thing\": \"Lid\" }");

    Ok("element", "rename", Shape, "Lid", "Cap");

    Assert.Contains("see  assets/demo/config/kit/things.json:1", _out);
  }

  // Mutation: a --with shape without the element is passed over.
  [Fact]
  public void Rename_wants_the_element_in_a_with_shape() {
    Write(Held, "{ \"elements\": [{ \"name\": \"Lid\" }] }");

    Assert.Equal(
      2,
      Run("element", "rename", Shape, "Body", "Hull", "--with", Held)
    );
    Assert.Contains("no one element at Body", _err);
    Assert.Equal(Body, Read(Shape));
  }

  // Mutation: a made --with shape is written.
  [Fact]
  public void Rename_refuses_a_made_with_shape() {
    Write(Held, Body);
    Write("castings/runtime-provenance.jsonl", "{\"path\": \"held.json\"}\n");

    Refused(
      $"{Held}: made by the casting generator",
      "element",
      "rename",
      Shape,
      "Body",
      "Hull",
      "--with",
      Held
    );
  }

  // Mutation: a --with shape keeps its parent.
  [Fact]
  public void Reparent_takes_a_with_shape_along() {
    Write(Held, Body);
    Write(Layout, Stages.Replace("\"Body/A*\"", "\"Lid\""));

    Ok("element", "reparent", Shape, "Body/Arm", "Lid", $"--with={Held}");

    Assert.Equal(Read(Shape), Read(Held));
    Assert.NotEqual(Body, Read(Held));
  }

  // Mutation: only the shapes a rewritten reference resolves in are asked for the element.
  [Fact]
  public void Rename_refuses_a_shared_layout_whose_other_shape_it_does_not_name() {
    Write(Held, "{ \"elements\": [{ \"name\": \"Body\" }] }");
    Write(
      Layout,
      Stages
        .Replace("\"Body\", \"-Body/Arm/*\", ", "")
        .Replace("\"Body/A*\"", "\"Lid\"")
    );
    Write(
      Block,
      BlockBody.Replace(
        "\"shape\"",
        "\"shapeInventory\": { \"base\": \"demo:held\" },\n  \"shape\""
      )
    );

    Refused(
      $"{Layout}: also draws on demo:held, which has Body",
      "element",
      "rename",
      Shape,
      "Body",
      "Hull"
    );
  }

  // Mutation: a --with shape of another mod is written.
  [Fact]
  public void Rename_refuses_a_with_shape_of_another_mod() {
    const string other = "other/assets/other/shapes/m.json";
    Write("other/modinfo.json", "{\"modid\": \"other\"}");
    Write(other, Body);

    Refused(
      $"{other}: not in the mod of {Shape}",
      "element",
      "rename",
      Shape,
      "Body",
      "Hull",
      "--with",
      other
    );
    Assert.Equal(Body, Read(other));
  }

  // Mutation: a shape named twice is renamed twice.
  [Fact]
  public void Rename_takes_a_shape_named_twice_once() {
    Ok("element", "rename", Shape, "Body", "Hull", "--with", Shape);

    Assert.Equal(Body.Replace("\"Body\"", "\"Hull\""), Read(Shape));
  }

  // Mutation: a shared leaf that no clip names refuses.
  [Fact]
  public void Rename_takes_a_shared_leaf_that_no_clip_names() {
    Write(Shape, Body.Replace("\"name\": \"Tip\"", "\"name\": \"Lid\""));
    Write(Layout, Stages.Replace("\"Body/Arm/Tip\"", "\"Body/Arm/Lid\""));
    Write(Surface, Regions.Replace("Tip", "Lid"));

    Ok("element", "rename", Shape, "Body/Arm/Lid", "Knob");

    Assert.Contains("\"Body/Arm/Knob\"", Read(Surface));
  }

  [Fact]
  public void Rename_writes_nothing_on_a_dry_run() {
    Ok("element", "rename", Shape, "Body", "Hull", "--dry-run");

    Assert.Contains("Body -> Hull", _out);
    Assert.Equal(Body, Read(Shape));
    Assert.Equal(Stages, Read(Layout));
  }

  [Fact]
  public void Rename_refuses_a_shape_in_no_mod() {
    string outside = _root + ".json";
    File.WriteAllText(outside, Body);
    try {
      Assert.Equal(1, Run("element", "rename", outside, "Body", "Hull"));
      Assert.Contains("not in a mod", _err);
      Assert.Equal(Body, File.ReadAllText(outside));
    } finally {
      File.Delete(outside);
    }
  }

  // Mutations: the corners are not shifted; the parent's pointer is not moved up past the
  // element taken out; the references keep the old path.
  [Fact]
  public void Reparent_keeps_the_element_where_it_stands() {
    Write(Layout, Stages.Replace("\"Body/A*\"", "\"Lid\""));
    Box before = World("Body/Arm/Tip"),
      peg = World("Body/Peg");

    Ok("element", "reparent", Shape, "Body/Arm", "Lid");

    Box after = World("Lid/Arm/Tip");
    Assert.Equal(before.Lo.X, after.Lo.X, 6);
    Assert.Equal(before.Lo.Y, after.Lo.Y, 6);
    Assert.Equal(before.Lo.Z, after.Lo.Z, 6);
    Assert.Contains("\"from\": [3.0, -5.0, 3.0]", Read(Shape));
    Assert.Contains("\"-Lid/Arm/*\"", Read(Layout));
    Assert.Contains("\"Lid/Arm/Tip\"", Read(Surface));
    Assert.Contains("\"Lid/Arm/*\"", Read(Block));

    // A root element into the one after it, and out again.
    Ok("element", "reparent", Shape, "Lid/Arm", "/");
    Box root = World("Arm/Tip");
    Assert.Equal(before.Lo.Y, root.Lo.Y, 6);
    Ok("element", "reparent", Shape, "Body", "Lid");
    Assert.Equal(before.Lo.Y, World("Arm/Tip").Lo.Y, 6);
    Assert.Equal(peg.Lo.Y, World("Lid/Body/Peg").Lo.Y, 6);
  }

  // Mutations: a rotated ancestor is passed over; an element goes under itself; a sibling's
  // name is taken.
  [Theory]
  [InlineData("Tip", "Peg", "Peg is rotated or scaled")]
  [InlineData("Body", "Arm", "is Body or below it")]
  [InlineData("Body/Arm/Tip", "Body", "a sibling is already named Arm")]
  public void Reparent_refuses(string element, string parent, string reason) {
    if (element.EndsWith("/Tip", StringComparison.Ordinal)) {
      Write(Shape, Body.Replace("\"name\": \"Tip\"", "\"name\": \"Arm\""));
      element = "Body/Arm/Arm";
    }

    Refused(reason, "element", "reparent", Shape, element, parent);
  }

  [Fact]
  public void Reparent_to_the_same_parent_changes_nothing() {
    Ok("element", "reparent", Shape, "Arm", "Body");

    Assert.Contains("nothing to change", _out);
  }

  private Box World(string path) =>
    WorldBox.Of(Reader.ReadFile(Path.Combine(_root, Shape)), path);

  private void Write(string path, string text) {
    string full = Path.Combine(_root, path);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    File.WriteAllText(full, text);
  }

  private string Read(string path) =>
    File.ReadAllText(Path.Combine(_root, path));

  private int Run(params string[] args) {
    var output = new StringWriter();
    var error = new StringWriter();
    int code = AssetCli.Run(args, output, error, null, _root);
    _out = output.ToString();
    _err = error.ToString();
    return code;
  }

  private void Ok(params string[] args) => Assert.True(Run(args) == 0, _err);

  private void Refused(string reason, params string[] args) {
    string shape = Read(Shape),
      layout = Read(Layout);
    Assert.Equal(1, Run(args));
    Assert.Contains(reason, _err);
    Assert.Equal(shape, Read(Shape));
    Assert.Equal(layout, Read(Layout));
  }
}
