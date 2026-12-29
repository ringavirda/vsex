using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A declared group drawn hot, its mesh key and the load check of the declaration.</summary>
public class HeatShapeTests {
  // "Bath" is a point group over two parts, "Plate" is declared and sized, "Base" is undeclared.
  private const string Fixture = """
    { "elements": [
      { "name": "Bath", "from": [0, 0, 0], "to": [0, 0, 0],
        "faces": { "up": { "texture": "#iron", "glow": 9 } },
        "children": [
          { "name": "A", "from": [0, 0, 0], "to": [1, 1, 1],
            "faces": { "up": { "texture": "#iron", "glow": 255 } },
            "children": [ { "name": "Deep", "from": [0, 0, 0], "to": [1, 1, 1],
              "faces": { "up": { "texture": "#iron" } } } ] },
          { "name": "B", "from": [0, 0, 0], "to": [1, 1, 1],
            "faces": { "up": { "texture": "#iron" } } } ] },
      { "name": "Plate", "from": [0, 0, 0], "to": [1, 0, 1],
        "faces": { "up": { "texture": "#iron" } } },
      { "name": "Base", "from": [0, 0, 0], "to": [1, 1, 1],
        "faces": { "up": { "texture": "#iron", "glow": 7 } } }
    ] }
    """;

  private sealed class Heats(Dictionary<string, float> parts) : IGlowsWithHeat {
    public float? HeatOf(string path) =>
      parts.TryGetValue(path, out float heat) ? heat : null;
  }

  private static Shape Source() =>
    JsonConvert.DeserializeObject<Shape>(Fixture)!;

  private static Block Declaring(params string[] groups) =>
    new() {
      Code = new AssetLocation("test", "hot"),
      Attributes = new JsonObject(
        ExBlockDef.Create("test", "hot", "hot").HeatGlow(groups).ToJson()[
          "attributes"
        ]!
      ),
    };

  private static Shape Drawn(Shape shape, Block block, IGlowsWithHeat source) =>
    HeatShape.Read(shape, block, source).Heated(shape);

  private static ShapeElement At(Shape shape, string path) {
    string[] names = path.Split('/');
    ShapeElement el = shape.Elements.Single(e => e.Name == names[0]);
    foreach (string name in names.Skip(1))
      el = el.Children.Single(e => e.Name == name);
    return el;
  }

  private static ShapeElementFace Face(Shape shape, string path) =>
    At(shape, path).FacesResolved.Single(f => f != null);

  private static string Code(Shape shape, string path) =>
    Face(shape, path).Texture.TrimStart('#');

  // Fails under: the larger of the shape's glow and the curve's kept.
  [Fact]
  public void A_cold_declared_face_loses_the_shape_s_glow() {
    Shape drawn = Drawn(
      Source(),
      Declaring("Bath"),
      new Heats(new() { ["Bath/A"] = 20f })
    );

    Assert.Equal(0, Face(drawn, "Bath/A").Glow);
    Assert.Equal(0, Face(drawn, "Bath/B").Glow);
    Assert.Equal("iron", Code(drawn, "Bath/A"));
    Assert.Equal(7, Face(drawn, "Base").Glow);
  }

  // Fails under: a child's subtree left out, a part read by another's path, a sized group's own faces skipped or a
  // point group's drawn hot.
  [Fact]
  public void Each_part_glows_at_its_own_heat_with_its_subtree() {
    Shape drawn = Drawn(
      Source(),
      Declaring("Bath", "Plate"),
      new Heats(
        new() {
          ["Bath/*"] = 1200f,
          ["Bath/A"] = 710f,
          ["Plate/*"] = 1200f,
        }
      )
    );

    Assert.Equal(87, Face(drawn, "Bath/A").Glow);
    Assert.Equal(87, Face(drawn, "Bath/A/Deep").Glow);
    Assert.Equal("heat~4~iron", Code(drawn, "Bath/A/Deep"));
    Assert.Equal(0, Face(drawn, "Bath/B").Glow);
    Assert.Equal(255, Face(drawn, "Plate").Glow);
    Assert.Equal("heat~14~iron", Code(drawn, "Plate"));
    Assert.Equal(9, Face(drawn, "Bath").Glow);
    Assert.Equal("iron", Code(drawn, "Bath"));
  }

  // Fails under: "as": "fuel" not read, or every declared group taken for fuel.
  [Fact]
  public void A_fuel_group_draws_embers_from_870() {
    var block = new Block {
      Code = new AssetLocation("test", "hot"),
      Attributes = new JsonObject(
        JObject.Parse(
          """{ "heatGlow": { "groups": { "Bath": { "as": "fuel" }, "Plate": {} } } }"""
        )
      ),
    };
    Shape At900(float heat) =>
      Drawn(
        Source(),
        block,
        new Heats(new() { ["Bath/A"] = heat, ["Plate/*"] = heat })
      );
    string ember = HeatTextures.Embered("#iron").TrimStart('#');

    Assert.Equal(ember, Code(At900(900f), "Bath/A"));
    Assert.Equal(ember, Code(At900(900f), "Bath/A/Deep"));
    Assert.Equal("heat~8~iron", Code(At900(900f), "Plate"));
    Assert.Equal("heat~f6~iron", Code(At900(800f), "Bath/A"));
  }

  // Fails under: "as": "surface" or "surfaceTextures" not read, or a code the list lacks taken with the listed ones.
  [Theory]
  [InlineData("""{ "as": "surface" }""", "heat~s8~iron")]
  [InlineData("""{ "surfaceTextures": ["iron"] }""", "heat~s8~iron")]
  [InlineData("""{ "surfaceTextures": ["slag"] }""", "heat~8~iron")]
  [InlineData("{}", "heat~8~iron")]
  public void A_surface_group_or_texture_is_marked_apart_from_metal(
    string entry,
    string code
  ) {
    var block = new Block {
      Code = new AssetLocation("test", "hot"),
      Attributes = new JsonObject(
        JObject.Parse(
          """{ "heatGlow": { "groups": { "Bath": ENTRY } } }""".Replace(
            "ENTRY",
            entry
          )
        )
      ),
    };

    Shape drawn = Drawn(
      Source(),
      block,
      new Heats(new() { ["Bath/A"] = 900f })
    );

    Assert.Equal(code, Code(drawn, "Bath/A"));
    Assert.Equal(code, Code(drawn, "Bath/A/Deep"));
  }

  // Fails under: a surface's whole shape marked or keyed as metal, or heated under 550 C.
  [Fact]
  public void A_surface_heat_is_marked_and_keyed_apart_from_metal() {
    HeatShape surface = HeatShape.Surface(900f);

    Assert.Equal("8s", surface.Key);
    Assert.Equal("8", HeatShape.At(900f).Key);
    Assert.Equal("heat~s8~iron", Code(surface.Heated(Source()), "Plate"));
    Assert.Equal(
      "heat~8~iron",
      Code(HeatShape.At(900f).Heated(Source()), "Plate")
    );
    Assert.Equal("", HeatShape.Surface(500f).Key);
    Assert.Equal("", HeatShape.Surface(null).Key);
  }

  // Fails under: the face written in place.
  [Fact]
  public void Heated_leaves_the_source_shape_cold() {
    Shape source = Source();

    Drawn(source, Declaring("Bath"), new Heats(new() { ["Bath/A"] = 710f }));

    Assert.Equal(255, Face(source, "Bath/A").Glow);
    Assert.Equal("iron", Code(source, "Bath/A"));
    Assert.Equal("iron", Code(source, "Bath/A/Deep"));
  }

  // Fails under: the key without the bands, or a key that stays for a shape with nothing hot.
  [Fact]
  public void The_key_moves_with_the_band_and_is_empty_when_cold() {
    Block block = Declaring("Bath");
    string At(float heat) =>
      HeatShape
        .Read(Source(), block, new Heats(new() { ["Bath/A"] = heat }))
        .Key;

    Assert.Equal("", At(400f));
    Assert.Equal(At(705f), At(745f));
    Assert.NotEqual(At(710f), At(1300f));
  }

  // Fails under: Heated or Key asking the source again, or Read asking a part twice.
  [Fact]
  public void A_reading_is_taken_once() {
    var heats = new Dictionary<string, float> { ["Bath/A"] = 710f };
    var asked = new List<string>();
    var source = Substitute.For<IGlowsWithHeat>();
    source
      .HeatOf(Arg.Any<string>())
      .Returns(call => {
        asked.Add(call.Arg<string>());
        return heats.TryGetValue(call.Arg<string>(), out float heat)
          ? heat
          : null;
      });

    HeatShape read = HeatShape.Read(Source(), Declaring("Bath"), source);
    heats["Bath/A"] = 1200f;
    Shape drawn = read.Heated(Source());

    Assert.Equal("4,0", read.Key);
    Assert.Equal(87, Face(drawn, "Bath/A").Glow);
    Assert.Equal(["Bath/A", "Bath/B"], asked);
  }

  // Fails under: Read not handing the shown reading's band to the curve.
  [Fact]
  public void A_reading_holds_the_shown_bands_as_they_fall() {
    Block block = Declaring("Bath");
    HeatShape Read(float heat, HeatShape? shown) =>
      HeatShape.Read(
        Source(),
        block,
        new Heats(new() { ["Bath/A"] = heat }),
        shown
      );

    HeatShape hot = Read(1065f, null);

    Assert.Equal(hot.Key, Read(1013f, hot).Key);
    Assert.NotEqual(hot.Key, Read(980f, hot).Key);
    Assert.NotEqual(hot.Key, Read(1013f, null).Key);
  }

  // Fails under: one band laid on the top elements only, an undeclared element skipped, or the shown band dropped.
  [Fact]
  public void One_band_covers_a_whole_shape_and_is_held_as_it_falls() {
    HeatShape hot = HeatShape.At(1065f);
    Shape drawn = hot.Heated(Source());

    Assert.Equal("11", hot.Key);
    Assert.Equal(255, Face(drawn, "Base").Glow);
    Assert.Equal("heat~11~iron", Code(drawn, "Bath/A/Deep"));
    Assert.Equal("11", HeatShape.At(1013f, hot).Key);
    Assert.Equal("10", HeatShape.At(1013f).Key);

    HeatShape none = HeatShape.At(null, hot);
    Assert.Equal("", none.Key);
    Assert.Equal(0, Face(none.Heated(Source()), "Base").Glow);
    Assert.Equal("iron", Code(none.Heated(Source()), "Base"));
  }

  // Fails under: a groups list read as no declaration, or logged once a variant.
  [Fact]
  public void Groups_that_are_no_object_are_logged_once() {
    var logger = new RecordingLogger();
    var api = Substitute.For<ICoreAPI>();
    api.Logger.Returns(logger);
    Block Listed(string side) =>
      new() {
        Code = new AssetLocation("test", "hot-" + side),
        Attributes = new JsonObject(
          JObject.Parse("""{ "heatGlow": { "groups": ["Bath"] } }""")
        ),
      };
    api.World.Blocks.Returns([Listed("n"), Listed("s")]);
    logger.Expect(EnumLogType.Error, "heatGlow.groups must be an object");

    HeatGroups.Check(api);

    Assert.Single(logger.Errors);
  }

  // Fails under: the entity class not asked.
  [Theory]
  [InlineData(null, 1)]
  [InlineData("plain", 1)]
  [InlineData("unknown", 1)]
  [InlineData("glowing", 0)]
  public void A_declaring_block_whose_entity_cannot_answer_is_logged(
    string? entityClass,
    int errors
  ) {
    var logger = new RecordingLogger();
    var api = Substitute.For<ICoreAPI>();
    api.Logger.Returns(logger);
    api.ClassRegistry.GetBlockEntity("plain").Returns(typeof(BlockEntity));
    api.ClassRegistry.GetBlockEntity("glowing").Returns(typeof(Glowing));
    api.ClassRegistry.GetBlockEntity("unknown").Returns((System.Type)null!);
    Block block = Declaring("Bath");
    block.EntityClass = entityClass;
    api.World.Blocks.Returns([block, block]);
    if (errors > 0)
      logger.Expect(EnumLogType.Error, "no IGlowsWithHeat");

    HeatGroups.Check(api);

    Assert.Equal(errors, logger.Errors.Count());
  }

  private sealed class Glowing : BlockEntity, IGlowsWithHeat {
    public float? HeatOf(string path) => null;
  }

  // Fails under: the check never logging, logging once a block, or logging a group the shape has.
  [Theory]
  [InlineData("Bath", 0)]
  [InlineData("Pool", 1)]
  public void A_declared_group_the_shape_lacks_is_logged_once(
    string group,
    int errors
  ) {
    var api = Substitute.For<ICoreAPI>();
    var logger = new RecordingLogger();
    api.Logger.Returns(logger);
    var asset = Substitute.For<IAsset>();
    asset.Location.Returns(new AssetLocation("test:shapes/hot.json"));
    asset.ToText().Returns(Fixture);
    asset.ToObject<Shape>(Arg.Any<JsonSerializerSettings>()).Returns(Source());
    api.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>()).Returns(asset);
    Block Hot() {
      Block block = Declaring(group);
      block.Shape = new CompositeShape {
        Base = new AssetLocation("test", "hot"),
      };
      block.EntityClass = "glowing";
      return block;
    }
    api.ClassRegistry.GetBlockEntity("glowing").Returns(typeof(Glowing));
    api.World.Blocks.Returns([Hot(), Hot(), new Block()]);
    if (errors > 0)
      logger.Expect(EnumLogType.Error, "heatGlow declares the group");

    HeatGroups.Check(api);

    Assert.Equal(errors, logger.Errors.Count());
  }

  // Fails under: the attribute written elsewhere or without its groups.
  [Fact]
  public void HeatGlow_writes_the_groups_under_heatGlow() {
    JToken attributes = ExBlockDef
      .Create("test", "hot", "hot")
      .HeatGlow("Bath", "Boil")
      .ToJson()["attributes"]!;

    Assert.Equal(
      JObject.Parse("""{ "Bath": {}, "Boil": {} }"""),
      attributes["heatGlow"]!["groups"]
    );
  }
}
