using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Ops.Assets;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Assets;

public sealed class ElementVerbTests : IDisposable {
  private const string Shape = "assets/demo/shapes/m.json";
  private const string Layout = "assets/demo/layouts/m.json";

  private const string Body = """
    {
    	"textureWidth": 16,
    	"textureHeight": 16,
    	"textures": {
    		"iron": "game:block/metal/iron"
    	},
    	"elements": [
    		{
    			"name": "Body",
    			"from": [2.0, 0.0, 2.0],
    			"to": [6.0, 3.0, 8.0],
    			"rotationOrigin": [2, 0, 2],
    			"shade": false,
    			"faces": {
    				"north": { "texture": "#iron", "uv": [1.0, 2.0, 5.0, 5.0] },
    				"east": { "texture": "#iron", "uv": [9.0, 2.0, 3.0, 5.0] },
    				"up": { "texture": "#iron", "uv": [0.0, 0.0, 6.0, 4.0], "rotation": 90 },
    				"down": { "texture": "#iron", "uv": [0.0, 0.0, 16.0, 16.0] }
    			},
    			"children": [
    				{ "name": "Arm", "from": [1.0, 3.0, 1.0], "to": [2.0, 7.0, 2.0], "faces": {} },
    				{ "name": "Lever", "from": [2.0, 3.0, 1.0], "to": [3.0, 8.0, 2.0], "rotationOrigin": [2.0, 3.0, 1.0], "rotationZ": 30.0, "faces": {} },
    				{ "name": "Loose", "from": [3.0, 3.0, 1.0], "to": [4.0, 5.0, 2.0], "rotationX": 45.0, "faces": {} }
    			]
    		},
    		{
    			"name": "Lid",
    			"from": [0.0, 9.0, 0.0],
    			"to": [2.0, 10.0, 2.0],
    			"faces": {},
    			"children": []
    		}
    	],
    	"animations": [{ "code": "a", "keyframes": [{ "frame": 0, "elements": { "Lever": {} } }] }]
    }

    """;

  private readonly string _root = Path.Combine(
    Path.GetTempPath(),
    "asset-element-" + Guid.NewGuid().ToString("N")
  );
  private string _out = "";
  private string _err = "";

  public ElementVerbTests() {
    Write("modinfo.json", "{\"modid\": \"demo\"}");
    Write("assets/demo/lang/en.json", "{}");
    Write(Shape, Body);
  }

  public void Dispose() => Directory.Delete(_root, true);

  private void Write(string relative, string text) {
    string path = Path.Combine(_root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
  }

  private string Read() => File.ReadAllText(Path.Combine(_root, Shape));

  private int Run(params string[] args) {
    var output = new StringWriter { NewLine = "\n" };
    var error = new StringWriter { NewLine = "\n" };
    int code = AssetCli.Run(args, output, error, null, _root);
    _out = output.ToString();
    _err = error.ToString();
    return code;
  }

  private void Ok(params string[] args) =>
    Assert.True(Run(args) == 0, _err + _out);

  private void Refused(string reason, params string[] args) {
    string before = Read();
    Assert.Equal(1, Run(args));
    Assert.Contains(reason, _err);
    Assert.Equal(before, Read());
  }

  // Mutation: a shifted number is printed in its shortest form.
  [Fact]
  public void Move_shifts_the_corners_and_the_origin_only() {
    Ok("element", "move", Shape, "Body", "--by", "1,0,-0.5");

    Assert.Equal(
      Body.Replace("[2.0, 0.0, 2.0]", "[3.0, 0.0, 1.5]")
        .Replace("[6.0, 3.0, 8.0]", "[7.0, 3.0, 7.5]")
        .Replace("[2, 0, 2]", "[3, 0, 1.5]"),
      Read()
    );
    Assert.Contains(
      $"changed  {Shape}  /elements/0/from  [2.0, 0.0, 2.0] -> [3.0, 0.0, 1.5]",
      _out
    );
    Assert.EndsWith("vsshape check, exmod render\n", _out);
  }

  // Mutation: the new origin is written on the line of `to`.
  [Fact]
  public void A_new_origin_takes_a_line_where_the_members_have_one_each() {
    Write(
      Shape,
      """
      {
        "elements": [
          {
            "name": "Body",
            "from": [2, 0, 2],
            "to": [6, 3, 8],
            "faces": {},
            "children": [
              {
                "name": "Loose",
                "from": [3, 3, 1],
                "to": [4, 5, 2],
                "rotationX": 45,
                "faces": {}
              }
            ]
          }
        ]
      }

      """
    );

    Ok("element", "size", Shape, "Body", "--from", "1,0,2", "--to", "6,3,8");

    Assert.Contains(
      """
                "to": [5, 5, 2],
                "rotationOrigin": [1, 0, 0],
                "rotationX": 45,
      """,
      Read()
    );

    Ok("element", "reparent", Shape, "Body/Loose", "/");

    Assert.DoesNotContain("], \"rotationOrigin\"", Read());
  }

  // Mutation: an element and its descendant are both moved.
  [Fact]
  public void Move_refuses_an_element_with_its_descendant() =>
    Refused(
      "Body/Arm is below Body",
      "element",
      "move",
      Shape,
      "Arm",
      "Body",
      "--by",
      "1,0,0"
    );

  // Mutations: the sign of a mirrored span is lost; the swap of a turned face is lost; a face
  // that is not one to one is followed.
  [Fact]
  public void Size_follows_the_uv_of_faces_drawn_at_their_size() {
    Ok("element", "size", Shape, "Body", "--from", "2,0,2", "--to", "7,4,9");

    string now = Read();
    // North: x 5, y 4.
    Assert.Contains("\"uv\": [1.0, 2.0, 6.0, 6.0]", now);
    // East, mirrored: z 7, y 4.
    Assert.Contains("\"uv\": [9.0, 2.0, 2.0, 6.0]", now);
    // Up, turned: u is z 7, v is x 5.
    Assert.Contains("\"uv\": [0.0, 0.0, 7.0, 5.0], \"rotation\": 90", now);
    Assert.Contains("\"uv\": [0.0, 0.0, 16.0, 16.0]", now);
    Assert.Contains("uv kept  Body/down", _out);
    Assert.DoesNotContain("children shifted", _out);
  }

  // Mutation: a followed uv is not slid back into the texture.
  [Fact]
  public void Size_slides_a_uv_back_into_the_texture() {
    Ok("element", "size", Shape, "Body", "--from", "2,0,2", "--to", "6,3,16");

    // East, mirrored from u 9: 14 wide would end at -5.
    Assert.Contains("\"uv\": [14.0, 2.0, 0.0, 5.0]", Read());
  }

  // Mutation: a uv larger than the texture is written.
  [Fact]
  public void Size_refuses_a_uv_larger_than_the_texture() =>
    Refused(
      "vsshape uvunroll",
      "element",
      "size",
      Shape,
      "Body",
      "--from",
      "0,0,0",
      "--to",
      "17,3,6"
    );

  // Mutation: --uv keep follows.
  [Fact]
  public void Size_keeps_the_uv_when_told() {
    Ok(
      "element",
      "size",
      Shape,
      "Body",
      "--from",
      "2,0,2",
      "--to",
      "7,4,9",
      "--uv",
      "keep"
    );

    Assert.Contains("\"uv\": [1.0, 2.0, 5.0, 5.0]", Read());
    Assert.DoesNotContain("uv kept", _out);
  }

  // Mutations: the children are not shifted; a turned child without an origin gets none.
  [Fact]
  public void Size_leaves_the_children_where_they_were() {
    Box[] before = World();

    Ok("element", "size", Shape, "Body", "--from", "1,-1,4", "--to", "7,5,9");

    Box[] after = World();
    for (int i = 0; i < before.Length; i++) {
      Assert.Equal(before[i].Lo.X, after[i].Lo.X, 6);
      Assert.Equal(before[i].Lo.Y, after[i].Lo.Y, 6);
      Assert.Equal(before[i].Lo.Z, after[i].Lo.Z, 6);
      Assert.Equal(before[i].Hi.Y, after[i].Hi.Y, 6);
      Assert.Equal(before[i].Hi.Z, after[i].Hi.Z, 6);
    }
    Assert.Contains("3 children shifted", _out);
    Assert.Contains("\"from\": [2.0, 4.0, -1.0]", Read());
  }

  private Box[] World() {
    var shape = Reader.ReadFile(Path.Combine(_root, Shape));
    return
    [
      WorldBox.Of(shape, "Body/Arm"),
      WorldBox.Of(shape, "Body/Lever"),
      WorldBox.Of(shape, "Body/Loose"),
    ];
  }

  // Mutations: the copy keeps children or rotation; the uv is not sized.
  [Fact]
  public void Add_copies_faces_and_flags_at_the_new_size() {
    Ok(
      "element",
      "add",
      Shape,
      "/",
      "Cap",
      "--from",
      "0,0,0",
      "--to",
      "5,2,7",
      "--like",
      "Body"
    );

    Assert.Contains(
      """
      		},
      		{
      			"name": "Cap",
      			"from": [0.0, 0.0, 0.0],
      			"to": [5.0, 2.0, 7.0],
      			"shade": false,
      			"faces": {
      				"north": { "texture": "#iron", "uv": [1.0, 2.0, 6.0, 4.0] },
      				"east": { "texture": "#iron", "uv": [9.0, 2.0, 2.0, 4.0] },
      				"up": { "texture": "#iron", "uv": [0.0, 0.0, 7.0, 5.0], "rotation": 90 },
      				"down": { "texture": "#iron", "uv": [0.0, 0.0, 16.0, 16.0] }
      			}
      		}
      	],
      """,
      Read()
    );
    Assert.Contains("uv kept  Cap/down", _out);
    Assert.Contains("/elements/2  none -> Cap", _out);
  }

  // Mutations: an array is written inline where none or an empty one stood; the element is not
  // the last.
  [Theory]
  [InlineData(
    "Arm",
    "Body/Arm/New",
    "\"faces\": {}, \"children\": [\n\t\t\t\t\t{\n\t\t\t\t\t\t\"name\": \"New\","
  )]
  [InlineData(
    "Lid",
    "Lid/New",
    "\"children\": [\n\t\t\t\t{\n\t\t\t\t\t\"name\": \"New\","
  )]
  [InlineData(
    "Body",
    "Body/New",
    "\"faces\": {} },\n\t\t\t\t{\n\t\t\t\t\t\"name\": \"New\","
  )]
  public void Add_puts_the_element_last_below_its_parent(
    string parent,
    string path,
    string written
  ) {
    Ok(
      "element",
      "add",
      Shape,
      parent,
      "New",
      "--from",
      "0,0,0",
      "--to",
      "1,1,1",
      "--like",
      "Body"
    );

    Assert.Contains(written, Read());
    Assert.Contains(path, Paths());
  }

  // Mutation: a sibling's name is taken.
  [Fact]
  public void Add_refuses_a_name_a_sibling_has() =>
    Refused(
      "already named Arm",
      "element",
      "add",
      Shape,
      "Body",
      "Arm",
      "--from",
      "0,0,0",
      "--to",
      "1,1,1",
      "--like",
      "Lid"
    );

  private void Stage() {
    Write(Layout, "{ \"stages\": [{ \"elements\": [\"Body/Arm\"] }] }");
    Write(
      "assets/demo/blocktypes/m.json",
      "{ \"code\": \"m\", \"attributes\": { \"layout\": \"demo:m\" }, "
        + "\"shape\": { \"base\": \"demo:m\" } }"
    );
  }

  // Mutation: only the removed element itself is looked up.
  [Theory]
  [InlineData("Arm")]
  [InlineData("Body")]
  public void Remove_refuses_a_stage_element_and_its_parent(string element) {
    Stage();
    Refused(
      $"{Layout}:1: names what is removed",
      "element",
      "remove",
      Shape,
      element
    );
  }

  // Mutation: selectiveElements are not looked up.
  [Fact]
  public void Remove_refuses_a_selected_element() {
    Write(
      "assets/demo/blocktypes/m.json",
      "{ \"code\": \"m\", \"shape\": { \"base\": \"demo:m\", "
        + "\"selectiveElements\": [\"Lid/*\"] } }"
    );
    Refused("names what is removed", "element", "remove", Shape, "Lid");
  }

  // Mutation: the shape's own clips are not looked at.
  [Fact]
  public void Remove_refuses_an_element_a_clip_keys() =>
    Refused("a clip names Lever", "element", "remove", Shape, "Body");

  // Mutation: --code-seen is not asked for.
  [Fact]
  public void Remove_takes_the_element_once_code_is_seen() {
    Write("src/M.cs", "class M { string Part = \"Arm\"; }\n");
    Refused("C# names Arm", "element", "remove", Shape, "Arm");

    Ok("element", "remove", Shape, "Arm", "--code-seen");

    Assert.Equal(
      Body.Replace(
        "\t\t\t\t{ \"name\": \"Arm\", \"from\": [1.0, 3.0, 1.0], \"to\": [2.0, 7.0, 2.0], \"faces\": {} },\n",
        ""
      ),
      Read()
    );
    Assert.Contains("see  src/M.cs:1", _out);
    Assert.Contains("/elements/0/children/0  Arm -> none", _out);
  }

  // Mutation: the elements are taken first to last.
  [Fact]
  public void Remove_takes_several_at_once() {
    Ok(
      "element",
      "add",
      Shape,
      "Lid",
      "Knob",
      "--from",
      "0,0,0",
      "--to",
      "1,1,1",
      "--like",
      "Arm"
    );

    Ok("element", "remove", Shape, "Arm", "Loose", "Knob", "Lid");

    Assert.Equal(["Body", "Body/Lever"], Paths());
  }

  // Mutation: a shape outside any mod is refused, or its clips are not looked at.
  [Fact]
  public void A_shape_in_no_mod_is_edited() {
    string outside = _root + "-drawing.json";
    File.WriteAllText(outside, Body);
    try {
      Ok("element", "remove", outside, "Arm");
      Assert.Contains("not in a mod: dependents not looked for", _out);
      Assert.Equal(1, Run("element", "remove", outside, "Lever"));
      Assert.Contains("a clip names Lever", _err);
    } finally {
      File.Delete(outside);
    }
  }

  // Mutation: the check of the named row is out.
  [Theory]
  [InlineData(
    "--to is below --from",
    "element size m Lid --from 1,0,0 --to 0,1,1"
  )]
  [InlineData(
    "--uv is follow or keep",
    "element size m Lid --from 0,0,0 --to 1,1,1 --uv stretch"
  )]
  [InlineData("takes x,y,z", "element move m Lid --by 1,2")]
  [InlineData(
    "not an element name",
    "element add m / a/b --from 0,0,0 --to 1,1,1 --like Lid"
  )]
  [InlineData("missing --like", "element add m / Cap --from 0,0,0 --to 1,1,1")]
  [InlineData("no element Gone", "element remove m Gone")]
  [InlineData("missing ELEMENT", "element move m --by 1,0,0")]
  [InlineData("no face top", "texture faces m Lid --key iron --faces top")]
  [InlineData("--size takes WxH", "texture set m brass game:brass --size 16")]
  [InlineData(
    "not a shape",
    "element move assets/demo/lang/en.json Lid --by 1,0,0"
  )]
  public void Wrong_usage_writes_nothing(string reason, string line) {
    string[] args = [.. line.Split(' ').Select(a => a == "m" ? Shape : a)];

    Assert.Equal(2, Run(args));

    Assert.Contains(reason, _err);
    Assert.Equal(Body, Read());
  }

  // Mutation: an element without corners is resized as if it had them.
  [Fact]
  public void Size_refuses_an_element_without_corners() {
    Write(Shape, "{ \"elements\": [{ \"name\": \"Bare\" }] }");
    Refused(
      "Bare has no from",
      "element",
      "size",
      Shape,
      "Bare",
      "--from",
      "0,0,0",
      "--to",
      "1,1,1"
    );
  }

  // Mutations: a value already there is written again; a missing table is not made.
  [Fact]
  public void Texture_set_replaces_a_key_and_makes_a_missing_table() {
    Ok("texture", "set", Shape, "iron", "game:block/metal/steel");
    Assert.Contains("\"iron\": \"game:block/metal/steel\"", Read());
    Ok("texture", "set", Shape, "iron", "game:block/metal/steel");
    Assert.Contains("nothing to change", _out);

    Write(
      Shape,
      "{ \"textureSizes\": { \"iron\": [ 32, 16 ] }, \"textures\": "
        + "{ \"iron\": \"game:iron\" }, \"elements\": [] }"
    );
    Ok("texture", "set", Shape, "iron", "game:iron", "--size", "32x16");
    Assert.Contains("nothing to change", _out);

    Write(Shape, "{\n  \"elements\": []\n}\n");
    Ok("texture", "set", Shape, "iron", "game:block/metal/steel");
    Assert.Contains("\"textures\": ", Read());
  }

  private string[] Paths() =>
    [
      .. ExpandedLib
        .Assets.ShapeElements.Of(
          ExpandedLib.Assets.PositionedJson.Parse(Read())
        )
        .Select(e => e.Path),
    ];

  // Mutation: the made file guard is out.
  [Fact]
  public void A_cast_shape_is_refused() {
    Write("castings/runtime-provenance.jsonl", "{\"path\": \"m.json\"}\n");
    Refused(
      "made by the casting generator",
      "element",
      "move",
      Shape,
      "Lid",
      "--by",
      "1,0,0"
    );
  }

  // Mutation: --dry-run writes.
  [Fact]
  public void A_dry_run_writes_nothing() {
    Ok("element", "move", Shape, "Lid", "--by", "1,0,0", "--dry-run");

    Assert.Contains("[1.0, 9.0, 0.0]", _out);
    Assert.Equal(Body, Read());
  }

  // Mutation: an own texture without a file is accepted.
  [Fact]
  public void Texture_set_wants_the_file_of_an_own_texture() {
    Refused(
      "no texture demo:block/brass",
      "texture",
      "set",
      Shape,
      "brass",
      "demo:block/brass"
    );
    Write("assets/demo/textures/block/brass.png", "");

    Ok("texture", "set", Shape, "brass", "demo:block/brass", "--size", "32x16");

    Assert.Contains(
      "\"iron\": \"game:block/metal/iron\",\n\t\t\"brass\": \"demo:block/brass\"",
      Read()
    );
    Assert.Contains("\"textureSizes\": ", Read());
    Assert.Contains("[32, 16]", _out.Replace("\n", "").Replace("\t", ""));
  }

  // Mutations: --faces or --below is dropped; a key outside the table is accepted.
  [Fact]
  public void Texture_faces_repaints_the_named_faces() {
    Refused("no brass", "texture", "faces", Shape, "Body", "--key", "brass");
    Ok("texture", "set", Shape, "brass", "game:block/metal/brass");

    Ok(
      "texture",
      "faces",
      Shape,
      "Body",
      "--key",
      "brass",
      "--faces",
      "north,up"
    );

    string now = Read();
    Assert.Contains("\"north\": { \"texture\": \"#brass\"", now);
    Assert.Contains("\"up\": { \"texture\": \"#brass\"", now);
    Assert.Contains("\"east\": { \"texture\": \"#iron\"", now);

    Ok(
      "element",
      "add",
      Shape,
      "Lid",
      "Knob",
      "--from",
      "0,0,0",
      "--to",
      "4,3,6",
      "--like",
      "Body"
    );
    Ok("texture", "faces", Shape, "Lid", "--key", "iron");
    Assert.Contains("nothing to change", _out);
    Ok("texture", "faces", Shape, "Lid", "--key", "brass", "--below");
    Assert.Contains("/elements/1/children/0/faces/east/texture", _out);
  }
}
