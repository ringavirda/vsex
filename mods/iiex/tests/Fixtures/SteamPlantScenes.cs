using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>The pipe cells the steam scenes lay: one network-joined cell and the axis along a face.</summary>
public static class EnginePlant {
  /// <summary>One oriented, network-joined pipe cell in the scene; steel carries high-pressure lines.</summary>
  public static void Pipe(
    Scene scene,
    BlockPos pos,
    string orientation,
    int id,
    string material = "iron"
  ) {
    var block = PipeTestWorld.MakePipe(
      material: material,
      orientation: orientation,
      id: id
    );
    scene.Node(
      pos,
      block,
      new BlockEntityPipe { Pos = pos.Copy(), Block = block },
      "pipe"
    );
  }

  /// <summary>The pipe axis ("ns"/"we") that lies along <paramref name="face"/>.</summary>
  public static string Axis(BlockFacing face) =>
    face == BlockFacing.NORTH || face == BlockFacing.SOUTH ? "ns"
    : face == BlockFacing.EAST || face == BlockFacing.WEST ? "we"
    : "ud";
}
