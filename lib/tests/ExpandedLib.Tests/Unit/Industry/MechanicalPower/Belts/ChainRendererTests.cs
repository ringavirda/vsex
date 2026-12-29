using System;
using ExpandedLib.Industry.MechanicalPower;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Where <see cref="ChainRenderer"/> draws its meshes and the shader state it draws with.</summary>
public class ChainRendererTests {
  private const float Tolerance = 1e-4f;

  private static (ICoreClientAPI Api, IStandardShaderProgram Shader) Client() {
    ICoreClientAPI api = Substitute.For<ICoreClientAPI>();
    api.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(_ => Substitute.For<MeshRef>());
    api.World.Player.Entity.Returns(
      new EntityPlayer { CameraPos = new Vec3d(2, 3, 4) }
    );
    IStandardShaderProgram shader = Substitute.For<IStandardShaderProgram>();
    api.Render.StandardShader.Returns(shader);
    return (api, shader);
  }

  // A mesh whose vertices stand between two heights in blocks.
  private static MeshData Mesh(float from, float to) {
    MeshData mesh = new(4, 6, false, true, true, true);
    mesh.AddVertex(0f, from, 0f, 0f, 0f);
    mesh.AddVertex(0f, to, 0f, 1f, 1f);
    return mesh;
  }

  private static ChainRenderer Chain(
    ICoreClientAPI api,
    Vec3d? foot,
    Vec3d? head
  ) => new(api, [Mesh(0f, 1f), Mesh(1f, 2f)], 7, () => foot, () => head);

  private static Vec3f Drawn(float[] model, float y) {
    var m = new Matrixf();
    model.CopyTo(m.Values, 0);
    Vec4f at = m.TransformVector(new Vec4f(0f, y, 0f, 1f));
    return new Vec3f(at.X, at.Y, at.Z);
  }

  // Three slants, the head nearer or farther than the mesh is long. Fails when the turn is left out, when it is
  // about the head, or when the mesh is stretched to the head.
  [Theory]
  [InlineData(1.0, 9.0, 0.0)]
  [InlineData(0.0, 4.0, -3.0)]
  [InlineData(-2.0, 6.0, 3.0)]
  public void The_foot_is_on_the_foot_and_the_axis_runs_through_the_head(
    double dx,
    double dy,
    double dz
  ) {
    var (api, shader) = Client();
    var foot = new Vec3d(10.375, 20.75, 30.25);
    ChainRenderer renderer = Chain(api, foot, foot.AddCopy(dx, dy, dz));
    float[]? model = null;
    shader.ModelMatrix = Arg.Do<float[]>(m => model = (float[])m.Clone());

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    Assert.NotNull(model);
    Vec3f start = Drawn(model!, 0f);
    Assert.Equal(8.375f, start.X, Tolerance);
    Assert.Equal(17.75f, start.Y, Tolerance);
    Assert.Equal(26.25f, start.Z, Tolerance);
    double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
    Vec3f end = Drawn(model!, 5f);
    Assert.Equal((float)(start.X + 5 * dx / length), end.X, Tolerance);
    Assert.Equal((float)(start.Y + 5 * dy / length), end.Y, Tolerance);
    Assert.Equal((float)(start.Z + 5 * dz / length), end.Z, Tolerance);
  }

  [Theory]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public void Nothing_is_drawn_while_an_end_is_missing(bool foot, bool head) {
    var (api, _) = Client();
    ChainRenderer renderer = Chain(
      api,
      foot ? new Vec3d(0, 0, 0) : null,
      head ? new Vec3d(0, 9, 0) : null
    );

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    api.Render.DidNotReceive().RenderMesh(Arg.Any<MeshRef>());
  }

  // The middles stand 0.5 and 1.5 along a chain slanted to (3, 4, 0): cells (10, 20, 30) and (11, 21, 30). Fails when
  // every mesh takes the foot's light, or the height is read straight up the foot.
  [Fact]
  public void Each_mesh_draws_in_the_light_of_its_own_cell() {
    var (api, shader) = Client();
    var low = new Vec4f(0.1f, 0f, 0f, 0f);
    var high = new Vec4f(0.9f, 0f, 0f, 0f);
    api.World.BlockAccessor.GetLightRGBs(10, 20, 30).Returns(low);
    api.World.BlockAccessor.GetLightRGBs(11, 21, 30).Returns(high);
    var lights = new System.Collections.Generic.List<Vec4f>();
    Vec4f? light = null;
    shader.RgbaLightIn = Arg.Do<Vec4f>(v => light = v);
    api.Render.When(r => r.RenderMesh(Arg.Any<MeshRef>()))
      .Do(_ => lights.Add(light!));

    Chain(api, new Vec3d(10.375, 20.375, 30.5), new Vec3d(13.375, 24.375, 30.5))
      .OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    Assert.Equal([low, high], lights);
  }

  // Fails when the chain draws with the glow a molten surface left on the shared shader.
  [Fact]
  public void A_chain_draws_unlit_in_the_texture_given() {
    var (api, shader) = Client();

    Chain(api, new Vec3d(), new Vec3d(0, 9, 0))
      .OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    api.Render.Received().BindTexture2d(7);
    shader.Received().RgbaTint = ColorUtil.WhiteArgbVec;
    shader.Received().TempGlowMode = 0;
    shader.Received().ExtraGlow = 0;
    shader.Received().RgbaGlowIn = Arg.Is<Vec4f>(v => v.W == 0f);
  }

  // Fails when the chain asks for no shading (mutant: NormalShaded = 0).
  [Fact]
  public void A_chain_is_shaded_by_its_faces() {
    var (api, shader) = Client();

    Chain(api, new Vec3d(), new Vec3d(0, 9, 0))
      .OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    shader.Received().NormalShaded = 1;
  }

  // Fails when a mesh is left uploaded or the renderer stays registered.
  [Fact]
  public void Disposing_frees_every_mesh_and_unregisters() {
    var (api, _) = Client();
    var refs = new System.Collections.Generic.List<MeshRef>();
    api.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(_ => {
        refs.Add(Substitute.For<MeshRef>());
        return refs[^1];
      });
    ChainRenderer renderer = Chain(api, new Vec3d(), new Vec3d(0, 9, 0));

    renderer.Dispose();

    Assert.Equal(2, refs.Count);
    Assert.All(refs, r => r.Received().Dispose());
    api.Event.Received().UnregisterRenderer(renderer, EnumRenderStage.Opaque);
  }
}
