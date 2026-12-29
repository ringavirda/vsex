using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>Meshes a stack for the terrain mesh pool, with block-atlas texture coordinates. Client-side, on
/// the main thread.</summary>
internal sealed class BenchItemMesher(ICoreClientAPI capi) : ITexPositionSource {
  private CollectibleObject? _tesselating;
  private Shape? _shape;
  private IDictionary<string, AssetLocation>? _stackingTextures;
  private int _band;

  // One tesselation per item and stage shape for the life of the client: a redraw on every click reuses them.
  private static readonly ConditionalWeakTable<
    ICoreClientAPI,
    Dictionary<string, MeshData?>
  > Meshed = new();

  /// <summary>Drops every mesh kept for a client, so the next draw tesselates afresh.</summary>
  /// <param name="capi">The client whose meshes to drop.</param>
  internal static void Forget(ICoreClientAPI capi) => Meshed.Remove(capi);

  private Dictionary<string, MeshData?> Kept => Meshed.GetOrCreateValue(capi);

  private MeshData? Remembered(string key, System.Func<MeshData?> build) {
    Dictionary<string, MeshData?> kept = Kept;
    if (!kept.TryGetValue(key, out MeshData? mesh))
      kept[key] = mesh = build();
    return mesh?.Clone();
  }

  /// <summary>The band of <see cref="HeatGlow"/> a stack draws at.</summary>
  /// <param name="world">The world whose clock cools the stack.</param>
  /// <param name="stack">The stack; null or one with no collectible reads cold.</param>
  /// <returns>0..<see cref="HeatGlow.TopBand"/>.</returns>
  internal static int BandOf(IWorldAccessor world, ItemStack? stack) =>
    stack?.Collectible == null
      ? 0
      : HeatGlow.Band(stack.Collectible.GetTemperature(world, stack));

  private MeshData? Heated(MeshData? mesh) {
    if (mesh != null && _band > 0)
      HeatGlow.Set(mesh, HeatGlow.BandTemp(_band));
    return mesh;
  }

  /// <summary>The mesh of one stack, in the art's own frame; a block with an inventory shape is drawn by it.</summary>
  /// <returns>The mesh, or null when the stack has no art.</returns>
  public MeshData? Mesh(ItemStack stack) {
    _band = BandOf(capi.World, stack);
    return Draw(stack);
  }

  private MeshData? Draw(ItemStack stack) {
    if (stack.Class == EnumItemClass.Block) {
      Block block = stack.Block;
      if (block.ShapeInventory?.Base == null)
        return capi.TesselatorManager.GetDefaultBlockMesh(block)?.Clone();
      _tesselating = block;
      _stackingTextures = null;
      _shape = capi.TesselatorManager.GetCachedShape(block.ShapeInventory.Base);
      capi.Tesselator.TesselateShape(
        "benchPiece",
        block.Code,
        block.ShapeInventory,
        out MeshData inventory,
        this
      );
      return Heated(inventory);
    }
    return Remembered(
      $"{stack.Collectible.Code}|{_band}",
      () => Heated(Tesselate(stack))
    );
  }

  private MeshData? Tesselate(ItemStack stack) {
    _tesselating = stack.Collectible;
    _stackingTextures = null;
    _shape =
      stack.Item?.Shape?.Base == null
        ? null
        : capi.TesselatorManager.GetCachedShape(stack.Item.Shape.Base);
    capi.Tesselator.TesselateItem(stack.Item, out MeshData mesh, this);
    return mesh;
  }

  /// <summary>The mesh of one stack drawn from a stage shape of its own, in the art's own frame; the item's textures
  /// come first and the stage shape's own fill in what it does not name.</summary>
  /// <param name="stack">The stack to mesh.</param>
  /// <param name="shape">Asset location of the shape to draw, as a craft step names it; null draws the stack's own
  /// shape.</param>
  /// <param name="heatOf">The stack whose temperature the mesh takes; null takes <paramref name="stack"/>'s.</param>
  /// <returns>The mesh, or null when the stack has no art. A shape that does not resolve draws the stack's own.</returns>
  public MeshData? Mesh(
    ItemStack stack,
    string? shape,
    ItemStack? heatOf = null
  ) {
    _band = BandOf(capi.World, heatOf ?? stack);
    if (shape == null || stack.Item == null)
      return Draw(stack);
    return Remembered(
      $"{stack.Collectible.Code}|{shape}|{_band}",
      () => Heated(TesselateStage(stack, shape))
    );
  }

  private MeshData? TesselateStage(ItemStack stack, string shape) {
    Shape? stage = Shape.TryGet(
      capi,
      new AssetLocation(shape)
        .WithPathPrefixOnce("shapes/")
        .WithPathAppendixOnce(".json")
    );
    if (stage == null)
      return Draw(stack);
    _tesselating = stack.Collectible;
    _stackingTextures = null;
    _shape = stage;
    capi.Tesselator.TesselateShape(
      "workedstep " + shape,
      stage,
      out MeshData mesh,
      this
    );
    return mesh;
  }

  /// <summary>The ground pile of an item, as vanilla draws it on the ground.</summary>
  /// <param name="stack">The item whose pile to mesh.</param>
  /// <param name="step">Size of the pile, 1 to 4: that many quarters of the item's pile capacity.</param>
  /// <returns>The pile's mesh in its shape's own frame, or null when the item has no ground pile. An item whose
  /// storage declares a negative cuboid count per model draws that many of its shape's root elements per
  /// model.</returns>
  public MeshData? Pile(ItemStack stack, int step) {
    _band = BandOf(capi.World, stack);
    GroundStorageProperties? props = stack
      .Collectible.GetCollectibleBehavior<CollectibleBehaviorGroundStorable>(
        true
      )
      ?.StorageProps;
    if (
      props
      is not {
        Layout: EnumGroundStorageLayout.Stacking,
        StackingModel: { } model
      }
    )
      return null;
    Shape? shape = Shape.TryGet(
      capi,
      model.Clone().WithPathPrefixOnce("shapes/").WithPathAppendixOnce(".json")
    );
    if (shape == null)
      return null;

    int items = (int)System.MathF.Ceiling(step * props.StackingCapacity / 4f);
    int models = (int)System.MathF.Ceiling(items / (float)props.ItemsPerModel);
    _tesselating = stack.Collectible;
    _shape = shape;
    _stackingTextures = props.StackingTextures;
    MeshData mesh;
    if (props.CuboidsPerModel < 0) {
      string[] roots =
      [
        .. (shape.Elements ?? []).Select(e => e.Name + "/*").Take(models),
      ];
      capi.Tesselator.TesselateShape(
        "storagePile",
        shape,
        out mesh,
        this,
        null,
        0,
        0,
        0,
        null,
        roots
      );
    } else {
      capi.Tesselator.TesselateShape(
        "storagePile",
        shape,
        out mesh,
        this,
        null,
        0,
        0,
        0,
        props.CuboidsPerModel * models
      );
    }
    return Heated(mesh);
  }

  /// <summary>Scale at which a dropped item shows its model, in blocks per model unit.</summary>
  public static float GroundScaleOf(ItemStack stack) =>
    BenchDrawing.GroundScale
    * (
      stack.Collectible.GroundTransform?.ScaleXYZ.X
      ?? BenchDrawing.DefaultGroundTransformScale
    );

  /// <summary>Lowest and highest corner of a mesh.</summary>
  public static (Vec3f Min, Vec3f Max) Bounds(MeshData mesh) {
    var min = new Vec3f(float.MaxValue, float.MaxValue, float.MaxValue);
    var max = new Vec3f(float.MinValue, float.MinValue, float.MinValue);
    for (int i = 0; i < mesh.VerticesCount; i++) {
      min.X = System.Math.Min(min.X, mesh.xyz[i * 3]);
      min.Y = System.Math.Min(min.Y, mesh.xyz[(i * 3) + 1]);
      min.Z = System.Math.Min(min.Z, mesh.xyz[(i * 3) + 2]);
      max.X = System.Math.Max(max.X, mesh.xyz[i * 3]);
      max.Y = System.Math.Max(max.Y, mesh.xyz[(i * 3) + 1]);
      max.Z = System.Math.Max(max.Z, mesh.xyz[(i * 3) + 2]);
    }
    return (min, max);
  }

  public Size2i AtlasSize => capi.BlockTextureAtlas.Size;

  public TextureAtlasPosition this[string textureCode] {
    get {
      IDictionary<string, CompositeTexture>? textures = _tesselating
        is Item item
        ? item.Textures
        : (_tesselating as Block)?.Textures;

      AssetLocation? path = null;
      if (
        _stackingTextures?.TryGetValue(textureCode, out AssetLocation? own)
        == true
      )
        path = own;
      if (
        path == null
        && textures?.TryGetValue(textureCode, out CompositeTexture? tex) == true
      )
        path = tex.Baked.BakedName;
      if (path == null && textures?.TryGetValue("all", out tex) == true)
        path = tex.Baked.BakedName;
      if (path == null)
        _shape?.Textures.TryGetValue(textureCode, out path);
      path ??= new AssetLocation(textureCode);
      if (_band > 0 && HeatTextures.TextureAt(capi, path, _band) is { } hot)
        return hot;

      TextureAtlasPosition? pos = capi.BlockTextureAtlas[path];
      if (pos != null)
        return pos;
      return capi.BlockTextureAtlas.GetOrInsertTexture(
        path,
        out _,
        out pos,
        null
      )
        ? pos
        : capi.BlockTextureAtlas.UnknownTexturePosition;
    }
  }
}
