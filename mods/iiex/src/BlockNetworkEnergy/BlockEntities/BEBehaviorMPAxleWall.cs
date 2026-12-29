using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Vintagestory.GameContent.Mechanics;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// Vanilla's axle behavior on the timber through-wall box: the renderer turns vanilla's axle for the
/// block's <c>rotation</c>, and the wall, lining and bearing are added as the static mesh.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorMPAxleWall(BlockEntity blockentity)
  : BEBehaviorMPAxle(blockentity) {
  private const string AxleShape = "game:block/wood/mechanics/axle";

  /// <summary>Vanilla's axle shape turned as <c>axle.json</c> turns it for <paramref name="rotation"/>
  /// (<c>ns</c>, <c>we</c> or <c>ud</c>).</summary>
  internal static CompositeShape AxleFor(string? rotation) =>
    new() {
      Base = new AssetLocation(AxleShape),
      rotateY = rotation == "ns" ? 90 : 0,
      rotateZ = rotation == "ud" ? 90 : 0,
    };

  protected override CompositeShape GetShape() =>
    AxleFor(Blockentity.Block.Variant["rotation"]);

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    MeshData mesh = ObjectCacheUtil.GetOrCreate(
      Api,
      Blockentity.Block.Code + "-wall",
      () => {
        tesselator.TesselateBlock(Blockentity.Block, out MeshData block);
        return block;
      }
    );
    mesher.AddMeshData(mesh);
    return base.OnTesselation(mesher, tesselator);
  }
}
