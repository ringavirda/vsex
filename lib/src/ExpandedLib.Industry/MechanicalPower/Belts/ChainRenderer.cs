using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.MechanicalPower;

/// <summary>Draws a chain's <see cref="ChainMesh"/> between two points that move: the foot of the mesh at the foot,
/// the whole turned to point at the head and never stretched, each mesh in the light of the cell its middle is in.
/// Its owner registers it for the Opaque stage and disposes it; it throws no shadow and keeps moving at any
/// distance.</summary>
public class ChainRenderer : IRenderer {
  private readonly ICoreClientAPI _api;
  private readonly int _textureId;
  private readonly Func<Vec3d?> _foot;
  private readonly Func<Vec3d?> _head;
  private readonly Matrixf _modelMat = new();
  private readonly List<(MeshRef Mesh, float Middle)> _cells = [];

  /// <summary>Render order within the stage.</summary>
  public double RenderOrder => 0.5;

  /// <summary>Not read by the game.</summary>
  public int RenderRange => 24;

  /// <summary>Uploads the meshes; runs on the client main thread. A chain of another length takes another
  /// renderer.</summary>
  /// <param name="api">The client API.</param>
  /// <param name="meshes">The meshes <see cref="ChainMesh.Build"/> returns, their normals in the vertex flags; not
  /// kept.</param>
  /// <param name="textureId">The texture the meshes' UVs lie in, as the block atlas the link was tesselated against
  /// gives it.</param>
  /// <param name="foot">The chain's foot in world blocks, read once a frame on the client main thread; <c>null</c>
  /// draws nothing.</param>
  /// <param name="head">The point the chain runs toward, in world blocks and over the foot, read as
  /// <paramref name="foot"/> is; <c>null</c> draws nothing.</param>
  public ChainRenderer(
    ICoreClientAPI api,
    IReadOnlyList<MeshData> meshes,
    int textureId,
    Func<Vec3d?> foot,
    Func<Vec3d?> head
  ) {
    _api = api;
    _textureId = textureId;
    _foot = foot;
    _head = head;
    foreach (MeshData mesh in meshes)
      _cells.Add((api.Render.UploadMesh(mesh), ChainMesh.MiddleY(mesh)));
  }

  /// <summary>Draws the chain when both ends are given.</summary>
  public void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    if (_foot() is not { } foot || _head() is not { } head)
      return;

    IRenderAPI render = _api.Render;
    Vec3d camPos = _api.World.Player.Entity.CameraPos;
    double dx = head.X - foot.X,
      dy = head.Y - foot.Y,
      dz = head.Z - foot.Z;
    double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);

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
    shader.NormalShaded = 1;
    // The shared shader keeps the last drawer's tint and glow.
    shader.RgbaTint = ColorUtil.WhiteArgbVec;
    shader.TempGlowMode = 0;
    shader.ExtraGlow = 0;
    shader.RgbaGlowIn = new Vec4f(0f, 0f, 0f, 0f);
    render.BindTexture2d(_textureId);

    // Takes +y onto the line from the foot to the head.
    shader.ModelMatrix = _modelMat
      .Identity()
      .Translate(foot.X - camPos.X, foot.Y - camPos.Y, foot.Z - camPos.Z)
      .RotateX((float)Math.Atan2(dz, dy))
      .RotateZ(-(float)Math.Asin(dx / length))
      .Values;
    shader.ViewMatrix = render.CameraMatrixOriginf;
    shader.ProjectionMatrix = render.CurrentProjectionMatrix;

    foreach ((MeshRef mesh, float middle) in _cells) {
      double along = middle / length;
      shader.RgbaLightIn = _api.World.BlockAccessor.GetLightRGBs(
        (int)Math.Floor(foot.X + dx * along),
        (int)Math.Floor(foot.Y + dy * along),
        (int)Math.Floor(foot.Z + dz * along)
      );
      render.RenderMesh(mesh);
    }
    shader.Stop();
    render.GlEnableCullFace();
  }

  /// <summary>Unregisters from the Opaque stage, where the owner registers it, and frees the meshes.</summary>
  public void Dispose() {
    _api.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
    foreach ((MeshRef mesh, _) in _cells)
      mesh.Dispose();
    _cells.Clear();
  }
}
