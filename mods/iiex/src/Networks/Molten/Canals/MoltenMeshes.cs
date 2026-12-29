using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Canals;

/// <summary>Shared mesh work for the molten-canal family: the open-end cap and the driven-in plate.</summary>
public static class MoltenMeshes {
  private static readonly AssetLocation EndCapShapeLoc = new(
    "iiex:shapes/molten/canal/end.json"
  );

  private static readonly AssetLocation PlateShapeLoc = new(
    "iiex:shapes/molten/canal/plate.json"
  );

  private static readonly AssetLocation ForgedPlateShapeLoc = new(
    "iiex:shapes/molten/canal/plate-forged.json"
  );

  /// <summary>Y rotation (degrees) that points the end-cap shape at <paramref name="face"/> (authored facing south).</summary>
  public static float EndCapRotYDeg(BlockFacing face) =>
    face.Index switch {
      BlockFacing.indexNORTH => 180f,
      BlockFacing.indexEAST => 90f,
      BlockFacing.indexWEST => 270f,
      _ => 0f,
    };

  /// <summary>Tesselates the canal end-cap for <paramref name="block"/>, rotated to cap <paramref name="face"/>.</summary>
  /// <returns><c>null</c> when the shape asset is missing.</returns>
  public static MeshData? TesselateEndCap(
    ICoreAPI api,
    ITesselatorAPI tesselator,
    Block block,
    BlockFacing face
  ) => TesselateAt(api, tesselator, block, EndCapShapeLoc, face);

  /// <summary>Tesselates the canal plate for <paramref name="block"/>, rotated to stand at <paramref name="face"/>:
  /// the wrought plate when <paramref name="forged"/>, else the cast one.</summary>
  /// <returns><c>null</c> when the shape asset is missing.</returns>
  public static MeshData? TesselatePlate(
    ICoreAPI api,
    ITesselatorAPI tesselator,
    Block block,
    BlockFacing face,
    bool forged = false
  ) =>
    TesselateAt(
      api,
      tesselator,
      block,
      forged ? ForgedPlateShapeLoc : PlateShapeLoc,
      face
    );

  private static MeshData? TesselateAt(
    ICoreAPI api,
    ITesselatorAPI tesselator,
    Block block,
    AssetLocation shapeLoc,
    BlockFacing face
  ) {
    var shape = api.Assets.Get<Shape>(shapeLoc);
    if (shape == null)
      return null;

    tesselator.TesselateShape(block, shape, out MeshData mesh);
    float rotY = EndCapRotYDeg(face) * GameMath.DEG2RAD;
    if (rotY != 0f)
      mesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0f, rotY, 0f);
    return mesh;
  }
}
