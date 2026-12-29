using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="ShapeTextures"/> over planted values and shape folders.</summary>
public class ShapeTexturesTests {
  /// <summary>Fails if the leading-slash, drive-letter or <c>wsl.localhost</c> alternative is
  /// dropped from the pattern; each rejected input matches that one alternative alone.</summary>
  [Theory]
  [PlantedDefect(typeof(ShapeTextures), nameof(ShapeTextures.IsEditorPath))]
  [InlineData("/srv/art/cast-iron1")]
  [InlineData("C:/Users/someone/cast-iron1")]
  [InlineData(@"d:\art\cast-iron1")]
  [InlineData("wsl.localhost/archlinux/cast-iron1")]
  public void An_editor_path_is_rejected(string value) =>
    Assert.True(ShapeTextures.IsEditorPath(value));

  /// <summary>Fails if the pattern matches an asset location, domained or bare.</summary>
  [Theory]
  [InlineData("iiex:block/metal/castiron")]
  [InlineData("game:block/metal/ingot/{metal}")]
  [InlineData("block/clay/brick/four/running/fire1")]
  public void An_asset_location_is_accepted(string value) =>
    Assert.False(ShapeTextures.IsEditorPath(value));

  // Fails when EditorPaths skips a nested folder, reads an element's own textures map, or names an
  // asset location.
  [Fact]
  [PlantedDefect(typeof(ShapeTextures), nameof(ShapeTextures.EditorPaths))]
  public void An_editor_path_in_a_nested_shape_is_named() {
    using var shapes = new PlantedFiles();
    shapes.Write(
      "a.json",
      """{ "textures": { "ok": "game:block/metal/iron", "n": 3 } }"""
    );
    shapes.Write(
      "boiler/b.json",
      """{ "textures": { "coal": "C:/art/coal", "ok": "block/coal" } }"""
    );
    shapes.Write(
      "c.json",
      """{ "elements": [ { "textures": { "x": "/srv/x" } } ] }"""
    );

    Assert.Equal(
      [
        $"boiler{System.IO.Path.DirectorySeparatorChar}b.json: coal = C:/art/coal",
      ],
      ShapeTextures.EditorPaths(shapes.Root)
    );
  }

  // Fails when Missing passes a texture with no png, holds a domainless one to another domain, or skips a
  // collectible's alternates.
  [Fact]
  [PlantedDefect(typeof(ShapeTextures), nameof(ShapeTextures.Missing))]
  public void A_texture_with_no_png_is_named() {
    using var mod = new PlantedFiles();
    mod.Write("planted/textures/block/here.png", "");
    mod.Write(
      "planted/shapes/a.json",
      """{ "textures": { "ok": "block/here", "bad": "block/{wood}1", "other": "game:planted:block/here" } }"""
    );
    var item = new Item {
      Code = new AssetLocation("planted:thing"),
      Textures = new() {
        ["all"] = new CompositeTexture(new AssetLocation("planted:block/here")) {
          Alternates =
          [
            new CompositeTexture(new AssetLocation("planted:block/gone")),
          ],
        },
      },
    };

    Assert.Equal(
      [
        $"shapes{Path.DirectorySeparatorChar}a.json: bad = block/{{wood}}1",
        $"shapes{Path.DirectorySeparatorChar}a.json: other = game:planted:block/here",
        "planted:thing: all = planted:block/gone",
      ],
      ShapeTextures.Missing(Path.Combine(mod.Root, "planted"), [item])
    );
  }

  // Fails when a shape or a block of exlib names a texture with no png.
  [Fact]
  public void Every_texture_exlib_names_exists() {
    using var world = new TestWorld();
    world.LoadAsGame([]);
    CollectibleObject[] collectibles =
    [
      .. world.World.Items.Where(i => i?.Code?.Domain == "exlib"),
      .. world.World.Blocks.Where(b => b?.Code?.Domain == "exlib"),
    ];
    Premise.NotEmpty(collectibles, "exlib collectibles");

    Assert.Equal(
      [],
      ShapeTextures.Missing(RepoPaths.Assets("exlib"), collectibles)
    );
  }
}
