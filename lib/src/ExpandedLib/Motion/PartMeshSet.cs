using System;
using System.Collections.Generic;
using System.Threading;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Motion;

/// <summary>One moving part: its element with everything under it down to the next moving element. The mesh stands
/// at the part's rest place in the block's cell, in blocks, facing north.</summary>
/// <param name="Element">The element's name, as a clip keys it.</param>
/// <param name="Path">The element's path from the shape's root, segments joined by <c>/</c>.</param>
/// <param name="Mesh">The mesh as uploaded, to measure; shared, never to be changed.</param>
/// <param name="Ref">The uploaded mesh, one piece an atlas page. Freed with the last lease, never by a user.</param>
internal sealed record MeshPart(
  string Element,
  string Path,
  MeshData Mesh,
  MultiTextureMeshRef Ref
);

/// <summary>A shape cut into its still body and its moving parts, shared by every lease on one
/// <see cref="PartMeshSpec.Key"/>.</summary>
/// <param name="key">The key the set is held under.</param>
/// <param name="body">Every face no part carries.</param>
/// <param name="parts">The parts, in the shape's file order.</param>
internal sealed class PartMeshSet(
  string key,
  MeshData body,
  IReadOnlyList<MeshPart> parts
) {
  internal string Key => key;

  /// <summary>The still body in the block's cell, in blocks, facing north; empty when everything moves. Shared:
  /// add it to a chunk's mesh, never change it.</summary>
  public MeshData Body => body;

  /// <summary>The parts with at least one face drawn, in the shape's file order.</summary>
  public IReadOnlyList<MeshPart> Parts => parts;

  // The box each part is culled over, by the block layout that moves it and the part's path.
  internal Dictionary<(object? Layout, string Path), Cuboidf> Reaches { get; } =
  [];

  /// <summary>Leases not yet disposed. Main thread only.</summary>
  internal int Users { get; set; }
}

/// <summary>One user's hold on a <see cref="PartMeshSet"/>.</summary>
internal sealed class PartMeshLease(PartMeshes owner, PartMeshSet set)
  : IDisposable {
  private int _disposed;

  /// <summary>The meshes held; not to be drawn after <see cref="Dispose"/>.</summary>
  public PartMeshSet Set => set;

  /// <summary>Gives the hold up, once; a second call does nothing. The last hold on a set frees its uploaded
  /// meshes on the main thread, at once when called there. Safe from any thread.</summary>
  public void Dispose() {
    if (Interlocked.Exchange(ref _disposed, 1) == 0)
      owner.Release(set);
  }
}
