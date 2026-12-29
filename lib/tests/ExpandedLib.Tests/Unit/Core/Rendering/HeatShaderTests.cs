using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests.Rendering;

/// <summary>What a live surface of metal sets on the standard shader: the game's colour held from 1200 C, a
/// vertex glow from 550 C to its full at 1060 C.</summary>
public class HeatShaderTests {
  private static ICoreClientAPI Client() {
    ICoreClientAPI api = Substitute.For<ICoreClientAPI>();
    api.Render.GetOrLoadTexture(Arg.Any<AssetLocation>()).Returns(7);
    api.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(Substitute.For<MeshRef>());
    api.World.Player.Entity.Returns(new EntityPlayer());
    api.BlockTextureAtlas.GetAverageColor(3)
      .Returns(ColorUtil.ColorFromRgba(10, 20, 30, 255));
    return api;
  }

  private static ItemStack Metal() =>
    new(
      new Item {
        Textures = new Dictionary<string, CompositeTexture> {
          ["all"] = new CompositeTexture(
            new AssetLocation("game:block/metal/ingot/iron")
          ) {
            Baked = new BakedCompositeTexture { TextureSubId = 3 },
          },
        },
      }
    );

  private static object? Set(IStandardShaderProgram shader, string property) =>
    shader
      .ReceivedCalls()
      .Last(call => call.GetMethodInfo().Name == "set_" + property)
      .GetArguments()[0];

  private static void AssertSurface(
    IStandardShaderProgram shader,
    float tempC,
    int glow
  ) {
    float[] color = ColorUtil.GetIncandescenceColorAsColor4f(
      (int)Math.Min(tempC, 1200f)
    );
    var glowIn = (Vec4f)Set(shader, "RgbaGlowIn")!;
    Assert.Equal(
      [color[0], color[1], color[2], glow / 255f],
      new[] { glowIn.R, glowIn.G, glowIn.B, glowIn.A }
    );
    Assert.Equal(glow, Set(shader, "ExtraGlow"));
    Assert.Equal(1, Set(shader, "TempGlowMode"));
    Assert.Equal(ColorUtil.WhiteArgbVec, Set(shader, "RgbaTint"));
    var average = (Vec4f)Set(shader, "AverageColor")!;
    Vec4f expected = ColorUtil.ToRGBAVec4f(
      ColorUtil.ColorFromRgba(10, 20, 30, 255)
    );
    Assert.Equal(
      [expected.R, expected.G, expected.B, expected.A],
      new[] { average.R, average.G, average.B, average.A }
    );
  }

  [Theory]
  [InlineData(20f, 0)]
  [InlineData(600f, 25)]
  [InlineData(900f, 175)]
  [InlineData(1250f, 255)]
  [InlineData(1500f, 255)]
  public void A_surface_sets_the_metal_s_heat(float tempC, int glow) {
    ICoreClientAPI api = Client();
    var surface = new MoltenRenderer(
      new BlockPos(0, 0, 0),
      api,
      [new Cuboidf(7f, 0f, 0f, 9f, 16f, 16f)]
    ) {
      FillRatio = 0.5f,
      Temperature = tempC,
      MetalStack = Metal(),
    };

    surface.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    AssertSurface(api.Render.StandardShader, tempC, glow);
  }

  [Theory]
  [InlineData(20f, 0)]
  [InlineData(600f, 25)]
  [InlineData(900f, 175)]
  [InlineData(1250f, 255)]
  [InlineData(1500f, 255)]
  public void A_stream_sets_the_metal_s_heat(float tempC, int glow) {
    ICoreClientAPI api = Client();
    var stream = new MoltenStreamRenderer(
      new BlockPos(0, 0, 0),
      api,
      new MoltenSpout(new Vec3f(8f, 16f, 8f), 2f, 2f, 2f),
      0f
    ) {
      Visible = true,
      Temperature = tempC,
      MetalStack = Metal(),
    };

    stream.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    AssertSurface(api.Render.StandardShader, tempC, glow);
  }

  // Fails when the glow of a temperature already drawn is built again, or held and unheld share one.
  [Fact]
  public void A_temperature_drawn_again_allocates_nothing() {
    int glow = HeatGlow.Vertex(1300f);
    Vec4f held = HeatShader.GlowIn(1300f, glow, held: true);
    Vec4f free = HeatShader.GlowIn(1300f, glow, held: false);
    Assert.Equal(ColorUtil.GetIncandescenceColorAsColor4f(1200)[2], held.B);
    Assert.Equal(ColorUtil.GetIncandescenceColorAsColor4f(1300)[2], free.B);

    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 100; i++) {
      HeatShader.GlowIn(1300f, glow, held: true);
      HeatShader.GlowIn(1300f, glow, held: false);
    }
    Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
  }

  // Fails when every draw of a work piece asks the mod loader for the survival mod again.
  [Fact]
  public void A_client_s_work_shader_is_found_once() {
    ICoreClientAPI api = Client();
    IShaderProgram program = Substitute.For<IShaderProgram>();
    api.ModLoader.GetModSystem<SurvivalCoreSystem>()
      .Returns(new SurvivalCoreSystem { smithingWorkItemShader = program });
    api.ModLoader.ClearReceivedCalls();

    Assert.Same(program, HeatShader.BeginWork(api, 900f, new Vec4f()));
    Assert.Same(program, HeatShader.BeginWork(api, 900f, new Vec4f()));

    api.ModLoader.Received(1).GetModSystem<SurvivalCoreSystem>();
  }
}
