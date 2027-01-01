using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Machining;

/// <summary>Client side of a machine tool's mounted piece: its item mesh, cached per item code, added to the chunk.</summary>
internal static class MachineToolRenderer {
  internal static void AddPiece(
    ICoreClientAPI capi,
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator,
    ItemStack piece,
    float[] transform,
    IReadOnlyCollection<string>? hide = null
  ) {
    if (PieceMesh(capi, tesselator, piece, hide) is { } mesh)
      mesher.AddMeshData(mesh, transform);
  }

  internal static void AddCarrier(
    ICoreClientAPI capi,
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator,
    string? carrier,
    float[] transform
  ) {
    if (
      carrier is not null
      && CarrierMesh(capi, tesselator, carrier) is { } mesh
    )
      mesher.AddMeshData(mesh, transform);
  }

  /// <summary>The key <see cref="PieceMesh"/> caches the piece's mesh under.</summary>
  internal static string PieceMeshKey(
    ItemStack piece,
    IReadOnlyCollection<string>? hide = null
  ) =>
    piece.Collectible.GetCollectibleInterface<IContainedMeshSource>()
      is { } source
      ? ForeignAsk.MeshKey(source, new DummySlot(piece))
    : hide is { Count: > 0 }
      ? $"{piece.Collectible.Code}|without:{string.Join(',', hide)}"
    : piece.Collectible.Code.ToString();

  /// <summary>The piece's mesh in its own unit cell with its textures on the block atlas, cached per mesh key: the
  /// collectible's <see cref="IContainedMeshSource"/> key when it has one, else its item code; null when it cannot be
  /// tesselated. <paramref name="hide"/> names elements of an item's shape to leave out.</summary>
  internal static MeshData? PieceMesh(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    ItemStack piece,
    IReadOnlyCollection<string>? hide = null
  ) {
    IContainedMeshSource? source =
      piece.Collectible.GetCollectibleInterface<IContainedMeshSource>();
    if (source is null)
      return ExMeshCache.GetOrCreate(
        capi,
        "machinepiece|" + PieceMeshKey(piece, hide),
        () => Build(capi, tesselator, piece, hide)
      );
    var held = new DummySlot(piece);
    return ExMeshCache.GetOrCreate(
      capi,
      "machinepiece|" + ForeignAsk.MeshKey(source, held),
      () => ForeignAsk.Mesh(source, held, capi.BlockTextureAtlas)
    );
  }

  /// <summary>A carrier's shape mesh with the shape's own textures, cached per shape location; null, after one
  /// logged warning, when the shape does not resolve.</summary>
  /// <param name="carrier">Shape asset location, as in <see cref="MachineMount.Carrier"/>.</param>
  internal static MeshData? CarrierMesh(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    string carrier
  ) =>
    ExMeshCache.GetOrCreate(
      capi,
      "machinecarrier|" + carrier,
      () => BuildCarrier(capi, tesselator, carrier)
    );

  private static MeshData? BuildCarrier(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    string carrier
  ) {
    var location = new AssetLocation(carrier);
    Shape? shape = ExMeshCache.LoadShape(
      capi,
      location
        .Clone()
        .WithPathPrefixOnce("shapes/")
        .WithPathAppendixOnce(".json")
    );
    if (shape is null) {
      capi.Logger.Warning(
        "Machine mount carrier shape '{0}' did not resolve; it is not drawn.",
        carrier
      );
      return null;
    }
    tesselator.TesselateShape(
      "machinecarrier " + carrier,
      shape,
      out MeshData mesh,
      new ShapeTextureSource(capi, shape, carrier)
    );
    return mesh;
  }

  private static MeshData? Build(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    ItemStack piece,
    IReadOnlyCollection<string>? hide
  ) {
    if (piece.Class == EnumItemClass.Item) {
      if (
        hide is not { Count: > 0 }
        || piece.Item.Shape?.Base is not { } location
        || capi.TesselatorManager.GetCachedShape(location) is not { } shape
      )
        return ExChunkMesh.OfItem(capi, tesselator, piece.Item);
      tesselator.TesselateShape(
        "machinepiece " + piece.Collectible.Code,
        ExShapeElements.Without(shape, hide),
        out MeshData cut,
        ExChunkMesh.Textures(capi, piece.Item, shape)
      );
      return cut;
    }
    tesselator.TesselateBlock(piece.Block, out MeshData mesh);
    return mesh;
  }
}
