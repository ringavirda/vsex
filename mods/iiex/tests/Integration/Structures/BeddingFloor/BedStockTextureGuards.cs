using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lump bed draws every item it takes: each declares a texture that resolves to a PNG in the assets.</summary>
[Collection(IiexWorldCollection.Name)]
public class BedStockTextureGuards(IiexWorld shared) : IClassFixture<IiexWorld> {
  // Fails when an accepted item has no PNG-backed texture (mutant: Resolves always false) or a family is dropped.
  [Fact]
  public void Every_item_the_lump_bed_accepts_has_a_drawable_texture() {
    TestWorld world = shared.World;
    ICoreClientAPI capi = world.ClientApi;
    IAssetManager assets = ((ICoreAPI)world.Api).Assets;
    capi.Assets.Returns(assets);
    CollectibleObject[] accepted =
    [
      .. world.Api.World.Collectibles.Where(c =>
        c?.Code != null && BlockEntityBeddingFloor.IsLump(new ItemStack(c))
      ),
    ];

    foreach (string family in new[] { "ore-", "nugget-", "metalbit-" })
      Assert.Contains(accepted, c => c.Code.Path.StartsWith(family));
    string[] unresolved =
    [
      .. accepted
        .Where(c => !BedStockTextures.Resolves(capi, c))
        .Select(c =>
          c.Code
          + " -> "
          + (
            BedStockTextures.TextureOf(world.Api, c) is { } t
              ? t.Base
                + " + "
                + string.Join(
                  ", ",
                  (t.BlendedOverlays ?? []).Select(o => o.Base)
                )
              : "none"
          )
        ),
    ];
    Assert.Empty(unresolved);
  }

  // Fails when an ore chunk's atlas name is its bare rock base, or keeps the unresolved "inherit" overlay.
  [Fact]
  public void An_overlaid_item_is_baked_as_its_composite_of_base_and_overlays() {
    TestWorld world = shared.World;
    CollectibleObject[] overlaid =
    [
      .. world.Api.World.Collectibles.Where(c =>
        c?.Code != null
        && c.Code.Path.StartsWith("ore-")
        && BlockEntityBeddingFloor.IsLump(new ItemStack(c))
        && BedStockTextures.TextureOf(world.Api, c)?.BlendedOverlays
          is { Length: > 0 }
      ),
    ];

    Assert.NotEmpty(overlaid);
    foreach (CollectibleObject c in overlaid) {
      CompositeTexture texture = BedStockTextures.TextureOf(world.Api, c)!;
      string name = BedStockTextures.AtlasName(texture).ToString();
      Assert.StartsWith(texture.Base.ToString(), name);
      Assert.DoesNotContain("inherit", name);
      foreach (BlendedOverlayTexture overlay in texture.BlendedOverlays!)
        Assert.Contains(
          "++" + (int)overlay.BlendMode + "~" + overlay.Base,
          name
        );
    }
  }

  // Fails when a texture without overlays is renamed: a plain texture keeps its own name.
  [Fact]
  public void A_plain_texture_keeps_its_own_name() {
    var plain = new CompositeTexture(
      new AssetLocation("game:item/resource/nugget/nativecopper")
    );

    Assert.Equal(
      "game:item/resource/nugget/nativecopper",
      BedStockTextures.AtlasName(plain).ToString()
    );
  }

  // Fails when an overlay's PNG is missing from the assets and the item still counts as drawable.
  [Fact]
  public void An_overlay_without_its_png_leaves_the_item_unresolved() {
    TestWorld world = shared.World;
    Item chunk = world
      .Api.World.Collectibles.OfType<Item>()
      .First(c =>
        c?.Code != null
        && c.Code.Path.StartsWith("ore-")
        && BedStockTextures.TextureOf(world.Api, c)?.BlendedOverlays
          is { Length: > 0 }
      );
    CompositeTexture texture = chunk.FirstTexture;
    BlendedOverlayTexture[]? overlays = texture.BlendedOverlays;
    try {
      texture.BlendedOverlays =
      [
        new BlendedOverlayTexture
        {
          Base = new AssetLocation("game:block/stone/ore/no-such-overlay"),
        },
      ];

      ICoreClientAPI capi = world.ClientApi;
      IAssetManager assets = ((ICoreAPI)world.Api).Assets;
      capi.Assets.Returns(assets);
      Assert.False(BedStockTextures.Resolves(capi, chunk));
    } finally {
      texture.BlendedOverlays = overlays;
    }
  }

  // Fails when the atlas is given an overlaid item's base alone: the layer then draws as bare rock.
  [Fact]
  public void An_overlaid_item_is_inserted_into_the_atlas_as_its_composite() {
    TestWorld world = shared.World;
    Item chunk = world
      .Api.World.Collectibles.OfType<Item>()
      .First(c =>
        c?.Code != null
        && c.Code.Path.StartsWith("ore-")
        && BedStockTextures.TextureOf(world.Api, c)?.BlendedOverlays
          is { Length: > 0 }
      );
    ICoreClientAPI capi = world.ClientApi;
    IAssetManager assets = ((ICoreAPI)world.Api).Assets;
    capi.Assets.Returns(assets);
    AssetLocation? taken = null;
    capi.BlockTextureAtlas.GetOrInsertTexture(
        Arg.Any<AssetLocation>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<CreateTextureDelegate>(),
        Arg.Any<float>()
      )
      .Returns(ci => {
        taken = ci.Arg<AssetLocation>();
        return true;
      });

    bool inserted = BedStockTextures.TryInsert(capi, chunk, out _);

    Assert.True(inserted);
    Assert.Equal(
      BedStockTextures
        .AtlasName(BedStockTextures.TextureOf(world.Api, chunk)!)
        .ToString(),
      taken?.ToString()
    );
  }
}
