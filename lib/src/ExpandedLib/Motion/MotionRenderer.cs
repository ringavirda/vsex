using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace ExpandedLib.Motion;

/// <summary>Draws the moving parts of every machine of a client: parts of one mesh and one glow in one instanced call
/// an atlas page, each part by itself into the shadow maps, which the game has no instanced shader for, a hot work
/// piece by itself with the standard shader, which shows its heat, and a smithing work item by itself with the anvil's
/// shader.</summary>
/// <remarks>Main thread only. A part out of view costs no pose, light or draw. The game's <c>instanced</c> shader has
/// no blending: a see-through face draws whole, or not at all below a tenth. A hot work piece is drawn without
/// blending too.</remarks>
internal sealed class MotionRenderer : IRenderer {
  internal const string CacheKey = "exlib-motion-renderer";

  // Parts a frame whose light is read again where they stand; with more drawn, each waits its turn.
  private const int LightsPerFrame = 64;

  private static readonly EnumRenderStage[] Stages =
  [
    EnumRenderStage.Before,
    EnumRenderStage.Opaque,
    EnumRenderStage.ShadowFar,
    EnumRenderStage.ShadowNear,
  ];

  private readonly ICoreClientAPI _capi;
  private readonly MotionView _view;
  private readonly Dictionary<(MeshData Mesh, int Glow), Group> _groups = [];
  private readonly List<MotionPart> _seen = [];
  private readonly List<MotionPart> _hot = [];
  private readonly List<MotionPart> _items = [];
  private readonly List<(MotionPart Part, int Level)> _relit = [];
  private readonly float[] _matrix = new float[16];
  private readonly float[] _sun = new float[16];
  private readonly float[] _mvp = new float[16];
  private IShaderProgram? _program;
  private int _casters;
  private int _count;

  private MotionRenderer(ICoreClientAPI capi) {
    _capi = capi;
    _view = MotionView.For(capi);
    foreach (EnumRenderStage stage in Stages)
      capi.Event.RegisterRenderer(this, stage, "exlibmotion");
  }

  /// <summary>The renderer of one client, made and registered on first use.</summary>
  internal static MotionRenderer For(ICoreClientAPI capi) =>
    ObjectCacheUtil.GetOrCreate(capi, CacheKey, () => new MotionRenderer(capi));

  public double RenderOrder => 0.5;

  public int RenderRange => 100;

  /// <summary>Raised once a frame before anything is drawn, with the seconds since the last one, 0 while the
  /// game is paused.</summary>
  internal event System.Action<float>? Stepped;

  /// <summary>Calls an atlas page the parts take when all are in view.</summary>
  internal int GroupCount => _groups.Count;

  /// <summary>Draws <paramref name="part"/> from the next frame on, until <see cref="Remove"/>.</summary>
  internal void Add(MotionPart part) {
    part.Glow = part.AskGlow();
    Put(part);
  }

  private void Put(MotionPart part) {
    var key = (part.Mesh, part.Glow);
    if (!_groups.TryGetValue(key, out Group? group))
      _groups[key] = group = new Group(
        new InstancedMesh(_capi, Glowing(part.Mesh, part.Glow))
      );
    group.Parts.Add(part);
    _count++;
    if (part.Upload != null)
      _casters++;
  }

  /// <summary>Stops drawing <paramref name="part"/>; one not held is ignored. Remove a part before its meshes are
  /// given up.</summary>
  internal void Remove(MotionPart part) {
    var key = (part.Mesh, part.Glow);
    if (
      !_groups.TryGetValue(key, out Group? group) || !group.Parts.Remove(part)
    )
      return;
    _count--;
    if (part.Upload != null)
      _casters--;
    if (group.Parts.Count > 0)
      return;
    group.Mesh.Dispose();
    _groups.Remove(key);
  }

  /// <summary>Sets the glow of a part that is drawn. Each level in use holds an upload of the mesh, so give a glow
  /// that fades few steps.</summary>
  /// <param name="part">A part given to <see cref="Add"/>.</param>
  /// <param name="level">0 to 255, added to the glow of the shape's own faces.</param>
  internal void Glow(MotionPart part, int level) {
    if (part.Glow == level)
      return;
    Remove(part);
    part.Glow = level;
    Put(part);
  }

  public void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    if (stage == EnumRenderStage.Before) {
      foreach (Group group in _groups.Values)
        foreach (MotionPart part in group.Parts)
          part.NextFrame();
      Stepped?.Invoke(ClientFrame.Dt(_capi, deltaTime));
      Relight();
      return;
    }
    if (_groups.Count == 0 || stage != EnumRenderStage.Opaque && _casters == 0)
      return;
    _capi.Render.GlDisableCullFace();
    if (stage == EnumRenderStage.Opaque)
      DrawOpaque();
    else
      DrawShadows(stage);
    _capi.Render.GlEnableCullFace();
  }

  // Gathered first: a changed level moves a part to another group.
  private void Relight() {
    _relit.Clear();
    foreach (Group group in _groups.Values)
      foreach (MotionPart part in group.Parts) {
        int level = part.AskGlow();
        if (level != part.Glow)
          _relit.Add((part, level));
      }
    foreach ((MotionPart part, int level) in _relit)
      Glow(part, level);
  }

  private void DrawOpaque() {
    IRenderAPI render = _capi.Render;
    Vec3d camera = _capi.World.Player.Entity.CameraPos;
    if (_program == null || _program.Disposed)
      _program = _capi.Shader.GetProgramByName("instanced");
    render.GlToggleBlend(false);
    _program.Use();
    _program.Uniform("rgbaFogIn", render.FogColor);
    _program.Uniform("rgbaAmbientIn", render.AmbientColor);
    _program.Uniform("fogMinIn", render.FogMin);
    _program.Uniform("fogDensityIn", render.FogDensity);
    _program.UniformMatrix("projectionMatrix", render.CurrentProjectionMatrix);
    _program.UniformMatrix("modelViewMatrix", render.CameraMatrixOriginf);
    MotionView.Eye eye = _view.Look();
    int every = (_count + LightsPerFrame - 1) / LightsPerFrame;
    foreach (Group group in _groups.Values) {
      See(group, eye, EnumRenderStage.Opaque);
      for (int i = _seen.Count - 1; i >= 0; i--)
        if (_seen[i].WorkTempC != null) {
          (_seen[i].WorkItem ? _items : _hot).Add(_seen[i]);
          _seen.RemoveAt(i);
        }
      if (_seen.Count == 0)
        continue;
      group.Mesh.Reserve(_seen.Count);
      for (int i = 0; i < _seen.Count; i++) {
        _seen[i].Matrix(camera, _matrix);
        group.Mesh.Write(i, _seen[i].Light(every), _matrix);
      }
      group.Mesh.Draw(_program, _seen.Count);
    }
    _program.Stop();
    if (_hot.Count > 0)
      DrawHot(camera);
    if (_items.Count > 0)
      DrawWorkItems(camera);
  }

  private void DrawWorkItems(Vec3d camera) {
    IRenderAPI render = _capi.Render;
    foreach (MotionPart part in _items) {
      part.Matrix(camera, _matrix);
      IShaderProgram program = HeatShader.BeginWork(
        _capi,
        part.WorkTempC!.Value,
        part.Light()
      );
      program.UniformMatrix("modelMatrix", _matrix);
      program.UniformMatrix("viewMatrix", render.CameraMatrixOriginf);
      program.UniformMatrix("projectionMatrix", render.CurrentProjectionMatrix);
      render.RenderMultiTextureMesh(part.Upload, "tex");
      HeatShader.EndWork(_capi, program);
    }
    _items.Clear();
  }

  private void DrawHot(Vec3d camera) {
    IRenderAPI render = _capi.Render;
    BlockPos first = _hot[0].Cell;
    IStandardShaderProgram shader = render.PreparedStandardShader(
      first.X,
      first.Y,
      first.Z
    );
    shader.ViewMatrix = render.CameraMatrixOriginf;
    shader.ProjectionMatrix = render.CurrentProjectionMatrix;
    foreach (MotionPart part in _hot) {
      part.Matrix(camera, _matrix);
      shader.ModelMatrix = _matrix;
      shader.RgbaLightIn = part.Light();
      HeatShader.Work(shader, part.WorkTempC!.Value);
      render.RenderMultiTextureMesh(part.Upload!, "tex");
    }
    shader.Stop();
    _hot.Clear();
  }

  // The shadow map's own program is in use, with the sun's view on the matrix stacks.
  private void DrawShadows(EnumRenderStage stage) {
    IRenderAPI render = _capi.Render;
    Vec3d camera = _capi.World.Player.Entity.CameraPos;
    // The game answers both matrices in one array of its own, so the first is copied before the second is asked.
    render.CurrentProjectionMatrix.CopyTo(_sun, 0);
    Mat4f.Mul(_sun, _sun, render.CurrentModelviewMatrix);
    IShaderProgram program = render.CurrentActiveShader;
    program.Uniform("origin", 0f, 0f, 0f);
    MotionView.Eye eye = _view.Look();
    foreach (Group group in _groups.Values) {
      See(group, eye, stage);
      foreach (MotionPart part in _seen) {
        part.Matrix(camera, _matrix);
        program.UniformMatrix("mvpMatrix", Mat4f.Mul(_mvp, _sun, _matrix));
        render.RenderMultiTextureMesh(part.Upload!, "tex2d");
      }
    }
  }

  private void See(Group group, in MotionView.Eye eye, EnumRenderStage stage) {
    _seen.Clear();
    foreach (MotionPart part in group.Parts)
      if (
        (stage == EnumRenderStage.Opaque || part.Upload != null)
        && MotionView.Sees(eye.Culler, part.Reach, stage)
      ) {
        part.TakePose(eye);
        _seen.Add(part);
      }
  }

  private static MeshData Glowing(MeshData mesh, int level) {
    MeshData own = mesh.Clone();
    for (int i = 0; i < own.VerticesCount; i++)
      own.Flags[i] =
        own.Flags[i] & ~VertexFlags.GlowLevelBitMask
        | Math.Min(255, (own.Flags[i] & VertexFlags.GlowLevelBitMask) + level);
    return own;
  }

  public void Dispose() {
    Stepped = null;
    foreach (EnumRenderStage stage in Stages)
      _capi.Event.UnregisterRenderer(this, stage);
    foreach (Group group in _groups.Values)
      group.Mesh.Dispose();
    _groups.Clear();
    _casters = 0;
    _count = 0;
    _capi.ObjectCache.Remove(CacheKey);
  }

  private sealed record Group(InstancedMesh Mesh) {
    public List<MotionPart> Parts { get; } = [];
  }
}
