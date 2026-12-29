using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Probes;

/// <summary>
/// A flat, upward-facing liquid quad for a block entity's chunk mesh: the tesselator copies a pass-4 face's
/// <c>CustomInts</c> and <c>CustomFloats</c> as each vertex's water flags and flow vector, so vanilla's chunk
/// liquid shader scrolls it as it scrolls a flowing water block's top.
/// </summary>
internal static class LiquidFlowMesh {
  /// <summary>Vanilla flowing water's top-face flow length: its push of 0.0015 over the tesselator's
  /// 0.00075, halved. On a top face the shader moves the tile by the length once per 1.5 s of its flow
  /// counter, so 1 scrolls two thirds of a block a second.</summary>
  internal const float FlowingWater = 1f;

  /// <summary>The water flags of one vertex: a weak wave, and the vertex's offset from the tile's
  /// upper-left corner in 255ths of the tile, which the shader takes off the UV to find the tile.</summary>
  /// <param name="tileU">The offset along the tile's u, 0 to 1.</param>
  /// <param name="tileV">The offset along the tile's v, 0 to 1.</param>
  internal static int WaterFlags(float tileU, float tileV) =>
    VertexFlags.LiquidWeakWaveBitMask
    | (int)GameMath.Clamp(tileU * 255f + 0.5f, 0f, 255f) << 10
    | (int)GameMath.Clamp(tileV * 255f + 0.5f, 0f, 255f) << 18;

  /// <summary>The quad over x <paramref name="x1"/>-<paramref name="x2"/>, z <paramref name="z1"/>-<paramref name="z2"/>
  /// at height <paramref name="y"/>, in 0-1 block space, laid on the tile as the engine lays a water
  /// block's top: u runs toward -x and v toward -z, the whole tile over one block.</summary>
  /// <param name="tile">The liquid texture's atlas position; a whole-block tile, as vanilla's water is.</param>
  /// <param name="climateMapId">The climate colour map's rect index plus 1, 0 for none.</param>
  /// <param name="flowX">The flow vector's world x; its length is the speed, <see cref="FlowingWater"/> for
  /// flowing water.</param>
  /// <param name="flowZ">The flow vector's world z.</param>
  /// <returns>Four vertices and one face of render pass 4, with the water flags and flow vector filled.</returns>
  internal static MeshData TopQuad(
    TextureAtlasPosition tile,
    byte climateMapId,
    float x1,
    float z1,
    float x2,
    float z2,
    float y,
    float flowX,
    float flowZ
  ) {
    MeshData mesh = new(4, 6);
    mesh.CustomInts = new CustomMeshDataPartInt(4);
    mesh.CustomFloats = new CustomMeshDataPartFloat(8);
    float w = tile.x2 - tile.x1,
      h = tile.y2 - tile.y1;
    (float X, float Z)[] corners = [(x1, z1), (x1, z2), (x2, z2), (x2, z1)];
    foreach ((float x, float z) in corners) {
      float tileU = 1f - x,
        tileV = 1f - z;
      mesh.AddVertexWithFlags(
        x,
        y,
        z,
        tile.x1 + tileU * w,
        tile.y1 + tileV * h,
        ColorUtil.WhiteArgb,
        BlockFacing.UP.NormalPackedFlags
      );
      mesh.CustomInts.Add(WaterFlags(tileU, tileV));
      mesh.CustomFloats.Add(flowX);
      mesh.CustomFloats.Add(flowZ);
    }
    mesh.AddIndices(0, 1, 2, 0, 2, 3);
    mesh.AddXyzFace(0);
    mesh.AddTextureId(tile.atlasTextureId);
    mesh.AddColorMapIndex(climateMapId, 0);
    mesh.AddRenderPass((short)EnumChunkRenderPass.Liquid);
    return mesh;
  }
}
