using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Probes;

/// <summary>
/// The block entity of <c>iiex:flowprobe</c>, a creative-only test of two moving surfaces: a strip of
/// water over the slab's top, flowing toward +x in vanilla's chunk liquid pass, and a leather belt on the
/// slab's south side scrolling toward +x through <see cref="ScrollingMeshRenderer"/>.
/// </summary>
[BlockEntityRegister]
public class BlockEntityFlowProbe : ExBlockEntity {
  /// <summary>The water block whose texture and climate tint the strip takes.</summary>
  internal const string WaterCode = "game:water-still-7";

  /// <summary>The belt's texture, strap leather.</summary>
  internal const string BeltTexture = "game:block/leather/plain";

  /// <summary>The belt's speed in texture lengths, one per block, per second.</summary>
  internal const float BeltSpeed = 0.5f;

  private ScrollingMeshRenderer? _belt;

  /// <summary>The belt strip: x 1/16 to 15/16, y 2/16 to 6/16, just proud of the slab's south face, with
  /// u counting blocks along +x and v blocks up.</summary>
  internal static MeshData BeltStrip() {
    const float x1 = 1f / 16f,
      x2 = 15f / 16f,
      y1 = 2f / 16f,
      y2 = 6f / 16f,
      z = 1f + 1f / 256f;
    MeshData mesh = new(4, 6);
    mesh.AddVertex(x1, y1, z, 0f, 0f);
    mesh.AddVertex(x2, y1, z, x2 - x1, 0f);
    mesh.AddVertex(x2, y2, z, x2 - x1, y2 - y1);
    mesh.AddVertex(x1, y2, z, 0f, y2 - y1);
    mesh.AddIndices(0, 1, 2, 0, 2, 3);
    mesh.Rgba.Fill(byte.MaxValue);
    return mesh;
  }

  /// <summary>The texture the engine's liquid tesselator draws a water block's top with, its <c>up</c>
  /// entry. On the client a block's <c>all</c> entry is not its own texture: baking spreads it over the
  /// shape's face codes, drops it, and puts back the shape file's <c>all</c>, the basic cube's
  /// <c>unknown</c>.</summary>
  /// <param name="water">The liquid block.</param>
  /// <returns>The baked top texture, or null when the block has no <c>up</c> entry or it is not baked
  /// yet.</returns>
  internal static BakedCompositeTexture? TopTexture(Block water) =>
    water.Textures.TryGetValue(BlockFacing.UP.Code, out CompositeTexture? up)
      ? up.Baked
      : null;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api is not ICoreClientAPI capi)
      return;
    _belt = new ScrollingMeshRenderer(
      capi,
      Pos,
      BeltStrip(),
      new AssetLocation(BeltTexture),
      ScrollAxis.U
    ) {
      Speed = BeltSpeed,
    };
    capi.Event.RegisterRenderer(_belt, EnumRenderStage.Opaque);
  }

  // Adds the water strip to the chunk mesh beside the slab, which the block's own shape draws.
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (
      Api is ICoreClientAPI capi
      && capi.World.GetBlock(new AssetLocation(WaterCode)) is { } water
      && TopTexture(water) is { } top
    ) {
      TextureAtlasPosition tile = capi.BlockTextureAtlas.Positions[
        top.TextureSubId
      ];
      byte climate = (byte)(
        water.ClimateColorMapResolved == null
          ? 0
          : water.ClimateColorMapResolved.RectIndex + 1
      );
      mesher.AddMeshData(
        LiquidFlowMesh.TopQuad(
          tile,
          climate,
          0f,
          0.25f,
          1f,
          0.75f,
          0.5f + 1f / 64f,
          LiquidFlowMesh.FlowingWater,
          0f
        )
      );
    }
    return false;
  }

  public override void OnBlockRemoved() {
    _belt?.Dispose();
    _belt = null;
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    _belt?.Dispose();
    _belt = null;
    base.OnBlockUnloaded();
  }
}
