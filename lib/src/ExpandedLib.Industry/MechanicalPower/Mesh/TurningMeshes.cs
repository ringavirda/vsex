using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace ExpandedLib.Industry.MechanicalPower;

/// <summary>The meshes of a client's turning parts, one a key for as long as an instance holds it: parts given one
/// mesh are drawn together.</summary>
internal static class TurningMeshes {
  private const string CacheKey = "exlib:turningmeshes";

  private sealed class Entry(MeshData? mesh) {
    public MeshData? Mesh => mesh;
    public int Holds { get; set; }
  }

  /// <summary>The unrotated mesh of the elements <paramref name="patterns"/> name in the block's shape, held until
  /// <see cref="Release"/>; null when the shape does not load. Patterns that match no element are logged when the
  /// mesh is made.</summary>
  internal static MeshData? Take(
    ICoreClientAPI capi,
    string key,
    Block block,
    string[] patterns
  ) {
    Dictionary<string, Entry> entries = Entries(capi);
    if (!entries.TryGetValue(key, out Entry? entry))
      entries[key] = entry = new Entry(Build(capi, block, patterns));
    entry.Holds++;
    return entry.Mesh;
  }

  /// <summary>Gives up one hold of <paramref name="key"/>; a key not held is ignored.</summary>
  internal static void Release(ICoreClientAPI capi, string key) {
    Dictionary<string, Entry> entries = Entries(capi);
    if (entries.TryGetValue(key, out Entry? entry) && --entry.Holds == 0)
      entries.Remove(key);
  }

  private static Dictionary<string, Entry> Entries(ICoreClientAPI capi) =>
    ObjectCacheUtil.GetOrCreate(
      capi,
      CacheKey,
      () => new Dictionary<string, Entry>()
    );

  private static MeshData? Build(
    ICoreClientAPI capi,
    Block block,
    string[] patterns
  ) {
    if (
      ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(block))
      is not { } shape
    )
      return null;
    Shape turning = ExShapeElements.Pruned(shape, patterns);
    if (
      ExShapeElements.AllPaths(ExShapeElements.Without(shape, patterns)).Count()
      == ExShapeElements.AllPaths(shape).Count()
    )
      capi.Logger.Error(
        "Turning part {0} of block {1} matches no element of its shape.",
        string.Join(",", patterns),
        block.Code
      );
    capi.Tesselator.TesselateShape(block, turning, out MeshData mesh);
    return mesh;
  }
}
