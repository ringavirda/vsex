using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Rendering;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Machines;

// Draws a collectible's own shape into a machine's chunk mesh at a seat of its job machine file.
internal static class SeatedMesh {
  // Puts the middle of the mesh's bounds on the seat's origin, then turns it with the block. The seat has an origin.
  // An item is heated to the band of tempC, in C; a block is drawn cold.
  internal static void Add(
    ICoreClientAPI capi,
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator,
    ItemStack stack,
    JobSeat seat,
    Block block,
    float tempC = 0f
  ) {
    MeshData? mesh =
      stack.Class == EnumItemClass.Block
        ? capi.TesselatorManager.GetDefaultBlockMesh(stack.Block)?.Clone()
        : HeatTextures.MeshOf(capi, tesselator, stack.Item, tempC);
    if (mesh == null)
      return;
    (Vec3f min, Vec3f max) = BenchItemMesher.Bounds(mesh);
    mesh.Translate(
      0.5f - (min.X + max.X) / 2f,
      0.5f - (min.Y + max.Y) / 2f,
      0.5f - (min.Z + max.Z) / 2f
    );
    float[] origin = seat.Origin!;
    float[] rotation = seat.Rotation ?? [0f, 0f, 0f];
    var anchor = new MachineAnchor(
      "",
      new System.Numerics.Vector3(origin[0], origin[1], origin[2]),
      new System.Numerics.Vector3(rotation[0], rotation[1], rotation[2]),
      seat.Scale
    );
    var turn = new Vec3f(
      block.Shape?.rotateX ?? 0f,
      block.Shape?.rotateY ?? 0f,
      block.Shape?.rotateZ ?? 0f
    );
    mesher.AddMeshData(mesh, MachineAnchors.Compose(anchor, turn));
  }
}
