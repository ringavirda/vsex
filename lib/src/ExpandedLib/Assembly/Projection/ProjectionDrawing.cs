using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Assembling;

/// <summary>One mesh of a see-through body: the id of the atlas page its UVs read, its origin from the camera, in blocks, and the rotation about its cell's middle, null for none.</summary>
internal readonly record struct ProjectedMesh(
  MeshRef Mesh,
  int Texture,
  double X,
  double Y,
  double Z,
  float[]? Frame = null
);

/// <summary>The drawing a placement projection shares: the translucent ghost of a block, the flange rings, and the standard shader they draw through. Owns the GPU meshes and the white texture it uploads; client side, render thread only.</summary>
internal sealed class ProjectionDrawing(ICoreClientAPI capi) : IDisposable {
  // The blended pass's distance from the eye over the depth pass's: under 1 so the Less depth test passes without speckle,
  // and near enough 1 that (1 - ratio) times the distance stays under a part's thinnest wall, or what is behind shows.
  private const float BlendedScale = 0.9995f;

  // Opacity of a see-through body, 0..1.
  private const float BodyAlpha = 0.7f;

  // Share of white laid over a body's textures, 0..1.
  private const float Wash = 0.1f;

  // As Wash, for a refused body, whose tint then turns the washed texture red.
  private const float RefusedWash = 0.5f;

  // As Wash, for the ghost of a part about to be fitted, accepted or refused.
  private const float FittedWash = 0.55f;

  // Opacity of a flange ring, 0..1.
  private const float RingAlpha = 0.55f;

  // Tint of a refused body, each channel 0..1.
  private static readonly Vec3f Red = new(1f, 0.27f, 0.24f);

  private readonly Dictionary<
    int,
    (string Worn, MultiTextureMeshRef Mesh)
  > _ghosts = [];
  private readonly Dictionary<MeshData, MultiTextureMeshRef> _meshGhosts = new(
    ReferenceEqualityComparer.Instance
  );
  private readonly Dictionary<MeshData, MultiTextureMeshRef> _fitGhosts = new(
    ReferenceEqualityComparer.Instance
  );
  private readonly Matrixf _model = new();
  private readonly MeshRef?[] _rings = new MeshRef?[6];
  private MeshRef? _cell;
  private LoadedTexture? _white;

  internal LoadedTexture White() {
    if (_white == null) {
      _white = new LoadedTexture(capi) { Width = 1, Height = 1 };
      capi.Render.LoadOrUpdateTextureFromRgba(
        [ColorUtil.WhiteArgb],
        false,
        0,
        ref _white
      );
    }
    return _white;
  }

  internal IStandardShaderProgram Begin(BlockPos cell) {
    IRenderAPI render = capi.Render;
    IStandardShaderProgram shader = render.PreparedStandardShader(
      cell.X,
      cell.Y,
      cell.Z
    );
    shader.ViewMatrix = render.CameraMatrixOriginf;
    shader.ProjectionMatrix = render.CurrentProjectionMatrix;
    shader.RgbaLightIn = new Vec4f(1, 1, 1, 1);
    shader.RgbaAmbientIn = new Vec3f(1, 1, 1);
    shader.AlphaTest = 0.05f;
    return shader;
  }

  /// <summary>Draws every atlas page of <paramref name="mesh"/> as one see-through body, with the origin at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) from the camera; see <see cref="DrawProjected(IStandardShaderProgram, IReadOnlyList{ProjectedMesh}, bool)"/>.</summary>
  internal void DrawProjected(
    IStandardShaderProgram shader,
    MultiTextureMeshRef mesh,
    bool refused,
    double x,
    double y,
    double z
  ) => DrawProjected(shader, [.. Pages(mesh, x, y, z, null)], refused);

  /// <summary>As <see cref="DrawProjected(IStandardShaderProgram, MultiTextureMeshRef, bool, double, double, double)"/>, washed pale as a part about to be fitted.</summary>
  internal void DrawFitted(
    IStandardShaderProgram shader,
    MultiTextureMeshRef mesh,
    bool refused,
    double x,
    double y,
    double z
  ) => Body(shader, [.. Pages(mesh, x, y, z, null)], refused, FittedWash);

  /// <summary>Draws the meshes of a fit as one pale see-through body at the cell at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) from the camera, each at its place and in its frame. A mesh is uploaded on first use and disposed by the first call that leaves it out.</summary>
  internal void DrawFit(
    IStandardShaderProgram shader,
    IReadOnlyList<HandFitMesh> meshes,
    bool refused,
    double x,
    double y,
    double z
  ) => DrawMeshes(shader, meshes, refused, x, y, z, FittedWash);

  /// <summary>As <see cref="DrawFit"/>, washed as a part about to be laid.</summary>
  internal void DrawLaid(
    IStandardShaderProgram shader,
    IReadOnlyList<HandFitMesh> meshes,
    bool refused,
    double x,
    double y,
    double z
  ) =>
    DrawMeshes(shader, meshes, refused, x, y, z, refused ? RefusedWash : Wash);

  private void DrawMeshes(
    IStandardShaderProgram shader,
    IReadOnlyList<HandFitMesh> meshes,
    bool refused,
    double x,
    double y,
    double z,
    float wash
  ) {
    var used = new HashSet<MeshData>(ReferenceEqualityComparer.Instance);
    var parts = new List<ProjectedMesh>();
    foreach (HandFitMesh part in meshes) {
      used.Add(part.Mesh);
      if (!_fitGhosts.TryGetValue(part.Mesh, out MultiTextureMeshRef? uploaded))
        _fitGhosts[part.Mesh] = uploaded = Upload(part.Mesh);
      parts.AddRange(
        Pages(
          uploaded,
          x + part.Place.X,
          y + part.Place.Y,
          z + part.Place.Z,
          part.Frame
        )
      );
    }
    Body(shader, parts, refused, wash);
    foreach (
      MeshData stale in _fitGhosts.Keys.Where(k => !used.Contains(k)).ToList()
    ) {
      _fitGhosts[stale].Dispose();
      _fitGhosts.Remove(stale);
    }
  }

  private static IEnumerable<ProjectedMesh> Pages(
    MultiTextureMeshRef mesh,
    double x,
    double y,
    double z,
    float[]? frame
  ) =>
    mesh.meshrefs.Select(
      (page, i) => new ProjectedMesh(page, mesh.textureids[i], x, y, z, frame)
    );

  /// <summary>Draws <paramref name="parts"/> as one see-through body in their own textures: their depth first, then the blended faces a hair nearer the camera, so only the nearest faces show; restores the color mask, depth mask, blend, overlay and light.</summary>
  /// <param name="shader">The shader <see cref="Begin"/> returned.</param>
  /// <param name="refused">True tints the body red.</param>
  internal void DrawProjected(
    IStandardShaderProgram shader,
    IReadOnlyList<ProjectedMesh> parts,
    bool refused
  ) => Body(shader, parts, refused, refused ? RefusedWash : Wash);

  private void Body(
    IStandardShaderProgram shader,
    IReadOnlyList<ProjectedMesh> parts,
    bool refused,
    float wash
  ) {
    if (parts.Count == 0)
      return;
    IRenderAPI render = capi.Render;
    shader.NormalShaded = 1;
    shader.Uniform("lightPosition", Light(parts[0].X + 0.5, parts[0].Z + 0.5));
    shader.RgbaTint = refused
      ? new Vec4f(Red.X, Red.Y, Red.Z, BodyAlpha)
      : new Vec4f(1, 1, 1, BodyAlpha);
    shader.Tex2dOverlay2D = White().TextureId;
    shader.OverlayTextureSize = new Vec2f(1, 1);
    shader.BaseTextureSize = new Vec2f(1, 1);
    shader.BaseUvOrigin = new Vec2f(0, 0);
    shader.OverlayOpacity = wash;
    render.GlToggleBlend(true);
    render.GlColorMask(false, false, false, false);
    DrawParts(shader, parts, null);
    render.GlColorMask(true, true, true, true);
    render.GLDepthMask(false);
    DrawParts(
      shader,
      parts,
      TowardsEye(render.CameraMatrixOriginf, BlendedScale)
    );
    render.GLDepthMask(true);
    render.GlToggleBlend(false);
    shader.OverlayOpacity = 0;
    shader.Uniform("lightPosition", render.ShaderUniforms.LightPosition3D);
  }

  /// <summary>The transform that leaves every point <paramref name="ratio"/> of its distance from the eye, on the same line from it, so it keeps its place on screen.</summary>
  /// <param name="view">The view matrix drawn with, column major. Its eye may stand off the origin, as the game's does: its space has the player's feet there.</param>
  /// <param name="ratio">The share of the distance kept; under 1 moves towards the eye.</param>
  internal static float[] TowardsEye(float[] view, float ratio) {
    float[] eye = Mat4f.Invert(Mat4f.Create(), view);
    return new Matrixf()
      .Identity()
      .Translate(eye[12], eye[13], eye[14])
      .Scale(ratio, ratio, ratio)
      .Translate(-eye[12], -eye[13], -eye[14])
      .Values;
  }

  // The shader's lightPosition for a body at (x, z) blocks from the camera: level, from beside the camera, so that
  // the two upright faces of a box in view differ and its top is the brightest.
  private static Vec3f Light(double x, double z) {
    double turn = Math.Atan2(-z, -x) + Math.PI / 4;
    return new((float)(0.6 * Math.Cos(turn)), 0, (float)(0.6 * Math.Sin(turn)));
  }

  private void DrawParts(
    IStandardShaderProgram shader,
    IReadOnlyList<ProjectedMesh> parts,
    float[]? over
  ) {
    foreach (ProjectedMesh part in parts) {
      float[] model = HandAssemblyClient.GhostModel(
        part.X,
        part.Y,
        part.Z,
        part.Frame
      );
      if (over != null)
        Mat4f.Mul(model, over, model);
      shader.ModelMatrix = model;
      shader.BindTexture2D("tex", part.Texture, 0);
      capi.Render.RenderMesh(part.Mesh);
    }
  }

  /// <summary>Draws <paramref name="mesh"/> unlit and unculled in the flat white texture tinted <paramref name="color"/>, with the origin at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) from the camera; restores blend, depth mask and culling.</summary>
  /// <param name="shader">The shader <see cref="Begin"/> returned.</param>
  /// <param name="color">A <see cref="ProjectionColors"/> colour.</param>
  internal void DrawFlat(
    IStandardShaderProgram shader,
    MeshRef mesh,
    int color,
    double x,
    double y,
    double z
  ) {
    IRenderAPI render = capi.Render;
    shader.NormalShaded = 0;
    shader.RgbaTint = ProjectionColors.Tint(color);
    shader.ModelMatrix = _model.Identity().Translate(x, y, z).Values;
    shader.BindTexture2D("tex", White().TextureId, 0);
    render.GlDisableCullFace();
    render.GlToggleBlend(true);
    render.GLDepthMask(false);
    render.RenderMesh(mesh);
    render.GLDepthMask(true);
    render.GlToggleBlend(false);
    render.GlEnableCullFace();
  }

  /// <summary>The uploaded mesh of <paramref name="block"/> as <see cref="HandAssemblyClient.GhostMesh"/> builds it, in the textures <paramref name="stack"/> places it in. Kept by block id until <see cref="Dispose"/> or until the block is asked for in other textures, which disposes it.</summary>
  /// <param name="stack">The stack held, see <see cref="PaidTextures.OfStack"/>; null for the block's own textures.</param>
  internal MultiTextureMeshRef Ghost(Block block, ItemStack? stack = null) {
    PaidTextures worn = PaidTextures.OfStack(block, stack);
    if (_ghosts.TryGetValue(block.Id, out var kept)) {
      if (kept.Worn == worn.Key)
        return kept.Mesh;
      kept.Mesh.Dispose();
    }
    MultiTextureMeshRef uploaded = Upload(
      HandAssemblyClient.GhostMesh(capi, block, worn)
    );
    _ghosts[block.Id] = (worn.Key, uploaded);
    return uploaded;
  }

  /// <summary>The uploaded <paramref name="mesh"/>, kept by instance until <see cref="Dispose"/>.</summary>
  internal MultiTextureMeshRef Ghost(MeshData mesh) {
    if (!_meshGhosts.TryGetValue(mesh, out MultiTextureMeshRef? uploaded))
      _meshGhosts[mesh] = uploaded = Upload(mesh);
    return uploaded;
  }

  private MultiTextureMeshRef Upload(MeshData mesh) =>
    capi.Render.UploadMultiTextureMesh(mesh);

  /// <summary>Draws the see-through ring on each given face, with the cell at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) from the camera.</summary>
  /// <param name="shader">The shader <see cref="Begin"/> returned.</param>
  /// <param name="rings">The faces to ring; amber where <c>Open</c>, green where not.</param>
  internal void DrawRings(
    IStandardShaderProgram shader,
    IEnumerable<(BlockFacing Face, bool Open)> rings,
    double x,
    double y,
    double z
  ) {
    IRenderAPI render = capi.Render;
    shader.NormalShaded = 0;
    shader.BindTexture2D("tex", White().TextureId, 0);
    shader.ModelMatrix = _model.Identity().Translate(x, y, z).Values;
    render.GlDisableCullFace();
    render.GlToggleBlend(true);
    render.GLDepthMask(false);
    foreach ((BlockFacing face, bool open) in rings) {
      _rings[face.Index] ??= render.UploadMesh(HandAssemblyMarks.Ring(face));
      Vec4f tint = HandAssemblyMarks.Color(open);
      tint.W = RingAlpha;
      shader.RgbaTint = tint;
      render.RenderMesh(_rings[face.Index]);
    }
    render.GLDepthMask(true);
    render.GlToggleBlend(false);
    render.GlEnableCullFace();
  }

  /// <summary>Draws the outline of the cell at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) from the camera over everything before it, so a cell in the ground shows too.</summary>
  /// <param name="shader">The shader <see cref="Begin"/> returned.</param>
  /// <param name="open">Amber when true, green when false.</param>
  internal void DrawCell(
    IStandardShaderProgram shader,
    bool open,
    double x,
    double y,
    double z
  ) {
    _cell ??= capi.Render.UploadMesh(HandAssemblyMarks.Outline());
    capi.Render.GLDisableDepthTest();
    DrawFlat(
      shader,
      _cell,
      ProjectionColors.Marked(
        open ? ProjectionColors.Open : ProjectionColors.Joined
      ),
      x,
      y,
      z
    );
    capi.Render.GLEnableDepthTest();
  }

  public void Dispose() {
    _cell?.Dispose();
    foreach (MeshRef? ring in _rings)
      ring?.Dispose();
    _white?.Dispose();
    foreach (var ghost in _ghosts.Values)
      ghost.Mesh.Dispose();
    _ghosts.Clear();
    foreach (MultiTextureMeshRef ghost in _meshGhosts.Values)
      ghost.Dispose();
    _meshGhosts.Clear();
    foreach (MultiTextureMeshRef ghost in _fitGhosts.Values)
      ghost.Dispose();
    _fitGhosts.Clear();
  }
}
