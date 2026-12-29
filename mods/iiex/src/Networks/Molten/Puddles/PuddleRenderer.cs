using System.Threading;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Puddles;

/// <summary>Draws a floor puddle's metal at its fill level: one mesh per level, a fixed 1 px surface, glowing by temperature. Client only.</summary>
public class PuddleRenderer : IRenderer {
  private readonly ICoreClientAPI _api;
  private readonly BlockPos _pos;
  private readonly Matrixf _modelMat = new();
  private MeshRef[] _levels = [];
  private AssetLocation? _textureName;
  private PuddleShapes.Entry? _pending;

  /// <summary>Fill ratio in [0, 1]; 0 hides the puddle.</summary>
  public float FillRatio;

  /// <summary>Metal temperature in C, drives the glow; a hardened puddle sits under the glow threshold.</summary>
  public float Temperature;

  /// <summary>The metal whose texture is drawn; <c>null</c> hides the puddle.</summary>
  public ItemStack? MetalStack;

  public double RenderOrder => 0.5;
  public int RenderRange => 24;

  public PuddleRenderer(BlockPos pos, ICoreClientAPI api) {
    _pos = pos;
    _api = api;
  }

  /// <summary>
  /// Queues <paramref name="entry"/> to replace the meshes; they are uploaded at the next frame drawn, on the render thread,
  /// so this may be called from the tesselation thread, which has no GL context.
  /// </summary>
  public void SetShape(PuddleShapes.Entry entry) =>
    Interlocked.Exchange(ref _pending, entry);

  private void Upload(PuddleShapes.Entry entry) {
    var levels = new MeshRef[PuddleShapes.LevelCount];
    for (int i = 0; i < levels.Length; i++)
      levels[i] = _api.Render.UploadMesh(
        PuddleMesh.Build(entry.Levels[i], entry.Sides[i], _pos.X, _pos.Z)
      );
    DisposeMeshes();
    _levels = levels;
  }

  public void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    if (Interlocked.Exchange(ref _pending, null) is { } entry)
      Upload(entry);
    if (_levels.Length == 0 || FillRatio <= 0f || MetalStack == null)
      return;

    IRenderAPI render = _api.Render;
    Vec3d camPos = _api.World.Player.Entity.CameraPos;

    render.GlDisableCullFace();
    IStandardShaderProgram shader = render.StandardShader;
    shader.Use();

    shader.RgbaAmbientIn = render.AmbientColor;
    shader.RgbaFogIn = render.FogColor;
    shader.FogMinIn = render.FogMin;
    shader.FogDensityIn = render.FogDensity;
    shader.DontWarpVertices = 0;
    shader.AddRenderFlags = 0;
    shader.ExtraGodray = 0f;
    shader.NormalShaded = 0;
    shader.RgbaLightIn = _api.World.BlockAccessor.GetLightRGBs(
      _pos.X,
      _pos.Y,
      _pos.Z
    );

    HeatShader.Surface(_api, shader, MetalStack, Temperature);

    if (!MoltenRenderer.BindMetalTexture(render, MetalStack, ref _textureName)) {
      shader.Stop();
      render.GlEnableCullFace();
      return;
    }

    shader.ModelMatrix = _modelMat
      .Identity()
      .Translate(_pos.X - camPos.X, _pos.Y - camPos.Y, _pos.Z - camPos.Z)
      .Values;
    shader.ViewMatrix = render.CameraMatrixOriginf;
    shader.ProjectionMatrix = render.CurrentProjectionMatrix;

    render.RenderMesh(_levels[PuddleShapes.LevelOf(FillRatio) - 1]);
    shader.Stop();
    render.GlEnableCullFace();
  }

  public void Dispose() {
    _api.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
    _pending = null;
    DisposeMeshes();
  }

  private void DisposeMeshes() {
    foreach (MeshRef mesh in _levels)
      mesh.Dispose();
    _levels = [];
  }
}
