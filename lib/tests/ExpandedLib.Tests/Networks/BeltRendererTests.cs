using System;
using System.Collections.Generic;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The strap's travel between frames, <see cref="BeltRenderer.Travel"/>, and the shader state it draws with.</summary>
public class BeltRendererTests {
  private const float Tolerance = 1e-4f;

  // Fails when the turn is not scaled by the travel per radian.
  [Fact]
  public void Travel_follows_the_turn() {
    Assert.Equal(0.2f, BeltRenderer.Travel(0f, 1f, 1.1f, 2f), Tolerance);
  }

  // Fails when the angle's wrap from 2 pi to 0 is read as a turn of almost a whole revolution back.
  [Fact]
  public void Travel_crosses_the_wrap_forward() {
    float turn = 0.05f + MathF.Tau - 6.2f;

    Assert.Equal(turn, BeltRenderer.Travel(0f, 6.2f, 0.05f, 1f), Tolerance);
  }

  // Fails when a standing angle still moves the strap.
  [Fact]
  public void Travel_stands_while_the_angle_stands() {
    Assert.Equal(0.3f, BeltRenderer.Travel(0.3f, 2f, 2f, 5f), Tolerance);
  }

  // Fails when a turn back is wrapped forward as well: 0.5 - 0.2 stays above 0.5.
  [Fact]
  public void Travel_turns_back() {
    Assert.Equal(0.3f, BeltRenderer.Travel(0.5f, 1f, 0.9f, 2f), Tolerance);
  }

  // A client whose shader was left glowing by the last drawer, with a texture, a camera and an uploaded mesh.
  private static (
    ICoreClientAPI Api,
    IStandardShaderProgram Shader
  ) GlowLeftOn() {
    ICoreClientAPI api = Substitute.For<ICoreClientAPI>();
    api.Render.GetOrLoadTexture(Arg.Any<AssetLocation>()).Returns(7);
    api.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(Substitute.For<MeshRef>());
    api.World.Player.Entity.Returns(
      new EntityPlayer { CameraPos = new Vec3d() }
    );
    api.World.Player.PlayerUID.Returns(Guid.NewGuid().ToString());
    api.ObjectCache.Returns(new Dictionary<string, object>());
    IStandardShaderProgram shader = api.Render.StandardShader;
    shader.TempGlowMode = 1;
    shader.ExtraGlow = 255;
    shader.ClearReceivedCalls();
    return (api, shader);
  }

  private static void AssertUnlit(IStandardShaderProgram shader) {
    shader.Received().RgbaTint = ColorUtil.WhiteArgbVec;
    shader.Received().TempGlowMode = 0;
    shader.Received().ExtraGlow = 0;
    shader.Received().RgbaGlowIn = Arg.Is<Vec4f>(v => v.W == 0f);
  }

  // Fails when the belt draws with the glow a molten surface left on the shared shader (mutant: the four resets
  // before RgbaLightIn removed, or any one of them).
  [Fact]
  public void A_belt_draws_unlit_after_a_glowing_drawer() {
    var (api, shader) = GlowLeftOn();
    var renderer = new BeltRenderer(
      api,
      new BlockPos(0, 0, 0),
      new AssetLocation("game:block/leather/plain")
    );
    renderer.SetMesh(new MeshData(4, 6, false, true, true, true));

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    AssertUnlit(shader);
  }

  // Fails when the belt asks for no shading (mutant: NormalShaded = 0).
  [Fact]
  public void A_belt_is_shaded_by_its_faces() {
    var (api, shader) = GlowLeftOn();
    var renderer = new BeltRenderer(
      api,
      new BlockPos(0, 0, 0),
      new AssetLocation("game:block/leather/plain")
    );
    renderer.SetMesh(new MeshData(4, 6, false, true, true, true));

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    shader.Received().NormalShaded = 1;
  }

  // Fails when the drawn strap keeps its first UV offset while the drive angle turns (mutant: Advance does not
  // write Phase, or Drive's angle is never read).
  [Fact]
  public void A_belt_in_a_megablock_scrolls_with_its_shafts_angle() {
    var (api, _) = GlowLeftOn();
    var renderer = new BeltRenderer(
      api,
      new BlockPos(0, 0, 0),
      new AssetLocation("game:block/leather/plain")
    );
    MeshData mesh = BeltMesh.Build(
      EnumAxis.X,
      new BeltAnchor(new Vec3f(4f, 3f, 12f), 2f),
      new BeltAnchor(new Vec3f(4f, 9f, 12f), 1f)
    );
    renderer.SetMesh(mesh);
    float v0 = mesh.Uv[1];
    float angle = 0f;
    renderer.Drive(() => angle, 2f);
    MeshData? sent = null;
    api.Render.When(r => r.UpdateMesh(Arg.Any<MeshRef>(), Arg.Any<MeshData>()))
      .Do(c => sent = c.Arg<MeshData>());

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);
    angle = 0.1f;
    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    Assert.Equal(0.2f, renderer.Phase, Tolerance);
    Assert.NotNull(sent);
    Assert.Equal(v0 - 0.2f, sent!.Uv[1], Tolerance);
  }

  // Strap eight cells along z. Mutants: no pause test; default 48; Reach one cell; Place without the rotation.
  [Theory]
  [InlineData(null, 0f, 100.0, true)]
  [InlineData("48", 0f, 100.0, false)]
  [InlineData("48", 0f, 55.0, true)]
  [InlineData("48", 0f, -55.0, false)]
  [InlineData("48", 180f, -55.0, true)]
  public void A_belt_travels_unless_its_strap_is_past_the_pause(
    string? blocks,
    float turnDeg,
    double eyeZ,
    bool travels
  ) {
    var (api, _) = GlowLeftOn();
    if (blocks != null)
      ExPreferences.SetForPlayer(
        api.World.Player.PlayerUID,
        "motionpause",
        blocks
      );
    api.World.Player.Entity.CameraPos.Set(0.5, 0.5, eyeZ);
    var renderer = new BeltRenderer(
      api,
      new BlockPos(0, 0, 0),
      new AssetLocation("game:block/leather/plain")
    ) {
      BlockRotationDeg = new Vec3f(0f, turnDeg, 0f),
    };
    renderer.SetMesh(
      BeltMesh.Build(EnumAxis.X, new Vec3i(0, 0, 8), 0.5f, 0.5f)
    );
    float angle = 0f;
    renderer.Drive(() => angle, 2f);

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);
    angle = 0.1f;
    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    api.Render.Received(travels ? 1 : 0)
      .UpdateMesh(Arg.Any<MeshRef>(), Arg.Any<MeshData>());
  }

  // Fails when the block's rotation is not applied about the cell centre (mutant: the BlockRotationDeg branch removed).
  [Fact]
  public void A_belt_in_a_megablock_turns_with_the_blocks_rotation() {
    var (api, shader) = GlowLeftOn();
    var renderer = new BeltRenderer(
      api,
      new BlockPos(0, 0, 0),
      new AssetLocation("game:block/leather/plain")
    ) {
      BlockRotationDeg = new Vec3f(0f, 90f, 0f),
    };
    renderer.SetMesh(new MeshData(4, 6, false, true, true, true));
    float[]? model = null;
    shader.ModelMatrix = Arg.Do<float[]>(m => model = (float[])m.Clone());

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    // The cell's origin corner after a quarter turn about its centre: (0, 0, 0) lands on (0, 0, 1).
    Assert.NotNull(model);
    Assert.Equal(0f, model![12], Tolerance);
    Assert.Equal(0f, model[13], Tolerance);
    Assert.Equal(1f, model[14], Tolerance);
  }
}
