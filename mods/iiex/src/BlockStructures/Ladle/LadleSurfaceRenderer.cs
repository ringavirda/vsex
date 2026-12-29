using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockStructures.Ladle.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Ladle;

/// <summary>Draws the bath of a static ladle: the shape's surface panels in the bath's metal or slag texture and glow,
/// at the height the fill gives. Client only.</summary>
public class LadleSurfaceRenderer : IRenderer {
  private readonly ICoreClientAPI _api;
  private readonly BlockPos _pos;
  private readonly float _rotationY;
  private readonly MeshRef? _metal;
  private readonly MeshRef? _slag;
  private readonly Matrixf _model = new();
  private AssetLocation? _textureName;

  /// <summary>The bath's fill fraction, 0 to 1.</summary>
  public float Level;

  /// <summary>Bath temperature in C, drives the glow.</summary>
  public float Temperature;

  /// <summary>The metal or slag whose texture is drawn; <c>null</c> hides the surface.</summary>
  public ItemStack? Stack;

  /// <summary>Whether the slag panels are drawn in place of the metal's.</summary>
  public bool Slag;

  /// <inheritdoc/>
  public double RenderOrder => 0.5;

  /// <inheritdoc/>
  public int RenderRange => 24;

  /// <summary>Creates the renderer for the ladle block <paramref name="block"/> whose principal stands at
  /// <paramref name="pos"/>; the panels turn with the block's shape rotation.</summary>
  public LadleSurfaceRenderer(BlockPos pos, ICoreClientAPI api, Block block) {
    _pos = pos;
    _api = api;
    _rotationY = (block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;
    var whole = new TextureAtlasPosition {
      x1 = 0f,
      y1 = 0f,
      x2 = 1f,
      y2 = 1f,
    };
    _metal = Upload(
      ShankLadleSurface.Mesh(
        api,
        block,
        whole,
        0,
        BlockLadle.MetalSurfaceElements
      )
    );
    _slag = Upload(
      ShankLadleSurface.Mesh(
        api,
        block,
        whole,
        0,
        BlockLadle.SlagSurfaceElements
      )
    );
  }

  /// <summary>Voxels the surface of <paramref name="region"/> stands below its drawn height at
  /// <paramref name="level"/>: 0 full, the region's travel empty.</summary>
  internal static float Drop(SurfaceRegion region, float level) =>
    region.Fill!.Travel * (1f - GameMath.Clamp(level, 0f, 1f));

  private MeshRef? Upload(MeshData? mesh) =>
    mesh == null ? null : _api.Render.UploadMesh(mesh);

  /// <inheritdoc/>
  public void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    MeshRef? mesh = Slag ? _slag : _metal;
    if (mesh == null || Stack == null)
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
      _pos.Y + 1,
      _pos.Z
    );
    HeatShader.Surface(_api, shader, Stack, Temperature);

    if (!MoltenRenderer.BindMetalTexture(render, Stack, ref _textureName)) {
      shader.Stop();
      render.GlEnableCullFace();
      return;
    }

    shader.ModelMatrix = _model
      .Identity()
      .Translate(_pos.X - camPos.X, _pos.Y - camPos.Y, _pos.Z - camPos.Z)
      .Translate(0.5f, 0f, 0.5f)
      .RotateY(_rotationY)
      .Translate(-0.5f, 0f, -0.5f)
      .Translate(
        0f,
        -Drop(Slag ? BlockLadle.SlagSurface : BlockLadle.MetalSurface, Level)
          / 16f,
        0f
      )
      .Values;
    shader.ViewMatrix = render.CameraMatrixOriginf;
    shader.ProjectionMatrix = render.CurrentProjectionMatrix;
    render.RenderMesh(mesh);
    shader.Stop();
    render.GlEnableCullFace();
  }

  /// <summary>Unregisters the renderer and frees its meshes.</summary>
  public void Dispose() {
    _api.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
    _metal?.Dispose();
    _slag?.Dispose();
  }
}
