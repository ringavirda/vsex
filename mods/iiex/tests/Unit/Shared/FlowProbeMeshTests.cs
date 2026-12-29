using System.Collections.Generic;
using IronIndustryExpanded.Probes;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flow probe's meshes: the water strip the chunk liquid pass draws and the belt strip
/// <c>ScrollingMeshRenderer</c> scrolls.</summary>
public class FlowProbeMeshTests {
  private static readonly TextureAtlasPosition Tile = new() {
    x1 = 0.25f,
    y1 = 0.5f,
    x2 = 0.28125f,
    y2 = 0.53125f,
    atlasTextureId = 7,
  };

  private static MeshData Strip() =>
    LiquidFlowMesh.TopQuad(Tile, 3, 0f, 0.25f, 1f, 0.75f, 0.5f, 1f, 0f);

  // Fails when the face is not put in render pass 4, or a stream the tesselator reads per face or per
  // vertex is left short.
  [Fact]
  public void TopQuad_IsOneLiquidPassFace() {
    MeshData mesh = Strip();

    Assert.Equal(4, mesh.VerticesCount);
    Assert.Equal(6, mesh.IndicesCount);
    Assert.Equal(1, mesh.RenderPassCount);
    Assert.Equal(
      (short)EnumChunkRenderPass.Liquid,
      mesh.RenderPassesAndExtraBits[0]
    );
    Assert.Equal(1, mesh.XyzFacesCount);
    Assert.Equal(1, mesh.TextureIndicesCount);
    Assert.Equal(7, mesh.TextureIds[mesh.TextureIndices[0]]);
    Assert.Equal(1, mesh.ColorMapIdsCount);
    Assert.Equal(3, mesh.ClimateColorMapIds[0]);
    Assert.Equal(4, mesh.CustomInts.Count);
    Assert.Equal(8, mesh.CustomFloats.Count);
  }

  // Fails when the flow's x and z trade places or a vertex is left still.
  [Fact]
  public void TopQuad_EveryVertexFlowsTowardPlusX() {
    MeshData mesh = Strip();

    for (int i = 0; i < 4; i++) {
      Assert.Equal(1f, mesh.CustomFloats.Values[i * 2]);
      Assert.Equal(0f, mesh.CustomFloats.Values[i * 2 + 1]);
    }
  }

  // Fails when a vertex's tile offset in its flags disagrees with its UV: the shader then takes the
  // offset off the UV and lands outside the water tile.
  [Fact]
  public void TopQuad_FlagsLeadEveryVertexToTheTileCorner() {
    MeshData mesh = Strip();
    float w = Tile.x2 - Tile.x1,
      h = Tile.y2 - Tile.y1;

    for (int i = 0; i < 4; i++) {
      int flags = mesh.CustomInts.Values[i];
      float u = mesh.Uv[i * 2] - ((flags >> 10) & 0xff) / 255f * w;
      float v = mesh.Uv[i * 2 + 1] - ((flags >> 18) & 0xff) / 255f * h;
      Assert.Equal(Tile.x1, u, 4);
      Assert.Equal(Tile.y1, v, 4);
      Assert.NotEqual(0, flags & VertexFlags.LiquidWeakWaveBitMask);
    }
  }

  // Fails when u runs along +x: the engine's water top runs it along -x, and its flow vector is in
  // world x and z only under that layout.
  [Fact]
  public void TopQuad_URunsTowardMinusX() {
    MeshData mesh = Strip();

    for (int i = 0; i < 4; i++) {
      float x = mesh.xyz[i * 3];
      float expected = x == 0f ? Tile.x2 : Tile.x1;
      Assert.Equal(expected, mesh.Uv[i * 2], 5);
    }
  }

  // Fails when the offset is truncated instead of rounded: half the tile is 127.5 of 255.
  [Fact]
  public void WaterFlags_RoundTheOffsetTo255ths() {
    int flags = LiquidFlowMesh.WaterFlags(0.5f, 1f);

    Assert.Equal(128, (flags >> 10) & 0xff);
    Assert.Equal(255, (flags >> 18) & 0xff);
  }

  // Fails when the strip takes the water's "all" texture instead of "up": on a client "all" holds the
  // basic cube shape's "unknown" tile, and the engine's water top is drawn from "up".
  [Fact]
  public void TopTexture_IsTheUpEntry() {
    Block water = new() {
      Textures = new Dictionary<string, CompositeTexture> {
        ["all"] = Baked("game:unknown", 1),
        ["up"] = Baked("game:block/liquid/water", 2),
      },
    };

    Assert.Equal(2, BlockEntityFlowProbe.TopTexture(water)?.TextureSubId);
  }

  private static CompositeTexture Baked(string path, int subId) =>
    new(new AssetLocation(path)) {
      Baked = new BakedCompositeTexture {
        BakedName = new AssetLocation(path),
        TextureSubId = subId,
      },
    };

  // Fails when the belt's u spans one texture whatever its length: the leather would stretch along it.
  [Fact]
  public void BeltStrip_CountsBlocksAlongU() {
    MeshData mesh = BlockEntityFlowProbe.BeltStrip();

    float minU = float.MaxValue,
      maxU = float.MinValue,
      minX = float.MaxValue,
      maxX = float.MinValue;
    for (int i = 0; i < mesh.VerticesCount; i++) {
      minU = System.Math.Min(minU, mesh.Uv[i * 2]);
      maxU = System.Math.Max(maxU, mesh.Uv[i * 2]);
      minX = System.Math.Min(minX, mesh.xyz[i * 3]);
      maxX = System.Math.Max(maxX, mesh.xyz[i * 3]);
      Assert.True(mesh.xyz[i * 3 + 2] > 1f);
    }
    Assert.Equal(maxX - minX, maxU - minU, 5);
  }
}
