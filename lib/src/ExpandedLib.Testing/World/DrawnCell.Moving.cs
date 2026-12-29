using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Motion;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

public sealed partial class DrawnCell {
  /// <summary><see cref="Of(TestWorld, BlockPos)"/>, with the moving parts of a <c>BEBehaviorMotion</c>, or of the one a
  /// <c>BEBehaviorClipActions</c> keeps, added to
  /// <see cref="Meshes"/>, each where its pose puts it now and with <c>FromBlock</c> false.</summary>
  /// <remarks>Steps the client's motion renderer once, so the parts of the chunk just taken are held. Carried
  /// attachments are left out; a cell whose twin draws no motion parts is <see cref="Of(TestWorld, BlockPos)"/>'s.</remarks>
  /// <param name="world">The world, with <see cref="TestWorld.ClientTesselates"/> set.</param>
  /// <param name="pos">The cell drawn.</param>
  /// <returns>The body and the parts, in cell-local blocks.</returns>
  /// <exception cref="InvalidOperationException">As <see cref="Of(TestWorld, BlockPos)"/>.</exception>
  public static DrawnCell WithParts(TestWorld world, BlockPos pos) {
    DrawnCell cell = Of(world, pos);
    BlockEntity? twin = world.StandingTwin(pos);
    var clips = twin?.GetBehavior<BEBehaviorClipActions>();
    if (clips != null) {
      // The clips read the shape on their first frame; the chunk is then drawn again without the moved parts.
      clips.PoseNow(world.ClientApi);
      cell = Of(world, pos);
    }
    if (
      (clips?.Motion ?? twin?.GetBehavior<BEBehaviorMotion>())
      is not { Draws: true } motion
    )
      return cell;
    // The parts reach the renderer the frame after the chunk takes the body.
    MotionRenderer
      .For(world.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);
    if (motion.Shown is not { } shown)
      return cell;
    return new DrawnCell(
      cell.Pos,
      cell.Block,
      cell.SkipsBlockMesh,
      cell.Threw,
      cell.BlockMeshThrew,
      [
        .. cell._meshes,
        // The shape's own parts come first in Parts, the carried ones after.
        .. motion.Parts.Take(shown.Parts.Count).Select(Placed),
      ],
      cell._keys,
      cell.AnimatorDraws,
      cell.RedrawMarked,
      cell._footprint
    );
  }

  internal static PooledMesh Placed(MotionPart part) {
    MeshData mesh = part.Mesh.Clone();
    Matrix4x4 pose = part.InCell();
    for (int i = 0; i < mesh.VerticesCount; i++) {
      var at = Vector3.Transform(
        new Vector3(mesh.xyz[i * 3], mesh.xyz[i * 3 + 1], mesh.xyz[i * 3 + 2]),
        pose
      );
      (mesh.xyz[i * 3], mesh.xyz[i * 3 + 1], mesh.xyz[i * 3 + 2]) = (
        at.X,
        at.Y,
        at.Z
      );
    }
    return new PooledMesh(mesh, 0, false);
  }
}
