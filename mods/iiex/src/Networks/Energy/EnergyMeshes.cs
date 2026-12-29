using System.Collections.Generic;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy;

/// <summary>
/// Shared mesh work for the mpenergy shafting: a bevel junction is composed from the kit shape's shaft
/// body, crown, pinions and hanger.
/// </summary>
public static class EnergyMeshes {
  private static readonly AssetLocation JunctionShapeLoc = new(
    "iiex:shapes/mpenergy/bevelgear.json"
  );

  private static readonly Vec3f CellCentre = new(0.5f, 0.5f, 0.5f);

  /// <summary>Rotation (radians, X/Y/Z about the cell centre) that carries the south-authored bevel-gear
  /// mesh onto <paramref name="worldFace"/>.</summary>
  public static Vec3f GearRotation(BlockFacing worldFace) =>
    worldFace.Index switch {
      BlockFacing.indexSOUTH => new Vec3f(0f, 0f, 0f),
      BlockFacing.indexNORTH => new Vec3f(0f, GameMath.PI, 0f),
      BlockFacing.indexEAST => new Vec3f(0f, GameMath.PIHALF, 0f),
      BlockFacing.indexWEST => new Vec3f(0f, GameMath.PI + GameMath.PIHALF, 0f),
      BlockFacing.indexUP => new Vec3f(-GameMath.PIHALF, 0f, 0f),
      BlockFacing.indexDOWN => new Vec3f(GameMath.PIHALF, 0f, 0f),
      _ => new Vec3f(0f, 0f, 0f),
    };

  /// <summary>Tesselates the meshes of <paramref name="parts"/> from the bevel kit shape, each turned onto its face or frame. Returns an empty list if the shape is missing.</summary>
  public static List<MeshData> TesselateJunction(
    ICoreAPI api,
    ITesselatorAPI tesselator,
    Block block,
    IEnumerable<BevelPart> parts
  ) {
    var meshes = new List<MeshData>();
    Shape? shape = api.Assets.Get<Shape>(JunctionShapeLoc);
    if (shape == null)
      return meshes;

    foreach (BevelPart part in parts) {
      Shape kept = ExpandedLib.Helpers.ExShapeElements.Pruned(shape, part.Keep);
      if (part.Drop.Length > 0)
        kept = ExpandedLib.Helpers.ExShapeElements.Without(kept, part.Drop);
      tesselator.TesselateShape(block, kept, out MeshData mesh);
      if (part.Frame != null)
        mesh.MatrixTransform(part.Frame, new float[4], CellCentre);
      else if (part.Face != null) {
        Vec3f rot = GearRotation(part.Face);
        if (rot.X != 0f || rot.Y != 0f || rot.Z != 0f)
          mesh.Rotate(CellCentre, rot.X, rot.Y, rot.Z);
      }
      meshes.Add(mesh);
    }
    return meshes;
  }
}
