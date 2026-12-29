using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The heat law against one planted source file and one planted asset tree a finding, each
/// with its clean twin and each found by that finding alone.</summary>
public sealed class HeatLawTests : IDisposable {
  private readonly string _root = Directory
    .CreateTempSubdirectory("heatlaw")
    .FullName;

  public void Dispose() => Directory.Delete(_root, true);

  private string Write(string path, string text) {
    string file = Path.Combine(_root, path);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllText(file, text);
    return file;
  }

  private string[] Source(string body, string path = "Planted.cs") =>
    [Write(path, "class Planted {\n" + body + "\n}\n")];

  private string Blocktype(string attributes = "{}", string textures = "{}") {
    Write(
      "assets/blocktypes/oven.json",
      "{ code: 'oven', shape: { base: 'planted:oven' }, attributes: "
        + attributes
        + ", textures: "
        + textures
        + " }"
    );
    return Path.Combine(_root, "assets");
  }

  private void OvenShape(
    string face,
    string textures = "{ stone: 'game:block/stone' }"
  ) =>
    Write(
      "assets/shapes/oven.json",
      "{ textures: "
        + textures
        + ", elements: [ { name: 'Bed', from: [0,0,0], to: [1,1,1], faces: { up: "
        + face
        + " } } ] }"
    );

  private const string Stone = "{ texture: '#stone', uv: [0,0,1,1] }";
  private const string Declared = "{ heatGlow: { groups: { Bed: {} } } }";

  private void Only(
    string finding,
    string[] sources,
    string assets,
    IReadOnlyList<string> found
  ) {
    Assert.NotEmpty(found);
    var all = new Dictionary<string, IReadOnlyList<string>> {
      ["curve"] = HeatLaw.SecondCurve(sources),
      ["bright"] = HeatLaw.BrightShapes("planted", assets),
      ["follow"] = HeatLaw.UnfollowedGroups("planted", assets),
      ["cold"] = HeatLaw.DrawnCold(sources),
      ["carried"] = HeatLaw.ColdAttachments(sources),
    };
    foreach ((string name, IReadOnlyList<string> other) in all)
      if (name != finding)
        Assert.Empty(other);
  }

  [Theory]
  [InlineData("void M() { ColorUtil.GetIncandescenceColorAsColor4f(1); }")]
  [InlineData("void M() { shader.ExtraGlow = glow; }")]
  [InlineData("void M() { shader.RgbaGlowIn = new Vec4f(1f, 0f, 0f, 0f); }")]
  [InlineData("void M() { prog.Uniform(\"extraGlow\", glow); }")]
  [InlineData("void M() { flags &= ~VertexFlags.GlowLevelBitMask; }")]
  [InlineData("void M() { p.VertexFlags = 150; }")]
  [PlantedDefect(typeof(HeatLaw), nameof(HeatLaw.SecondCurve))]
  public void A_second_curve_is_found(string body) {
    string[] sources = Source(body);
    IReadOnlyList<string> found = HeatLaw.SecondCurve(sources);
    Assert.Equal("Planted.cs: Planted", HeatLaw.Key(Assert.Single(found)));
    Only("curve", sources, Blocktype(), found);
  }

  // Fails when a cold attachment passes (mutants: a braceless one skipped, any initializer taken, null taken, a deeper
  // Glow taken, only the bare name seen).
  [Theory]
  [InlineData("void M() { var a = new MotionAttachment(mesh); }")]
  [InlineData(
    "void M() { var a = new MotionAttachment(Of(stack)) { Element = \"Bed\" }; var b = new { Glow = 1 }; }"
  )]
  [InlineData(
    "void M() { var a = new MotionAttachment(mesh) { Glow = null, Reach = Box }; }"
  )]
  [InlineData(
    "void M() { var a = new MotionAttachment(mesh) { Place = () => At(new Lamp { Glow = 1 }) }; }"
  )]
  [InlineData(
    "void M() { var a = new ExpandedLib.Motion.MotionAttachment(mesh); }"
  )]
  [PlantedDefect(typeof(HeatLaw), nameof(HeatLaw.ColdAttachments))]
  public void A_cold_attachment_is_found(string body) {
    string[] sources = Source(body);
    IReadOnlyList<string> found = HeatLaw.ColdAttachments(sources);
    Assert.Equal("Planted.cs: Planted", HeatLaw.Key(Assert.Single(found)));
    Only("carried", sources, Blocktype(), found);
  }

  // Fails when an initializer that sets the glow is reported (mutant: GlowSet never matches).
  [Fact]
  public void An_attachment_with_a_glow_is_clean() =>
    Assert.Empty(
      HeatLaw.ColdAttachments(
        Source(
          "void M() { var a = new MotionAttachment(Of(stack)) { Place = () => At(), Glow = Hot }; }"
        )
      )
    );

  [Theory]
  [InlineData(
    "void M() { shader.ExtraGlow = 0; shader.RgbaGlowIn = new Vec4f(0f, 0f, 0f, 0f); }"
  )]
  [InlineData(
    "void M() { prog.Uniform(\"extraGlow\", 0); p.VertexFlags = 0; }"
  )]
  [InlineData("// ColorUtil.GetIncandescenceColorAsColor4f(1)")]
  public void No_glow_is_no_curve(string body) =>
    Assert.Empty(HeatLaw.SecondCurve(Source(body)));

  [Fact]
  public void The_layer_has_its_own_curve() =>
    Assert.Empty(
      HeatLaw.SecondCurve(
        Source(
          "void M() { shader.ExtraGlow = glow; }",
          "ExpandedLib/Rendering/HeatShader.cs"
        )
      )
    );

  [Fact]
  [PlantedDefect(typeof(HeatLaw), nameof(HeatLaw.BrightShapes))]
  public void A_bright_shape_is_found() {
    OvenShape("{ texture: '#stone', glow: 200, uv: [0,0,1,1] }");
    string assets = Blocktype();
    IReadOnlyList<string> found = HeatLaw.BrightShapes("planted", assets);
    Assert.Equal("oven.json: Bed", HeatLaw.Key(Assert.Single(found)));
    Only("bright", [], assets, found);
  }

  [Theory]
  [InlineData("{ stone: 'game:block/liquid/lava' }", "{}")]
  [InlineData(
    "{ stone: 'game:block/stone' }",
    "{ stone: { base: 'game:block/coal/ember' } }"
  )]
  public void A_burning_texture_is_bright(string shape, string block) {
    OvenShape(Stone, shape);
    Assert.Single(HeatLaw.BrightShapes("planted", Blocktype(textures: block)));
  }

  [Theory]
  [InlineData("{ texture: '#stone', glow: 200, uv: [0,0,1,1] }", Declared)]
  [InlineData(
    "{ texture: '#stone', glow: 200, enabled: false, uv: [0,0,1,1] }",
    "{}"
  )]
  [InlineData(Stone, "{}")]
  public void A_declared_or_dull_shape_is_not_bright(
    string face,
    string attributes
  ) {
    OvenShape(face);
    Assert.Empty(HeatLaw.BrightShapes("planted", Blocktype(attributes)));
  }

  [Fact]
  public void A_declared_group_follows() {
    OvenShape("{ texture: '#stone', glow: 200, uv: [0,0,1,1] }");
    Assert.Empty(HeatLaw.UnfollowedGroups("planted", Blocktype(Declared)));
  }

  // Fails under: the law expecting a fuel group's hot faces in the heated texture.
  [Fact]
  public void A_declared_fuel_group_follows() {
    OvenShape("{ texture: '#stone', glow: 200, uv: [0,0,1,1] }");
    Assert.Empty(
      HeatLaw.UnfollowedGroups(
        "planted",
        Blocktype("{ heatGlow: { groups: { Bed: { as: 'fuel' } } } }")
      )
    );
  }

  [Theory]
  [InlineData(
    "{ heatGlow: { groups: { Roof: {} } } }",
    "the shape has no such group"
  )]
  [InlineData(Declared, "its cold texture is lava")]
  [PlantedDefect(typeof(HeatLaw), nameof(HeatLaw.UnfollowedGroups))]
  public void A_group_that_does_not_follow_is_found(
    string attributes,
    string reason
  ) {
    OvenShape(Stone);
    string assets = Blocktype(
      attributes,
      reason.Contains("lava")
        ? "{ stone: { base: 'game:block/liquid/lava' } }"
        : "{}"
    );
    IReadOnlyList<string> found = HeatLaw.UnfollowedGroups("planted", assets);
    Assert.EndsWith(reason, Assert.Single(found));
    // A declared lava face is this finding's alone: the group is named, so it is not bright.
    if (!reason.Contains("lava"))
      Only("follow", [], assets, found);
  }

  [Fact]
  public void A_group_that_draws_nothing_shares_its_keys() {
    Write(
      "assets/shapes/oven.json",
      "{ elements: [ { name: 'Bed', from: [0,0,0], to: [0,0,0] } ] }"
    );
    Assert.EndsWith(
      "share a mesh key",
      Assert.Single(HeatLaw.UnfollowedGroups("planted", Blocktype(Declared)))
    );
  }

  [Fact]
  public void A_missing_shape_is_found() =>
    Assert.EndsWith(
      "no such shape",
      Assert.Single(HeatLaw.UnfollowedGroups("planted", Blocktype(Declared)))
    );

  private const string Reads =
    "float T() => stack.Collectible.GetTemperature(w, stack);\n";
  private const string Draws =
    "public override bool OnTesselation(ITerrainMeshPool m) => false;";

  [Theory]
  [InlineData(Reads + Draws)]
  [InlineData("float BathTemperature;\n" + Draws)]
  // Fails under: a block light counted as drawing with the layer.
  [InlineData(Reads + Draws + "\nbyte L() => HeatGlow.Light(1f);")]
  [PlantedDefect(typeof(HeatLaw), nameof(HeatLaw.DrawnCold))]
  public void A_hot_thing_drawn_cold_is_found(string body) {
    string[] sources = Source(body);
    IReadOnlyList<string> found = HeatLaw.DrawnCold(sources);
    Assert.Equal("Planted.cs: Planted", HeatLaw.Key(Assert.Single(found)));
    Only("cold", sources, Blocktype(), found);
  }

  [Fact]
  public void A_renderer_drawn_cold_is_found() =>
    Assert.Single(
      HeatLaw.DrawnCold([
        Write("R.cs", "class R : Base, IRenderer {\n" + Reads + "}"),
      ])
    );

  [Theory]
  [InlineData(Reads)]
  [InlineData(Draws)]
  [InlineData(Reads + Draws + "\nvoid M() { HeatShape.At(1f); }")]
  [InlineData(Reads + Draws + "\nvoid M() { HeatTextures.MeshOf(a); }")]
  public void Cold_undrawn_or_layered_is_not_named(string body) =>
    Assert.Empty(HeatLaw.DrawnCold(Source(body)));

  [Fact]
  public void A_row_that_excuses_nothing_fails() {
    IReadOnlyList<string> found = HeatLaw.SecondCurve(
      Source("void M() { shader.ExtraGlow = glow; }")
    );
    var rows = new Dictionary<string, string> {
      ["Planted.cs: Planted"] = "planted",
    };
    var none = new Dictionary<string, string>();
    FindingLists.Assert(found, none, rows, HeatLaw.Key);
    rows["Gone.cs: Gone"] = "stale";
    var failure = Assert.Throws<InvalidOperationException>(() =>
      FindingLists.Assert(found, none, rows, HeatLaw.Key)
    );
    Assert.Contains("Gone.cs: Gone", failure.Message);
  }
}
