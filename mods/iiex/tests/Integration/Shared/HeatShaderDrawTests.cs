using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Motion;
using ExpandedLib.Rendering;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Ladle;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What each live draw of hot metal hands its shader: a surface and a puddle the colour held from
/// 1200 C, a work piece the colour unheld, both a vertex glow from 550 C to its full at 1060 C.</summary>
public class HeatShaderDrawTests {
  private sealed class HotItem(float tempC) : Item {
    public override float GetTemperature(
      IWorldAccessor world,
      ItemStack itemstack
    ) => tempC;
  }

  private static ItemStack Hot(float tempC) =>
    new(
      new HotItem(tempC) {
        Code = new AssetLocation("game:ingot-iron"),
        Textures = new Dictionary<string, CompositeTexture> {
          ["all"] = new CompositeTexture(
            new AssetLocation("game:block/metal/ingot/iron")
          ) {
            Baked = new BakedCompositeTexture { TextureSubId = 3 },
          },
        },
      }
    );

  internal static (ICoreClientAPI Api, IShaderProgram Work) Client() {
    ICoreClientAPI api = Substitute.For<ICoreClientAPI>();
    api.Render.GetOrLoadTexture(Arg.Any<AssetLocation>()).Returns(7);
    api.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(Substitute.For<MeshRef>());
    api.World.Player.Entity.Returns(new EntityPlayer());
    IShaderProgram work = Substitute.For<IShaderProgram>();
    var core = new SurvivalCoreSystem { smithingWorkItemShader = work };
    api.ModLoader.GetModSystem<SurvivalCoreSystem>().Returns(core);
    return (api, work);
  }

  private static void Put(object target, string field, object? value) =>
    target
      .GetType()
      .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!
      .SetValue(target, value);

  private static MultiTextureMeshRef AnyMesh() =>
    (MultiTextureMeshRef)
      RuntimeHelpers.GetUninitializedObject(typeof(MultiTextureMeshRef));

  private static object? Set(IStandardShaderProgram shader, string property) =>
    shader
      .ReceivedCalls()
      .Last(call => call.GetMethodInfo().Name == "set_" + property)
      .GetArguments()[0];

  private static void AssertGlowIn(Vec4f glowIn, int colourTempC, int glow) {
    float[] color = ColorUtil.GetIncandescenceColorAsColor4f(colourTempC);
    Assert.Equal(
      [color[0], color[1], color[2], glow / 255f],
      new[] { glowIn.R, glowIn.G, glowIn.B, glowIn.A }
    );
  }

  private static void AssertSurface(ICoreClientAPI api, float tempC, int glow) {
    IStandardShaderProgram shader = api.Render.StandardShader;
    AssertGlowIn(
      (Vec4f)Set(shader, "RgbaGlowIn")!,
      (int)Math.Min(tempC, 1200f),
      glow
    );
    Assert.Equal(glow, Set(shader, "ExtraGlow"));
    Assert.Equal(1, Set(shader, "TempGlowMode"));
    Assert.Equal(ColorUtil.WhiteArgbVec, Set(shader, "RgbaTint"));
  }

  internal static void AssertWork(IShaderProgram work, float tempC, int glow) {
    Dictionary<string, object?> uniforms = work.ReceivedCalls()
      .Where(call => call.GetMethodInfo().Name == "Uniform")
      .ToDictionary(
        call => (string)call.GetArguments()[0]!,
        call => call.GetArguments()[1]
      );
    AssertGlowIn((Vec4f)uniforms["rgbaGlowIn"]!, (int)tempC, glow);
    Assert.Equal(glow, uniforms["extraGlow"]);
    Assert.Equal(0, uniforms["tempGlowMode"]);
    Assert.Equal(ColorUtil.WhiteArgbVec, uniforms["rgbaTint"]);
    work.Received(1).Use();
    work.Received(1).Stop();
  }

  // Draws the one part by the motion layer's opaque pass, in view, and asserts the anvil's shader was told the heat.
  internal static void AssertWorkDrawn(MotionPart part, float tempC, int glow) {
    var (api, work) = Client();
    api.ObjectCache.Returns(new Dictionary<string, object>());
    var culler = new FrustumCulling();
    culler.UpdateViewDistance(128);
    Cuboidd box = part.Reach;
    var eye = new Vec3d(box.X1, box.Y1, box.Z1);
    culler.CalcFrustumEquations(
      eye.AsBlockPos,
      [0.001, 0, 0, 0, 0, 0.001, 0, 0, 0, 0, 0.001, 0, 0, 0, 0, 1],
      [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -eye.X, -eye.Y, -eye.Z, 1]
    );
    api.Render.DefaultFrustumCuller.Returns(culler);
    api.World.Player.Entity.CameraPos = eye;
    MotionRenderer renderer = MotionRenderer.For(api);
    renderer.Add(part);

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    AssertWork(work, tempC, glow);
  }

  public static TheoryData<float, int> Heats =>
    new()
    {
      { 20f, 0 },
      { 600f, 25 },
      { 900f, 175 },
      { 1250f, 255 },
      { 1500f, 255 },
    };

  [Theory]
  [MemberData(nameof(Heats))]
  public void A_puddle_sets_the_metal_s_heat(float tempC, int glow) {
    var (api, _) = Client();
    var renderer = new PuddleRenderer(new BlockPos(0, 0, 0), api) {
      FillRatio = 0.5f,
      Temperature = tempC,
      MetalStack = Hot(tempC),
    };
    var box = new Cuboidf(0f, 0f, 0f, 16f, 2f, 16f);
    renderer.SetShape(
      new PuddleShapes.Entry(
        new Shape(),
        [.. Enumerable.Repeat(new[] { box }, PuddleShapes.LevelCount)],
        [.. Enumerable.Repeat(new[] { 0 }, PuddleShapes.LevelCount)]
      )
    );

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    AssertSurface(api, tempC, glow);
  }

  [Theory]
  [MemberData(nameof(Heats))]
  public void A_shank_ladle_sets_the_metal_s_heat(float tempC, int glow) {
    var (api, _) = Client();
    var renderer = new ShankLadleSurfaceRenderer(
      new BlockPos(0, 0, 0),
      api,
      new Block { Code = new AssetLocation("iiex:shankladle") },
      "riveted"
    ) {
      Units = 10,
      MaxUnits = 20,
      Temperature = tempC,
      MetalStack = Hot(tempC),
    };
    Put(renderer, "_mesh", Substitute.For<MeshRef>());

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    AssertSurface(api, tempC, glow);
  }

  [Theory]
  [MemberData(nameof(Heats))]
  public void A_ladle_sets_the_metal_s_heat(float tempC, int glow) {
    var (api, _) = Client();
    var renderer = new LadleSurfaceRenderer(
      new BlockPos(0, 0, 0),
      api,
      new Block { Code = new AssetLocation("iiex:ladle") }
    ) {
      Level = 1f,
      Temperature = tempC,
      Stack = Hot(tempC),
    };
    Put(renderer, "_metal", Substitute.For<MeshRef>());

    renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    AssertSurface(api, tempC, glow);
  }
}
