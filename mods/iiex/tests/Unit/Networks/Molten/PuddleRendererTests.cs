using System.Linq;
using System.Threading.Tasks;
using IronIndustryExpanded.Networks.Molten.Puddles;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>When the puddle's meshes reach the GPU: only on the render thread, never from the tesselation thread.</summary>
public class PuddleRendererTests {
  private static PuddleShapes.Entry Entry() {
    var box = new Cuboidf(0f, 0f, 0f, 16f, 2f, 16f);
    return new PuddleShapes.Entry(
      new Shape(),
      [.. Enumerable.Repeat(new[] { box }, PuddleShapes.LevelCount)],
      [.. Enumerable.Repeat(new[] { 0 }, PuddleShapes.LevelCount)]
    );
  }

  // Fails when SetShape uploads at once: the chunk tesselation thread calls it, holds no GL context, and gets back
  // meshes the renderer later draws as uninitialized.
  [Fact]
  public void A_shape_set_from_another_thread_uploads_nothing_until_a_frame_is_drawn() {
    var capi = Substitute.For<ICoreClientAPI>();
    var renderer = new PuddleRenderer(new BlockPos(3, 4, 5), capi);

    Task.Run(() => renderer.SetShape(Entry())).Wait();

    capi.Render.DidNotReceive().UploadMesh(Arg.Any<MeshData>());

    renderer.OnRenderFrame(0f, EnumRenderStage.Opaque);

    capi.Render.Received(PuddleShapes.LevelCount)
      .UploadMesh(Arg.Any<MeshData>());
  }

  // Fails when a frame uploads the pending shape again after it was taken: the six meshes upload once per shape.
  [Fact]
  public void A_shape_is_uploaded_once() {
    var capi = Substitute.For<ICoreClientAPI>();
    var renderer = new PuddleRenderer(new BlockPos(3, 4, 5), capi);
    renderer.SetShape(Entry());

    renderer.OnRenderFrame(0f, EnumRenderStage.Opaque);
    renderer.OnRenderFrame(0f, EnumRenderStage.Opaque);

    capi.Render.Received(PuddleShapes.LevelCount)
      .UploadMesh(Arg.Any<MeshData>());
  }

  // Fails when the replaced meshes stay alive: a newer shape disposes the six it replaces.
  [Fact]
  public void A_newer_shape_disposes_the_meshes_it_replaces() {
    var capi = Substitute.For<ICoreClientAPI>();
    var refs = new System.Collections.Generic.List<MeshRef>();
    capi.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(_ => {
        var r = Substitute.For<MeshRef>();
        refs.Add(r);
        return r;
      });
    var renderer = new PuddleRenderer(new BlockPos(0, 0, 0), capi);

    renderer.SetShape(Entry());
    renderer.OnRenderFrame(0f, EnumRenderStage.Opaque);
    renderer.SetShape(Entry());
    renderer.OnRenderFrame(0f, EnumRenderStage.Opaque);

    Assert.Equal(2 * PuddleShapes.LevelCount, refs.Count);
    foreach (MeshRef old in refs.Take(PuddleShapes.LevelCount))
      old.Received(1).Dispose();
    foreach (MeshRef current in refs.Skip(PuddleShapes.LevelCount))
      current.DidNotReceive().Dispose();
  }
}
