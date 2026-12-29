using System;
using System.Collections.Generic;
using Vintagestory.API.Client;

namespace ExpandedLib.Industry.MechanicalPower;

/// <summary>The mesh of a straight chain of whole links, built without a client.</summary>
public static class ChainMesh {
  private const float Voxel = 1f / 16f;
  private const float Cell = 16f;

  /// <summary>Lays pairs of links from the foot up the +y axis: the whole number of pairs nearest to
  /// <paramref name="lengthVoxels"/> over twice <paramref name="pitchVoxels"/>, spaced evenly over the length, so the
  /// mean pitch is refitted while the two links of a pair keep their drawn pitch, and no link is scaled. The top link
  /// may stand past the length by what a link is longer than the pitch.</summary>
  /// <param name="pair">Two links in blocks, the chain's axis the line x = 0, z = 0, the foot at y = 0, the second
  /// link one pitch over the first. Not mutated.</param>
  /// <param name="lengthVoxels">Foot to head, in voxels (16 to the block); a length under one pitch lays
  /// nothing.</param>
  /// <param name="pitchVoxels">The drawn distance from one link to the next, in voxels; over zero and at most 8.</param>
  /// <returns>One mesh for each 16 voxels of the length from the foot, in order, all in the foot's frame: a pair lies
  /// whole in the mesh of the stretch its middle hangs in.</returns>
  public static MeshData[] Build(
    MeshData pair,
    float lengthVoxels,
    float pitchVoxels
  ) {
    int pairs = (int)MathF.Round(lengthVoxels / (2f * pitchVoxels));
    float step = lengthVoxels / pairs;
    float middle = MiddleY(pair) / Voxel;

    List<MeshData> cells = [];
    for (int i = 0; i < pairs; i++) {
      MeshData placed = pair.Clone().Translate(0f, i * step * Voxel, 0f);
      if ((int)((i * step + middle) / Cell) < cells.Count)
        cells[^1].AddMeshData(placed);
      else
        cells.Add(placed);
    }
    return [.. cells];
  }

  /// <summary>Halfway between a mesh's lowest and highest vertex, in blocks.</summary>
  internal static float MiddleY(MeshData mesh) {
    float min = float.MaxValue,
      max = float.MinValue;
    for (int i = 0; i < mesh.VerticesCount; i++) {
      float y = mesh.xyz[i * 3 + 1];
      min = MathF.Min(min, y);
      max = MathF.Max(max, y);
    }
    return (min + max) / 2f;
  }
}
