using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.OreProcessing;

/// <summary>The textures of the items a bedding floor draws: found, checked against the assets and put into the block
/// atlas when the client loads, so a layer never draws without one. Client side only past <see cref="TextureOf"/>: the
/// game's server package carries no block or item textures.</summary>
public static class BedStockTextures {
  private const float Padding = 0.005f;

  /// <summary>The texture a layer of <paramref name="collectible"/> is drawn with: an item's first, else the first its
  /// shape names (ore chunks and nuggets carry theirs only in the shape), a block's inventory one. An overlay an
  /// item's texture takes from its shape (<c>inherit</c>, an ore chunk's rock under its ore) is the shape's texture of
  /// that name.</summary>
  /// <returns>The texture, or null when the collectible has none.</returns>
  public static CompositeTexture? TextureOf(
    ICoreAPI api,
    CollectibleObject collectible
  ) =>
    collectible switch {
      Item item => item.FirstTexture is { } first
        ? WithInheritedOverlays(api, item, first)
      : ShapeTextures(api, item.Shape)?.Values.FirstOrDefault() is { } texture
        ? new CompositeTexture(texture)
      : null,
      Block block => block.FirstTextureInventory,
      _ => null,
    };

  private const string Inherit = "inherit";

  private static CompositeTexture WithInheritedOverlays(
    ICoreAPI api,
    Item item,
    CompositeTexture texture
  ) {
    if (
      texture.BlendedOverlays is not { Length: > 0 } overlays
      || overlays.All(o => o.Base.Path != Inherit)
    )
      return texture;

    Dictionary<string, AssetLocation>? fromShape = ShapeTextures(
      api,
      item.Shape
    );
    AssetLocation? inherited = null;
    if (item.Textures?.FirstOrDefault().Key is { } key && fromShape != null)
      fromShape.TryGetValue(key, out inherited);

    CompositeTexture composite = texture.Clone();
    composite.BlendedOverlays =
    [
      .. overlays.Select(o =>
        o.Base.Path == Inherit && inherited != null
          ? new BlendedOverlayTexture
          {
            Base = inherited.Clone(),
            BlendMode = o.BlendMode,
          }
          : o.Clone()
      ),
    ];
    return composite;
  }

  private static Dictionary<string, AssetLocation>? ShapeTextures(
    ICoreAPI api,
    CompositeShape? shape
  ) =>
    shape?.Base == null
      ? null
      : Shape
        .TryGet(
          api,
          shape
            .Base.Clone()
            .WithPathPrefixOnce("shapes/")
            .WithPathAppendixOnce(".json")
        )
        ?.Textures;

  /// <summary>The name a texture is held under in the block atlas: its base, then each blended overlay as the game
  /// bakes it (<c>++</c>, the blend mode, <c>~</c>, the overlay), which the atlas loads as the composite.</summary>
  public static AssetLocation AtlasName(CompositeTexture texture) {
    AssetLocation name = texture.Base.Clone();
    foreach (BlendedOverlayTexture overlay in texture.BlendedOverlays ?? [])
      name.Path +=
        CompositeTexture.OverlaysSeparator
        + (int)overlay.BlendMode
        + CompositeTexture.BlendmodeSeparator
        + overlay.Base;
    return name;
  }

  /// <summary>Whether <paramref name="collectible"/> has a texture whose PNG, and each overlay's, is in the
  /// assets.</summary>
  public static bool Resolves(
    ICoreClientAPI capi,
    CollectibleObject collectible
  ) =>
    TextureOf(capi, collectible) is { } texture
    && new[] { texture.Base }
      .Concat((texture.BlendedOverlays ?? []).Select(o => o.Base))
      .All(b =>
        capi.Assets.Exists(
          b.Clone().WithPathPrefixOnce("textures/").WithPathAppendixOnce(".png")
        )
      );

  /// <summary>Puts the texture of <paramref name="collectible"/> into the block atlas, an overlaid one as the
  /// composite of its base and overlays.</summary>
  /// <param name="position">Its position in the atlas when inserted.</param>
  /// <returns>Whether it has a texture and the atlas took it.</returns>
  public static bool TryInsert(
    ICoreClientAPI capi,
    CollectibleObject collectible,
    out TextureAtlasPosition position
  ) {
    position = null!;
    if (TextureOf(capi, collectible) is not { } texture)
      return false;
    return texture.BlendedOverlays is { Length: > 0 }
      ? capi.BlockTextureAtlas.GetOrInsertTexture(
        AtlasName(texture),
        out _,
        out position,
        null,
        Padding
      )
      : capi.BlockTextureAtlas.GetOrInsertTexture(
        texture,
        out _,
        out position,
        Padding
      );
  }

  /// <summary>Where a layer of <paramref name="collectible"/> reads its texture in the block atlas, inserting it if
  /// absent.</summary>
  /// <returns>The game's unknown texture when the collectible has no texture, a PNG of it is not in the assets, or the
  /// atlas does not take it.</returns>
  public static TextureAtlasPosition PositionOf(
    ICoreClientAPI capi,
    CollectibleObject collectible
  ) =>
    Resolves(capi, collectible)
    && TryInsert(capi, collectible, out var position)
      ? position
      : capi.BlockTextureAtlas.UnknownTexturePosition;

  /// <summary>Bakes the textures of the lump bed's items and of the stock a charge heap draws into the block atlas when
  /// the client's block textures load.</summary>
  public static void Register(ICoreClientAPI capi) =>
    capi.Event.BlockTexturesLoaded += () => Bake(capi);

  /// <summary>Inserts the texture of every item a lump bed takes, and of every fuel, burden, kiln charge, ore and flux
  /// a charge heap draws, into the block atlas.</summary>
  /// <returns>Items inserted.</returns>
  public static int Bake(ICoreClientAPI capi) =>
    capi
      .World.Collectibles.Where(c =>
        c?.Code != null && IsStock(new ItemStack(c)) && Resolves(capi, c)
      )
      .Count(c => TryInsert(capi, c, out _));

  private static bool IsStock(ItemStack stack) =>
    BlockEntityBeddingFloor.IsLump(stack)
    || BlockEntityBeddingFloor.IsOre(stack)
    || BlockEntityBeddingFloor.IsFlux(stack)
    || ChargeHeap.RoleOf(stack) != BedRole.Lump;
}
