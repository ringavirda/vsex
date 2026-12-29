using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cap overlay a cast pipe piece draws on a capped end: the shape its hand-assembly spec's cap needs ships, and the game's tesselator turns it into a mesh on every face.</summary>
[Collection(SharedIiex.Name)]
public class CastCapShapeTests(SharedIiex shared) {
  private IEnumerable<BlockPipe> CappedPipes() =>
    shared
      .World.World.Blocks.OfType<BlockPipe>()
      .Where(b =>
        b.Code?.Domain == "iiex" && HandAssemblySpec.Of(b)?.Cap != null
      );

  // Fails when a pipe block whose spec names a cap has no shape at its CapAsset (mutant: cap.json deleted).
  [Fact]
  public void CapAsset_OfEveryCappedPipeLoadsAsAShape() {
    BlockPipe[] pipes = [.. CappedPipes()];

    Assert.NotEmpty(pipes);
    foreach (BlockPipe pipe in pipes) {
      var loc = new AssetLocation(
        pipe.Code.Domain,
        $"shapes/{pipe.CapAsset}.json"
      );
      Shape? shape = shared.World.Api.Assets.TryGet(loc)?.ToObject<Shape>();

      Assert.True(shape != null, $"{pipe.Code}: no cap shape at {loc}");
      Assert.NotEmpty(shape!.Elements);
    }
  }

  // Fails when a face of a straight or a bend meshes to nothing (mutant: cap.json deleted).
  [Theory]
  [InlineData("iiex:pipe-cast-straight-we")]
  [InlineData("iiex:pipe-cast-bend-en")]
  public void CapOverlay_MeshesOnEveryFace(string code) {
    TestWorld world = shared.World;
    bool tesselated = world.ClientTesselates;
    world.ClientTesselates = true;
    try {
      var pipe = (BlockPipe)world.World.GetBlock(new AssetLocation(code));

      foreach (BlockFacing face in BlockFacing.ALLFACES) {
        MeshData[] meshes = pipe.CapMeshes(
          world.ClientApi,
          world.ClientApi.Tesselator,
          [face]
        );

        Assert.True(
          meshes.Length == 1,
          $"{code} {face}: {meshes.Length} meshes"
        );
        Assert.True(meshes[0].VerticesCount > 0, $"{code} {face}: no vertices");
      }
    } finally {
      world.ClientTesselates = tesselated;
    }
  }
}
