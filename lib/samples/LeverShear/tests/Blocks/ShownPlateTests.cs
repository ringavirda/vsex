using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace LeverShear.Tests;

/// <summary>The plate a client draws in the jaw.</summary>
public class ShownPlateTests : LoadedTest {
  // Fails when a plate laid in the jaw is not drawn there on the client, or is drawn again while it stays.
  [Fact]
  public void A_laid_plate_is_drawn_once_on_the_lower_blade() {
    // The corners of the game's plate, voxels.
    World
      .ClientApi.Tesselator.When(t =>
        t.TesselateItem(
          Arg.Any<Item>(),
          out MeshData _,
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(call => {
        var plate = new MeshData(4, 4);
        plate.AddVertex(3.5f / 16, 0, 3.5f / 16, 0, 0);
        plate.AddVertex(12.5f / 16, 1 / 16f, 12.5f / 16, 0, 0);
        call[1] = plate;
      });
    var drawn = new List<float[]>();
    World
      .ClientApi.Render.UploadMultiTextureMesh(
        Arg.Do<MeshData>(mesh => {
          if (mesh.VerticesCount == 2)
            drawn.Add([.. mesh.xyz.Take(6).Select(v => v * 16)]);
        })
      )
      .Returns(_ => new MultiTextureMeshRef([], []));
    Scene scene = new Scene(World).Built();
    ClientTwin twin = ClientTwin.Stand(World, scene.Shear)[0];
    twin.DrawMotion();
    Assert.Empty(drawn);

    scene.Player.Interact(Scene.Pos, scene.Stack("game:metalplate-copper", 1));
    twin.Sync();
    twin.DrawMotion();
    scene.Shear.MarkDirty();
    twin.Sync();
    twin.DrawMotion();

    Assert.Equal([3.5f, 10, -1, 12.5f, 11, 8], Assert.Single(drawn));
  }
}
