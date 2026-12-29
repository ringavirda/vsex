using System.Linq;
using ExpandedLib.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>The load a charging box draws: the shape <c>iiex:item/chargingbox-full</c> holds a coke heap and a metal
/// heap, each at three heights, and the box shows the one its load and fill belong to, textured as the stock's own
/// item.</summary>
internal static class ChargingBoxHeap {
  /// <summary>The loaded box's shape, without a domain or the <c>shapes/</c> prefix.</summary>
  public const string ShapeCode = "iiex:item/chargingbox-full";

  /// <summary>The texture key the heaps' faces point at.</summary>
  public const string LoadTexture = "load";

  /// <summary>The path of the full coke heap's element in the loaded shape.</summary>
  public const string CokePath = "Chargingbox/LoadCoke";

  /// <summary>The path of the full metal heap's element in the loaded shape.</summary>
  public const string MetalPath = "Chargingbox/LoadMetal";

  /// <summary>The path of the coke heap drawn up to a third of the measure.</summary>
  public const string CokeLowPath = "Chargingbox/LoadCokeLow";

  /// <summary>The path of the coke heap drawn above a third and up to two thirds of the measure.</summary>
  public const string CokeHalfPath = "Chargingbox/LoadCokeHalf";

  /// <summary>The path of the metal heap drawn up to a third of the measure.</summary>
  public const string MetalLowPath = "Chargingbox/LoadMetalLow";

  /// <summary>The path of the metal heap drawn above a third and up to two thirds of the measure.</summary>
  public const string MetalHalfPath = "Chargingbox/LoadMetalHalf";

  private static readonly string[] HeapPaths =
  [
    CokePath,
    MetalPath,
    CokeLowPath,
    CokeHalfPath,
    MetalLowPath,
    MetalHalfPath,
  ];

  /// <summary>The element path of the heap that draws <paramref name="load"/>: a metal heap for stock counted in
  /// metal units, a coke heap for coke, burden and other fuel; the low heap up to a third of the box's measure, the
  /// half heap up to two thirds, the full heap above.</summary>
  public static string PathOf(ItemStack load) {
    bool metal = ItemChargingBox.UnitsPerItem(load) > 0;
    int measured = ItemChargingBox.Measured(load);
    int measure = ItemChargingBox.MeasureOf(load);
    if (measured * 3 <= measure)
      return metal ? MetalLowPath : CokeLowPath;
    if (measured * 3 <= measure * 2)
      return metal ? MetalHalfPath : CokeHalfPath;
    return metal ? MetalPath : CokePath;
  }

  /// <summary>The texture of <paramref name="load"/>'s own item or block; null when it has none.</summary>
  public static CompositeTexture? TextureOf(ItemStack load) =>
    load.Collectible switch {
      Item item => item.FirstTexture,
      Block block => block.FirstTextureInventory,
      _ => null,
    };

  /// <summary>A key under which the mesh of <paramref name="load"/> is cached: its heap, at its height, and its texture.</summary>
  public static string KeyOf(ItemStack load) =>
    $"{PathOf(load)}|{TextureOf(load)?.Base}";

  /// <summary>Tesselates the loaded box with the heap of <paramref name="load"/> only, its faces textured as the
  /// stock's item.</summary>
  /// <param name="capi">The client.</param>
  /// <param name="atlas">The atlas <paramref name="box"/> reads: the block atlas for a placed box, the item atlas for
  /// a held one. The stock's texture is inserted into it when absent.</param>
  /// <param name="box">The texture source of the box's own textures.</param>
  /// <param name="load">The box's load.</param>
  /// <param name="angle">The turn about the vertical axis in degrees (0, 90, 180 or 270), as
  /// <see cref="ExOrientation.AngleFromSide"/> gives for a placed box's side; 0 for a held box.</param>
  /// <returns>A fresh mesh, or null when the shape asset is missing.</returns>
  public static MeshData? Mesh(
    ICoreClientAPI capi,
    ITextureAtlasAPI atlas,
    ITexPositionSource box,
    ItemStack load,
    int angle = 0
  ) {
    if (
      ExMeshCache.LoadShape(
        capi,
        new AssetLocation($"{ShapeCode}.json").WithPathPrefixOnce("shapes/")
      )
      is not { } shape
    )
      return null;

    capi.Tesselator.TesselateShape(
      "chargingbox load",
      Heaped(shape, load),
      out MeshData mesh,
      new HeapTextures(box, StockPosition(atlas, load)),
      new Vec3f(0, angle, 0)
    );
    return mesh;
  }

  /// <summary>A copy of the loaded shape holding the heap of <paramref name="load"/> and no other.</summary>
  public static Shape Heaped(Shape shape, ItemStack load) {
    string chosen = PathOf(load);
    return ExShapeElements.Without(
      shape,
      HeapPaths.Where(path => path != chosen).ToArray()
    );
  }

  /// <summary>Puts the stock's texture into <paramref name="atlas"/> when absent, so a mesh built later in the same
  /// frame reads a region already filled. Client side, on the main thread.</summary>
  /// <param name="atlas">The block atlas for a placed box, the item atlas for a held one.</param>
  /// <param name="load">The box's load; a null or textureless load is left alone.</param>
  public static void Prepare(ITextureAtlasAPI atlas, ItemStack? load) {
    if (load != null && TextureOf(load) is { } texture)
      atlas.GetOrInsertTexture(texture, out _, out _, 0.005f);
  }

  private static TextureAtlasPosition? StockPosition(
    ITextureAtlasAPI atlas,
    ItemStack load
  ) =>
    TextureOf(load) is { } texture
    && atlas.GetOrInsertTexture(texture, out _, out var position, 0.005f)
      ? position
      : null;

  private sealed class HeapTextures(
    ITexPositionSource box,
    TextureAtlasPosition? stock
  ) : ITexPositionSource {
    public Size2i AtlasSize => box.AtlasSize;

    public TextureAtlasPosition this[string textureCode] =>
      textureCode == LoadTexture && stock != null ? stock : box[textureCode];
  }
}
