using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>Every texture a bbm shape, block or item names exists.</summary>
[GuardOf(typeof(ShapeTextures), nameof(ShapeTextures.Missing))]
public class ShippedShapeTextureGuards : LoadedTest {
  /// <summary>Fails when a shipped shape, block or item names a texture with no png (mutant: <c>game:</c>
  /// removed from the <c>brass</c> texture of <c>shapes/block/blower.json</c>).</summary>
  [Fact]
  public void Every_named_texture_exists() {
    CollectibleObject[] collectibles =
    [
      .. World.World.Items.Where(i => i?.Code?.Domain == "bbm"),
      .. World.World.Blocks.Where(b => b?.Code?.Domain == "bbm"),
    ];
    Premise.NotEmpty(collectibles, "bbm collectibles");

    var offenders = ShapeTextures.Missing(
      RepoPaths.Assets("bbm"),
      collectibles
    );

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  private static IEnumerable<string> Files(AssetLocation texture) =>
    ShapeTextures
      .TextureRoots("bbm", RepoPaths.Assets("bbm"), texture.Domain)
      .Select(root => Path.Combine(root, texture.Path + ".png"))
      .Where(File.Exists);

  /// <summary>Fails when a block's texture is see-through with no overlay on it, so that the part shows what stands
  /// behind (mutant: the <c>brick</c> texture's base set to the variant's own brick).</summary>
  [Fact]
  public void No_block_texture_shows_what_stands_behind() {
    (Block Block, CompositeTexture Texture)[] lone =
    [
      .. World
        .World.Blocks.Where(b => b?.Code?.Domain == "bbm")
        .SelectMany(b =>
          (b.Textures?.Values ?? []).Select(t => (Block: b, Texture: t))
        )
        .Where(t => t.Texture.Base != null),
    ];
    Premise.NotEmpty(
      lone.SelectMany(t => Files(t.Texture.Base)).Take(1),
      "texture files of bbm blocks"
    );

    string[] findings =
    [
      .. lone.Where(t => t.Texture.BlendedOverlays is not { Length: > 0 })
        .Where(t =>
          Files(t.Texture.Base)
            .Any(f => PngReader.IsTranslucent(File.ReadAllBytes(f)))
        )
        .Select(t => $"{t.Block.Code}: {t.Texture.Base}"),
    ];

    Assert.True(findings.Length == 0, string.Join("; ", findings));
  }
}
