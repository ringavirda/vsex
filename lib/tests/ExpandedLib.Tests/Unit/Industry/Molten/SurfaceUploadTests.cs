using System.Collections.Generic;
using ExpandedLib.Industry.Molten;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>When a surface renderer takes its meshes to the graphics card.</summary>
public class SurfaceUploadTests {
  // Fails under: a mesh uploaded as the renderer is made, or for a frame that draws nothing.
  [Fact]
  public void A_surface_never_drawn_uploads_no_mesh() {
    var api = Substitute.For<ICoreClientAPI>();
    var surface = new MoltenSurfaceRenderer(
      new BlockPos(0, 0, 0),
      api,
      [new Cuboidf(0, 0, 0, 16, 1, 16)]
    );

    surface.OnRenderFrame(0.1f, EnumRenderStage.Opaque);
    surface.Dispose();

    api.Render.DidNotReceive().UploadMesh(Arg.Any<MeshData>());
  }

  // Fails under: no upload in the frame that draws the surface.
  [Fact]
  public void A_drawn_surface_uploads_its_mesh_once_and_draws_it() {
    var api = Substitute.For<ICoreClientAPI>();
    var uploaded = Substitute.For<MeshRef>();
    api.Render.UploadMesh(Arg.Any<MeshData>()).Returns(uploaded);
    api.Render.GetOrLoadTexture(Arg.Any<AssetLocation>()).Returns(1);
    var entity = new EntityPlayer { CameraPos = new Vec3d() };
    api.World.Player.Entity.Returns(entity);
    var surface = new MoltenSurfaceRenderer(
      new BlockPos(0, 0, 0),
      api,
      [new Cuboidf(0, 0, 0, 16, 1, 16)]
    ) {
      MetalStack = new ItemStack(
        new Item {
          Code = "game:ingot-iron",
          Textures = new Dictionary<string, CompositeTexture> {
            ["metal"] = new() {
              Base = "game:block/metal/ingot/iron",
              Baked = new BakedCompositeTexture(),
            },
          },
        }
      ),
      FillRatio = 0.5f,
    };

    surface.OnRenderFrame(0.1f, EnumRenderStage.Opaque);
    surface.OnRenderFrame(0.1f, EnumRenderStage.Opaque);

    api.Render.Received(1).UploadMesh(Arg.Any<MeshData>());
    api.Render.Received(2).RenderMesh(uploaded);
    api.Render.DidNotReceive().RenderMesh(null);
    surface.Dispose();
  }
}
