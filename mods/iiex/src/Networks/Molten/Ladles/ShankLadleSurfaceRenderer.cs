using System.Collections.Generic;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Ladles;

/// <summary>Draws the glowing metal disc of a placed or parked shank ladle, the shape's own surface element raised to the level its units give.</summary>
public class ShankLadleSurfaceRenderer : IRenderer {
  private readonly ICoreClientAPI _api;
  private readonly BlockPos _pos;
  private readonly float _rotationY;
  private readonly string _construction;
  private readonly MeshRef? _mesh;
  private readonly Matrixf _model = new();
  private readonly Block _block;
  private readonly Dictionary<string, MeshRef?> _covers = [];
  private AssetLocation? _textureName;

  /// <summary>Units of metal held; 0 hides the surface.</summary>
  public int Units;

  /// <summary>Capacity the level is measured against, in units.</summary>
  public int MaxUnits;

  /// <summary>The fuel of the cover drawn over the metal (<see cref="LadleCover.Charcoal"/> or <see cref="LadleCover.Coke"/>); <c>null</c> draws none.</summary>
  public string? Cover;

  /// <summary>Metal temperature in C, drives the glow.</summary>
  public float Temperature;

  /// <summary>The metal whose texture is drawn; <c>null</c> hides the surface.</summary>
  public ItemStack? MetalStack;

  /// <inheritdoc/>
  public double RenderOrder => 0.5;

  /// <inheritdoc/>
  public int RenderRange => 24;

  /// <summary>Creates the renderer for the ladle block <paramref name="block"/> standing at <paramref name="pos"/>; the disc turns with the block's shape rotation.</summary>
  public ShankLadleSurfaceRenderer(
    BlockPos pos,
    ICoreClientAPI api,
    Block block,
    string construction
  ) {
    _pos = pos;
    _api = api;
    _construction = construction;
    _block = block;
    _rotationY = (block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;
    var whole = new TextureAtlasPosition {
      x1 = 0f,
      y1 = 0f,
      x2 = 1f,
      y2 = 1f,
    };
    MeshData? mesh = ShankLadleSurface.Mesh(api, block, whole, 0);
    _mesh = mesh == null ? null : api.Render.UploadMesh(mesh);
  }

  /// <inheritdoc/>
  public void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    if (_mesh == null || Units <= 0 || MetalStack == null)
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

    _model
      .Identity()
      .Translate(_pos.X - camPos.X, _pos.Y - camPos.Y, _pos.Z - camPos.Z)
      .Translate(0.5f, 0f, 0.5f)
      .RotateY(_rotationY)
      .Translate(-0.5f, 0f, -0.5f)
      .Translate(
        0f,
        ShankLadleSurface.FillOffset(Units, MaxUnits, _construction) / 16f,
        0f
      );
    float[] coverModel = (float[])_model.Values.Clone();
    float scale = ShankLadleSurface.SurfaceScale(
      Units,
      MaxUnits,
      _construction
    );
    SurfaceAxis axis = ShankLadleSurface.Axis(_construction);
    float axisX = axis.X / 16f;
    float axisZ = axis.Z / 16f;
    shader.ModelMatrix = _model
      .Translate(axisX, 0f, axisZ)
      .Scale(scale, 1f, scale)
      .Translate(-axisX, 0f, -axisZ)
      .Values;
    shader.ViewMatrix = render.CameraMatrixOriginf;
    shader.ProjectionMatrix = render.CurrentProjectionMatrix;
    render.RenderMesh(_mesh);
    if (Cover != null && CoverRef(Cover) is { } bed) {
      shader.TempGlowMode = 0;
      shader.RgbaGlowIn = new Vec4f(0f, 0f, 0f, 0f);
      shader.ModelMatrix = coverModel;
      render.BindTexture2d(_api.BlockTextureAtlas.AtlasTextures[0].TextureId);
      render.RenderMesh(bed);
    }
    shader.Stop();
    render.GlEnableCullFace();
  }

  private MeshRef? CoverRef(string fuel) {
    if (!_covers.TryGetValue(fuel, out MeshRef? bed)) {
      MeshData? mesh = ShankLadleSurface.CoverMesh(_api, _block, fuel);
      bed = mesh == null ? null : _api.Render.UploadMesh(mesh);
      _covers[fuel] = bed;
    }
    return bed;
  }

  /// <summary>Unregisters the renderer and frees its mesh.</summary>
  public void Dispose() {
    _api.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
    _mesh?.Dispose();
    foreach (MeshRef? bed in _covers.Values)
      bed?.Dispose();
  }
}
