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
  // The plate meshes uploaded to the client, each with the corners it was drawn at, voxels.
  private List<(float[] Corners, MultiTextureMeshRef Upload)> Uploads() {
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
    var drawn = new List<(float[], MultiTextureMeshRef)>();
    World
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(call => {
        var mesh = call.Arg<MeshData>();
        var upload = new MultiTextureMeshRef([], []);
        if (mesh.VerticesCount == 2)
          drawn.Add(([.. mesh.xyz.Take(6).Select(v => v * 16)], upload));
        return upload;
      });
    return drawn;
  }

  // Fails when a plate laid in the jaw is not drawn there on the client, or is drawn again while it stays.
  [Fact]
  public void A_laid_plate_is_drawn_once_on_the_lower_blade() {
    var drawn = Uploads();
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

    Assert.Equal([3.5f, 10, -1, 12.5f, 11, 8], Assert.Single(drawn).Corners);
  }

  // Fails when the plate's mesh stays in the jaw after the last cut.
  [Fact]
  public void The_plate_is_no_longer_drawn_once_it_is_cut() {
    var drawn = Uploads();
    Scene scene = new Scene(World).Built().Turning();
    ClientTwin twin = ClientTwin.Stand(World, scene.Shear)[0];
    scene.Player.Interact(Scene.Pos, scene.Stack("game:metalplate-copper", 1));
    twin.Sync();
    twin.DrawMotion();
    MultiTextureMeshRef upload = Assert.Single(drawn).Upload;
    Assert.False(upload.Disposed);

    scene.Hold(60, () => scene.Shear.Piece == null);
    Assert.Null(scene.Shear.Piece);
    twin.Sync();
    twin.DrawMotion();

    Assert.True(upload.Disposed);
    Assert.Single(drawn);
  }
}
