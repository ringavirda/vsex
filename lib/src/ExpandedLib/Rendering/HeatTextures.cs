using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace ExpandedLib.Rendering;

/// <summary>Textures with the heat in them, for meshes in a chunk: the chunk tesselator drops vertex colours, so the
/// incandescence colour is baked into one atlas texture per source texture and band, made on first use.</summary>
public static class HeatTextures {
  private const string Prefix = "heat~";
  private const string EmberMark = "ember";
  private const char SurfaceMark = 's';
  private const char FuelMark = 'f';

  /// <summary>The texture source that tesselates a block's shape of <see cref="HeatShape.Heated"/>: a marked code
  /// answers with the block's texture, else the block's <c>all</c> texture, else the shape's, heated to the marked
  /// band; every other code answers as the block's own source does.</summary>
  /// <param name="capi">The client whose block atlas takes the textures.</param>
  /// <param name="block">The block whose textures the shape names.</param>
  /// <param name="shape">The shape being tesselated.</param>
  /// <param name="tesselator">The tesselator that gives the block's own source.</param>
  public static ITexPositionSource For(
    ICoreClientAPI capi,
    Block block,
    Shape shape,
    ITesselatorAPI tesselator
  ) => ForCollectible(capi, block, shape, tesselator.GetTextureSource(block));

  /// <summary>The texture source that tesselates a shape of <see cref="HeatShape.Heated"/> with the textures of any
  /// item or block, on the block atlas: a marked code answers with the collectible's texture, else its <c>all</c>
  /// texture, else the shape's, heated to the marked band.</summary>
  /// <param name="capi">The client whose block atlas takes the textures.</param>
  /// <param name="collectible">The item or block whose textures the shape names.</param>
  /// <param name="shape">The shape being tesselated, or null to skip its textures.</param>
  /// <param name="plain">The source that answers an unmarked code, and a marked one that cannot be heated, both
  /// without the mark; null takes the same textures cold on the block atlas, and the unknown texture for a code
  /// none of them names.</param>
  public static ITexPositionSource ForCollectible(
    ICoreClientAPI capi,
    CollectibleObject collectible,
    Shape? shape,
    ITexPositionSource? plain
  ) => new Source(capi, collectible, shape, plain);

  /// <summary>The item's own shape, or its voxelized texture, as a chunk mesh at the heat of
  /// <paramref name="tempC"/>: every texture heated to its band, and the band's vertex glow.</summary>
  /// <param name="capi">The client whose block atlas takes the textures.</param>
  /// <param name="tesselator">The tesselator: the one <c>OnTesselation</c> receives, or <c>capi.Tesselator</c> on the
  /// main thread.</param>
  /// <param name="item">The item to mesh.</param>
  /// <param name="tempC">Degrees C; under 550 gives the mesh of <c>ExChunkMesh.OfItem</c>.</param>
  /// <returns>A mesh in the item's own frame, in blocks, or null when the tesselator gives none. The caller owns it.</returns>
  public static MeshData? MeshOf(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    Item item,
    float tempC
  ) {
    int band = HeatGlow.Band(tempC);
    if (band == 0)
      return ExChunkMesh.OfItem(capi, tesselator, item);
    Shape? shape =
      item.Shape?.Base == null
        ? null
        : capi.TesselatorManager.GetCachedShape(item.Shape.Base);
    tesselator.TesselateItem(
      item,
      out MeshData? mesh,
      new AllHot(ForCollectible(capi, item, shape, null), band)
    );
    if (mesh != null)
      HeatGlow.Set(mesh, tempC);
    return mesh;
  }

  /// <summary>The block-atlas place of <paramref name="source"/> heated to <paramref name="band"/>, inserted on first
  /// use.</summary>
  /// <param name="capi">The client whose block atlas takes the texture.</param>
  /// <param name="source">The cold texture, as the atlas names it.</param>
  /// <param name="band">The band, 0..<see cref="HeatGlow.TopBand"/>.</param>
  /// <param name="surface">False for hot metal, baked by <see cref="ShadeMetal"/>; true for a surface that is no
  /// metal piece (slag, skin, lining, a molten surface, fuel), baked by <see cref="Shade"/>.</param>
  /// <returns>The place, or null when the atlas cannot take the texture.</returns>
  /// <remarks>Call on the main thread or the tesselation thread. Off the main thread a full atlas throws
  /// <c>RetryTesselationException</c> instead, and the engine tesselates the chunk again.</remarks>
  public static TextureAtlasPosition? TextureAt(
    ICoreClientAPI capi,
    AssetLocation source,
    int band,
    bool surface = false
  ) {
    bool metal = !surface && band > 0;
    var key = new AssetLocation(
      "exlib",
      $"{(metal ? "heat-metal" : "heat")}/{source.Domain}/{source.Path}-{band}"
    );
    return Baked(
      capi,
      key,
      source,
      pixels => metal ? ShadeMetal(pixels, band) : Shade(pixels, band)
    );
  }

  // The atlas texture of a fuel in a band below the embers', null when the atlas has no room.
  private static TextureAtlasPosition? Burnt(
    ICoreClientAPI capi,
    AssetLocation fuel,
    AssetLocation ember,
    int band
  ) =>
    Baked(
      capi,
      new AssetLocation("exlib", $"heat-fuel/{fuel.Domain}/{fuel.Path}-{band}"),
      fuel,
      pixels => ShadeFuel(pixels, Load(capi, ember).Pixels, band)
    );

  private static IBitmap Load(ICoreClientAPI capi, AssetLocation source) =>
    capi.BlockTextureAtlas.LoadCompositeBitmap(
      new AssetLocationAndSource(source)
    );

  private static TextureAtlasPosition? Baked(
    ICoreClientAPI capi,
    AssetLocation key,
    AssetLocation source,
    System.Func<int[], int[]> shade
  ) =>
    capi.BlockTextureAtlas.GetOrInsertTexture(
      key,
      out _,
      out TextureAtlasPosition position,
      () => {
        IBitmap cold = Load(capi, source);
        return new BakedBitmap {
          Width = cold.Width,
          Height = cold.Height,
          TexturePixels = shade(cold.Pixels),
        };
      },
      0.005f
    )
      ? position
      : null;

  /// <summary>The pixels of a texture at <paramref name="band"/>, by the game's arithmetic for metal in a mould: with
  /// s = min(1.5, 2 x vertex glow / 256) and f = max(0.6, the texture's mean colour sum / the incandescence colour
  /// sum), each channel is pixel x (1 - s) + pixel x colour / f x s. The mean leaves out fully transparent pixels;
  /// alpha is kept.</summary>
  /// <param name="pixels">ARGB pixels, alpha in the top byte; not modified.</param>
  /// <param name="band">The band, 0..<see cref="HeatGlow.TopBand"/>; 0 returns the pixels unchanged.</param>
  /// <returns>A new array of the same length.</returns>
  public static int[] Shade(int[] pixels, int band) {
    var shaded = (int[])pixels.Clone();
    if (band <= 0)
      return shaded;
    float temperature = HeatGlow.BandTemp(band);
    float[] hot = HeatGlow.Color(temperature);
    float colour = hot[0] + hot[1] + hot[2];
    float share = Math.Min(1.5f, 2f * HeatGlow.Vertex(temperature) / 256f);
    float mean = (float)
      pixels
        .Where(p => (p >>> 24) != 0)
        .Select(p =>
          (((p >> 16) & 0xFF) + ((p >> 8) & 0xFF) + (p & 0xFF)) / 255.0
        )
        .DefaultIfEmpty()
        .Average();
    float divisor = Math.Max(0.6f, mean / colour);
    int Channel(int cold, float glow) =>
      (int)
        Math.Clamp(
          (cold * (1f - share)) + (cold * glow / divisor * share),
          0f,
          255f
        );
    for (int i = 0; i < shaded.Length; i++) {
      int p = shaded[i];
      shaded[i] =
        (p & unchecked((int)0xFF000000))
        | (Channel((p >> 16) & 0xFF, hot[0]) << 16)
        | (Channel((p >> 8) & 0xFF, hot[1]) << 8)
        | Channel(p & 0xFF, hot[2]);
    }
    return shaded;
  }

  /// <summary>The pixels of a metal texture at <paramref name="band"/>, such that a chunk face wearing them with the
  /// band's vertex glow shows in full daylight, bloom on, the colour the anvil's work-item shader gives a piece at
  /// <see cref="HeatGlow.BandTemp"/> in the cold texture. With g = vertex glow / 256, a = vertex glow / 255, G the
  /// incandescence colour, not held, and k = 1.05 x (1 + g / 4), each channel is
  /// (pixel x (k x (1 - g / 2) + G x g / 2) x (1 - g x a) + 255 x G x g x a) / k. Alpha is kept.</summary>
  /// <param name="pixels">ARGB pixels, alpha in the top byte; not modified.</param>
  /// <param name="band">The band, 0..<see cref="HeatGlow.TopBand"/>; 0 returns the pixels unchanged.</param>
  /// <returns>A new array of the same length.</returns>
  public static int[] ShadeMetal(int[] pixels, int band) {
    var shaded = (int[])pixels.Clone();
    if (band <= 0)
      return shaded;
    float temperature = HeatGlow.BandTemp(band);
    float[] hot = HeatGlow.Color(temperature, held: false);
    int vertex = HeatGlow.Vertex(temperature);
    float glow = vertex / 256f;
    float mix = glow * (vertex / 255f);
    float light = 1.05f * (1f + (glow / 4f));
    int Channel(int cold, float colour) =>
      (int)
        MathF.Round(
          Math.Clamp(
            (
              (
                cold
                * ((light * (1f - (glow / 2f))) + (colour * glow / 2f))
                * (1f - mix)
              ) + (255f * colour * mix)
            ) / light,
            0f,
            255f
          )
        );
    for (int i = 0; i < shaded.Length; i++) {
      int p = shaded[i];
      shaded[i] =
        (p & unchecked((int)0xFF000000))
        | (Channel((p >> 16) & 0xFF, hot[0]) << 16)
        | (Channel((p >> 8) & 0xFF, hot[1]) << 8)
        | Channel(p & 0xFF, hot[2]);
    }
    return shaded;
  }

  // The texture code that asks a Source for code heated to band, as metal or as a surface.
  internal static string Marked(string code, int band, bool surface = false) =>
    Prefix
    + (surface ? SurfaceMark.ToString() : "")
    + band.ToString(CultureInfo.InvariantCulture)
    + "~"
    + code.TrimStart('#');

  // The share of the ember's colour that coal has as soon as it glows at all.
  private const float FirstFuelShare = 0.25f;

  // The pixels of a fuel turned toward an ember's by the band. Coal is too dark for Shade to show a red on it.
  internal static int[] ShadeFuel(int[] fuel, int[] ember, int band) {
    var shaded = (int[])fuel.Clone();
    if (band <= 0 || ember.Length == 0)
      return shaded;
    float climb =
      (HeatGlow.BandTemp(band) - HeatGlow.ColdC)
      / (HeatGlow.EmberC - HeatGlow.ColdC);
    float share = Math.Min(
      1f,
      FirstFuelShare + ((1f - FirstFuelShare) * climb)
    );
    for (int i = 0; i < shaded.Length; i++) {
      int cold = shaded[i];
      int hot = ember[i % ember.Length];
      int Channel(int shift) {
        int from = (cold >> shift) & 0xFF;
        return (int)
            MathF.Round(from + ((((hot >> shift) & 0xFF) - from) * share))
          << shift;
      }
      shaded[i] =
        (cold & unchecked((int)0xFF000000))
        | Channel(16)
        | Channel(8)
        | Channel(0);
    }
    return shaded;
  }

  // The texture code that asks a Source for fuel burning in band: the ember texture where the band is hot enough.
  internal static string Burning(string code, int band) =>
    HeatGlow.Embers(band)
      ? Embered(code)
      : Prefix
        + FuelMark
        + band.ToString(CultureInfo.InvariantCulture)
        + "~"
        + code.TrimStart('#');

  // The texture code that asks a Source for the game's ember texture, code where the game has none.
  internal static string Embered(string code) =>
    Prefix + EmberMark + "~" + code.TrimStart('#');

  private sealed class AllHot(ITexPositionSource marked, int band)
    : ITexPositionSource {
    public Size2i AtlasSize => marked.AtlasSize;

    public TextureAtlasPosition this[string textureCode] =>
      marked[Marked(textureCode, band)];
  }

  private sealed class Source(
    ICoreClientAPI capi,
    CollectibleObject collectible,
    Shape? shape,
    ITexPositionSource? plain
  ) : ITexPositionSource {
    public Size2i AtlasSize => capi.BlockTextureAtlas.Size;

    public TextureAtlasPosition this[string textureCode] {
      get {
        if (!textureCode.StartsWith(Prefix, StringComparison.Ordinal))
          return Cold(textureCode);
        string[] parts = textureCode[Prefix.Length..].Split('~', 2);
        if (parts[0] == EmberMark)
          return Ember() ?? Cold(parts[1]);
        if (parts[0][0] == FuelMark)
          return Fuel(
              parts[1],
              int.Parse(parts[0][1..], CultureInfo.InvariantCulture)
            ) ?? Cold(parts[1]);
        bool surface = parts[0][0] == SurfaceMark;
        int band = int.Parse(
          surface ? parts[0][1..] : parts[0],
          CultureInfo.InvariantCulture
        );
        return Heat(parts[1], band, surface) ?? Cold(parts[1]);
      }
    }

    private CompositeTexture? EmberTexture =>
      capi
        .World.GetBlock(new AssetLocation("game", "ember"))
        ?.FirstTextureInventory;

    private TextureAtlasPosition? Ember() =>
      EmberTexture is { } ember
        ? capi.BlockTextureAtlas.Positions[ember.Baked.TextureSubId]
        : null;

    private TextureAtlasPosition? Fuel(string code, int band) =>
      PathOf(code) is not { } path ? null
      : EmberTexture is { } ember
        ? Burnt(capi, path, ember.Baked?.BakedName ?? ember.Base, band)
      : TextureAt(capi, path, band, surface: true);

    private TextureAtlasPosition Cold(string code) =>
      plain != null
        ? plain[code]
        : Heat(code, 0) ?? capi.BlockTextureAtlas.UnknownTexturePosition;

    private TextureAtlasPosition? Heat(
      string code,
      int band,
      bool surface = false
    ) => PathOf(code) is { } path ? TextureAt(capi, path, band, surface) : null;

    private AssetLocation? PathOf(string code) {
      IDictionary<string, CompositeTexture>? textures = collectible is Item item
        ? item.Textures
        : (collectible as Block)?.Textures;
      AssetLocation? path = null;
      if (textures?.TryGetValue(code, out CompositeTexture? tex) == true)
        path = tex.Baked?.BakedName ?? tex.Base;
      if (path == null && textures?.TryGetValue("all", out tex) == true)
        path = tex.Baked?.BakedName ?? tex.Base;
      if (path == null)
        shape?.Textures?.TryGetValue(code, out path);
      return path;
    }
  }
}
