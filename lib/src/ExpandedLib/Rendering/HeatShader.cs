using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Rendering;

/// <summary>Sets the shaders of a live draw to show heat, by the curve of <see cref="HeatGlow"/>. Client only,
/// on the render thread.</summary>
public static class HeatShader {
  // By whole degree, the step the game's colour takes and finer than the glow's.
  private static readonly ConcurrentDictionary<(int, bool), Vec4f> Glows = [];

  // The game finds a mod system by a query that allocates.
  private static readonly ConditionalWeakTable<
    ICoreClientAPI,
    SurvivalCoreSystem
  > Survival = [];

  /// <summary>Sets the standard shader to draw a surface or stream of <paramref name="stack"/>'s metal at
  /// <paramref name="tempC"/>: untinted, the game's temperature glow mode, its colour held from
  /// <see cref="HeatGlow.HoldC"/>.</summary>
  /// <param name="capi">The client, for the average colour of the metal's texture in the block atlas.</param>
  /// <param name="shader">The standard shader in use. Its tint, average colour, temperature glow mode, glow colour
  /// and extra glow are set.</param>
  /// <param name="stack">The metal drawn: an item with a texture, or a block, baked into the atlas.</param>
  /// <param name="tempC">Degrees C.</param>
  public static void Surface(
    ICoreClientAPI capi,
    IStandardShaderProgram shader,
    ItemStack stack,
    float tempC
  ) {
    shader.RgbaTint = ColorUtil.WhiteArgbVec;
    shader.AverageColor = ColorUtil.ToRGBAVec4f(
      capi.BlockTextureAtlas.GetAverageColor(
        (stack.Item?.FirstTexture ?? stack.Block.FirstTextureInventory)
          .Baked
          .TextureSubId
      )
    );
    shader.TempGlowMode = 1;
    int glow = HeatGlow.Vertex(tempC);
    shader.RgbaGlowIn = GlowIn(tempC, glow, held: true);
    shader.ExtraGlow = glow;
  }

  /// <summary>Sets the standard shader to draw a work piece at <paramref name="tempC"/>, whose colour is not held
  /// and goes white.</summary>
  /// <param name="shader">The standard shader in use. Its temperature glow mode, glow colour and extra glow are
  /// set.</param>
  /// <param name="tempC">Degrees C.</param>
  public static void Work(IStandardShaderProgram shader, float tempC) {
    int glow = HeatGlow.Vertex(tempC);
    shader.TempGlowMode = 0;
    shader.RgbaGlowIn = GlowIn(tempC, glow, held: false);
    shader.ExtraGlow = glow;
  }

  /// <summary>Starts the game's anvil work-item shader for a piece at <paramref name="tempC"/>, its colour not
  /// held, with the scene's uniforms, and turns face culling off. The caller sets <c>modelMatrix</c>,
  /// <c>viewMatrix</c> and <c>projectionMatrix</c>, draws, and calls <see cref="EndWork"/>.</summary>
  /// <param name="capi">The client; the game's survival mod must be loaded.</param>
  /// <param name="tempC">Degrees C.</param>
  /// <param name="light">The light at the piece, from the block accessor.</param>
  /// <returns>The shader in use.</returns>
  public static IShaderProgram BeginWork(
    ICoreClientAPI capi,
    float tempC,
    Vec4f light
  ) {
    IRenderAPI render = capi.Render;
    render.GlDisableCullFace();
    if (!Survival.TryGetValue(capi, out SurvivalCoreSystem? survival)) {
      survival = capi.ModLoader.GetModSystem<SurvivalCoreSystem>();
      Survival.Add(capi, survival);
    }
    IShaderProgram prog = survival.smithingWorkItemShader;
    int glow = HeatGlow.Vertex(tempC);
    prog.Use();
    prog.Uniform("rgbaAmbientIn", render.AmbientColor);
    prog.Uniform("rgbaFogIn", render.FogColor);
    prog.Uniform("fogMinIn", render.FogMin);
    prog.Uniform("dontWarpVertices", 0);
    prog.Uniform("addRenderFlags", 0);
    prog.Uniform("fogDensityIn", render.FogDensity);
    prog.Uniform("rgbaTint", ColorUtil.WhiteArgbVec);
    prog.Uniform("rgbaLightIn", light);
    prog.Uniform("rgbaGlowIn", GlowIn(tempC, glow, held: false));
    prog.Uniform("extraGlow", glow);
    prog.Uniform("tempGlowMode", 0);
    return prog;
  }

  /// <summary>Hands the model matrix back to the scene and stops <paramref name="prog"/>.</summary>
  /// <param name="capi">The client.</param>
  /// <param name="prog">The shader <see cref="BeginWork"/> returned.</param>
  public static void EndWork(ICoreClientAPI capi, IShaderProgram prog) {
    prog.UniformMatrix("modelMatrix", capi.Render.CurrentModelviewMatrix);
    prog.Stop();
  }

  // The vec is shared between callers and not to be changed.
  internal static Vec4f GlowIn(float tempC, int glow, bool held) {
    var key = ((int)tempC, held);
    if (!Glows.TryGetValue(key, out Vec4f? glowIn)) {
      float[] color = HeatGlow.Color(tempC, held);
      Glows[key] = glowIn = new Vec4f(
        color[0],
        color[1],
        color[2],
        glow / 255f
      );
    }
    return glowIn;
  }
}
