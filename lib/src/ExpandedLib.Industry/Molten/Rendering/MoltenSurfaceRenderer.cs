using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Helpers;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace ExpandedLib.Industry.Molten;

/// <summary>A vertical face of molten metal at the joint of two surfaces that stand at different levels.</summary>
/// <param name="X1">World x of the face's start, in blocks.</param>
/// <param name="Z1">World z of the face's start, in blocks.</param>
/// <param name="X2">World x of the face's end; equal to <paramref name="X1"/> when the face runs along z.</param>
/// <param name="Z2">World z of the face's end; equal to <paramref name="Z1"/> when the face runs along x.</param>
/// <param name="Low">World y of the lower surface, in blocks.</param>
/// <param name="High">World y of the higher surface, in blocks.</param>
internal readonly record struct MoltenStep(
  float X1,
  float Z1,
  float X2,
  float Z2,
  float Low,
  float High
);

/// <summary>
/// Renders the glowing liquid-metal surface inside sand stations, canals, taps and ladles. Where its surface ends over or
/// against a lower surface of another renderer, in its own block or across the block's side, it draws the face down to
/// the lower one.
/// </summary>
public class MoltenSurfaceRenderer : SurfaceRenderer {
  // Surfaces closer than this in y, and edges closer than this in x or z, count as equal, in blocks.
  private const float Tolerance = 0.002f;

  private static readonly ConditionalWeakTable<
    ICoreClientAPI,
    Dictionary<(int X, int Y, int Z), List<MoltenSurfaceRenderer>>
  > Joined = new();

  private readonly (int X, int Y, int Z) _key;

  // Footprint boxes as rects in block space after the rotation: x1, z1, x2, z2 in blocks, four floats a box.
  private readonly float[] _rects;
  private readonly bool _combine;
  private readonly float _rotationY;

  // Solid boxes of the block: x1, z1, x2, z2 as rects in block space, then y1, y2 in blocks, six floats a box.
  private float[] _solids = [];
  private readonly List<MoltenStep> _steps = [];
  private readonly Matrixf _stepMat = new();
  private MeshRef? _stepMesh;
  private bool _stepMeshUploaded;

  // Derived from block JSON attributes.
  private readonly float _fillStartY;
  private readonly float _fillHeightLevels;

  /// <summary>Fill ratio in [0, 1]; 0 hides the surface entirely.</summary>
  public float FillRatio;

  /// <summary>Fill ratio in [0, 1] at the lowest z of an inclined surface's footprint; null takes
  /// <see cref="FillRatio"/>. Unused before <see cref="Incline"/>.</summary>
  public float? StartFill;

  /// <summary>Fill ratio in [0, 1] at the highest z of an inclined surface's footprint; null takes
  /// <see cref="FillRatio"/>. Unused before <see cref="Incline"/>.</summary>
  public float? EndFill;

  /// <summary>Whether an inclined surface's end at the lowest z is closed by a face down to its height at no fill.</summary>
  public bool StartFace;

  /// <summary>Whether an inclined surface's end at the highest z is closed by a face down to its height at no fill.</summary>
  public bool EndFace;

  private readonly Cuboidf[] _boxes;
  private SurfaceSlope? _slope;
  private float _startZ;
  private float _endZ;

  /// <summary>Metal temperature in C, drives the surface glow.</summary>
  public float Temperature;

  /// <summary>Optional explicit surface texture; usually derived from <see cref="MetalStack"/>.</summary>
  public AssetLocation? TextureName;

  /// <summary>The metal whose texture is drawn on the surface; <c>null</c> hides it.</summary>
  public ItemStack? MetalStack;

  public override double RenderOrder => 0.5;

  /// <summary>Creates a renderer whose surface footprint is <paramref name="footprintBoxes"/>, in 0-16 pixel space.</summary>
  /// <param name="fillStartY">Surface Y at fill ratio 0.</param>
  /// <param name="fillHeightLevels">1/16-unit steps the surface rises from ratio 0 to 1.</param>
  /// <param name="combine">True draws every footprint box at once as one surface (the arms of a bend or junction); false draws the one box the fill ratio selects.</param>
  public MoltenSurfaceRenderer(
    BlockPos pos,
    ICoreClientAPI api,
    Cuboidf[] footprintBoxes,
    float rotationY = 0f,
    float fillStartY = 0.125f,
    float fillHeightLevels = 12,
    bool combine = false
  )
    : base(pos, api, footprintBoxes, rotationY, combine) {
    _fillStartY = fillStartY;
    _fillHeightLevels = fillHeightLevels - 0.01f;

    _combine = combine;
    _boxes = [.. footprintBoxes];
    _rotationY = rotationY;
    _rects = RectsOf(footprintBoxes, rotationY);
    _key = (pos.X, pos.Y, pos.Z);
    Dictionary<(int, int, int), List<MoltenSurfaceRenderer>> at =
      Joined.GetValue(api, _ => []);
    if (!at.TryGetValue(_key, out List<MoltenSurfaceRenderer>? here))
      at[_key] = here = [];
    here.Add(this);
  }

  /// <summary>Inclines the surface along z of the footprint's frame, one plane over every footprint box.</summary>
  /// <param name="slope">The heights added at the two ends; null, or a renderer with no box, makes it level.</param>
  public void Incline(SurfaceSlope? slope) {
    _slope = _boxes.Length > 0 ? slope : null;
    if (_slope == null)
      return;
    _startZ = _boxes.Min(b => b.Z1) / 16f;
    _endZ = _boxes.Max(b => b.Z2) / 16f;
  }

  private float HeightAtFill(float fill) =>
    _fillStartY + fill * _fillHeightLevels / 16f;

  private float StartY =>
    HeightAtFill(StartFill ?? FillRatio) + (_slope?.Start ?? 0f) / 16f;

  private float EndY =>
    HeightAtFill(EndFill ?? FillRatio) + (_slope?.End ?? 0f) / 16f;

  /// <inheritdoc/>
  protected override float Pitch =>
    _slope == null ? 0f : (EndY - StartY) / (_endZ - _startZ);

  /// <summary>
  /// Names the solid parts of the block, whose faces the metal's steps do not show: a step face that stands inside a box,
  /// off its boundary, is not drawn.
  /// </summary>
  /// <param name="boxes">Solid boxes in 0-16 pixel space, in the frame the footprint boxes were given in, turned by the
  /// rotation this renderer was created with. Replaces any set before; empty clears.</param>
  public void SetSolids(Cuboidf[] boxes) {
    float[] rects = RectsOf(boxes, _rotationY);
    float[] solids = new float[6 * boxes.Length];
    for (int i = 0; i < boxes.Length; i++) {
      Array.Copy(rects, 4 * i, solids, 6 * i, 4);
      solids[6 * i + 4] = boxes[i].Y1 / 16f;
      solids[6 * i + 5] = boxes[i].Y2 / 16f;
    }
    _solids = solids;
  }

  // Whether the face from (x1, z1) to (x2, z2) between the levels low and high stands inside a solid box, off its
  // boundary across the face and within its plan along it, at a height the box reaches.
  private bool InSolid(
    float x1,
    float z1,
    float x2,
    float z2,
    float low,
    float high
  ) {
    bool alongZ = x1 == x2;
    for (int i = 0; i < _solids.Length; i += 6) {
      float bx1 = Pos.X + _solids[i],
        bz1 = Pos.Z + _solids[i + 1],
        bx2 = Pos.X + _solids[i + 2],
        bz2 = Pos.Z + _solids[i + 3];
      bool plan = alongZ
        ? x1 > bx1 + Tolerance
          && x1 < bx2 - Tolerance
          && z1 >= bz1 - Tolerance
          && z2 <= bz2 + Tolerance
        : z1 > bz1 + Tolerance
          && z1 < bz2 - Tolerance
          && x1 >= bx1 - Tolerance
          && x2 <= bx2 + Tolerance;
      if (
        plan
        && low < Pos.Y + _solids[i + 5] - Tolerance
        && high > Pos.Y + _solids[i + 4] + Tolerance
      )
        return true;
    }
    return false;
  }

  private void AddStep(
    List<MoltenStep> into,
    float x1,
    float z1,
    float x2,
    float z2,
    float low,
    float high
  ) {
    if (!InSolid(x1, z1, x2, z2, low, high))
      into.Add(new MoltenStep(x1, z1, x2, z2, low, high));
  }

  private static float[] RectsOf(Cuboidf[] boxes, float rotationY) {
    float c = MathF.Cos(rotationY);
    float s = MathF.Sin(rotationY);
    float[] rects = new float[4 * boxes.Length];
    for (int i = 0; i < boxes.Length; i++) {
      Cuboidf b = boxes[i];
      float minX = float.MaxValue,
        minZ = float.MaxValue,
        maxX = float.MinValue,
        maxZ = float.MinValue;
      for (int corner = 0; corner < 4; corner++) {
        float x = (corner % 2 == 0 ? b.X1 : b.X2) / 16f - 0.5f;
        float z = (corner < 2 ? b.Z1 : b.Z2) / 16f - 0.5f;
        float rx = 0.5f + c * x + s * z;
        float rz = 0.5f - s * x + c * z;
        minX = MathF.Min(minX, rx);
        maxX = MathF.Max(maxX, rx);
        minZ = MathF.Min(minZ, rz);
        maxZ = MathF.Max(maxZ, rz);
      }
      rects[4 * i] = minX;
      rects[4 * i + 1] = minZ;
      rects[4 * i + 2] = maxX;
      rects[4 * i + 3] = maxZ;
    }
    return rects;
  }

  // The rects the surface covers this frame: every one when combined, else the one the fill ratio selects.
  private (int First, int Count) Drawn() =>
    _combine
      ? (0, _rects.Length / 4)
      : (GameMath.Clamp(SelectMeshIndex(), 0, _rects.Length / 4 - 1), 1);

  /// <summary>World y of the surface's plane over a point in world x and z, all in blocks.</summary>
  internal float LevelAt(float x, float z) =>
    Pos.Y
    + SurfaceY
    + Pitch
      * (
        0.5f
        + MathF.Sin(_rotationY) * (x - Pos.X - 0.5f)
        + MathF.Cos(_rotationY) * (z - Pos.Z - 0.5f)
      );

  // Adds the face that closes the inclined surface at the local z of one end, over the boxes that reach it.
  private void CloseEnd(
    List<MoltenStep> into,
    float endZ,
    float height,
    float rise
  ) {
    float low = HeightAtFill(0f) + rise / 16f;
    if (height - low <= Tolerance)
      return;
    float c = MathF.Cos(_rotationY);
    float s = MathF.Sin(_rotationY);
    float z = endZ - 0.5f;
    foreach (Cuboidf box in _boxes) {
      if (box.Z1 / 16f > endZ + Tolerance || box.Z2 / 16f < endZ - Tolerance)
        continue;
      float a = box.X1 / 16f - 0.5f,
        b = box.X2 / 16f - 0.5f;
      float ax = 0.5f + c * a + s * z,
        az = 0.5f - s * a + c * z,
        bx = 0.5f + c * b + s * z,
        bz = 0.5f - s * b + c * z;
      bool alongX = MathF.Abs(bx - ax) > MathF.Abs(bz - az);
      into.Add(
        new MoltenStep(
          Pos.X + (alongX ? MathF.Min(ax, bx) : ax),
          Pos.Z + (alongX ? az : MathF.Min(az, bz)),
          Pos.X + (alongX ? MathF.Max(ax, bx) : ax),
          Pos.Z + (alongX ? az : MathF.Max(az, bz)),
          Pos.Y + low,
          Pos.Y + height
        )
      );
    }
  }

  /// <summary>
  /// Collects the faces this renderer draws now: one along each edge of its drawn surface that ends over or against a
  /// lower drawn surface of the block or of one beside it, at most a block up or down, over the length the two share;
  /// and one at each closed end of an inclined surface. None while it draws nothing.
  /// </summary>
  /// <param name="into">Receives the faces; cleared first.</param>
  internal void CollectSteps(List<MoltenStep> into) {
    into.Clear();
    if (
      !ShouldRender
      || !Joined.TryGetValue(
        Api,
        out Dictionary<(int, int, int), List<MoltenSurfaceRenderer>>? at
      )
    )
      return;

    if (_slope is { } slope) {
      if (StartFace)
        CloseEnd(into, _startZ, StartY, slope.Start);
      if (EndFace)
        CloseEnd(into, _endZ, EndY, slope.End);
    }
    (int first, int count) = Drawn();
    if (at.TryGetValue(_key, out List<MoltenSurfaceRenderer>? here))
      StepsDownTo(into, here, first, count);
    for (int side = 0; side < 4; side++) {
      int dx =
        side == 0 ? 1
        : side == 1 ? -1
        : 0;
      int dz =
        side == 2 ? 1
        : side == 3 ? -1
        : 0;
      for (int dy = -1; dy <= 1; dy++)
        if (
          at.TryGetValue(
            (_key.X + dx, _key.Y + dy, _key.Z + dz),
            out List<MoltenSurfaceRenderer>? beside
          )
        )
          StepsDownTo(into, beside, first, count);
    }
  }

  private void StepsDownTo(
    List<MoltenStep> into,
    List<MoltenSurfaceRenderer> others,
    int first,
    int count
  ) {
    for (int n = 0; n < others.Count; n++) {
      MoltenSurfaceRenderer other = others[n];
      if (other == this || !other.ShouldRender)
        continue;
      (int otherFirst, int otherCount) = other.Drawn();
      for (int i = first; i < first + count; i++)
        for (int j = otherFirst; j < otherFirst + otherCount; j++)
          Meet(into, i, other, j);
    }
  }

  // Adds a face on each edge of rect i that rect j of the other surface reaches past, outward from rect i, over the
  // length the two share along that edge, where the other stands lower at the edge's middle.
  private void Meet(
    List<MoltenStep> into,
    int i,
    MoltenSurfaceRenderer other,
    int j
  ) {
    void Drop(float x1, float z1, float x2, float z2) {
      float x = (x1 + x2) / 2f,
        z = (z1 + z2) / 2f;
      float low = other.LevelAt(x, z),
        high = LevelAt(x, z);
      if (high - low > Tolerance)
        AddStep(into, x1, z1, x2, z2, low, high);
    }

    float mx1 = Pos.X + _rects[4 * i],
      mz1 = Pos.Z + _rects[4 * i + 1],
      mx2 = Pos.X + _rects[4 * i + 2],
      mz2 = Pos.Z + _rects[4 * i + 3];
    float ox1 = other.Pos.X + other._rects[4 * j],
      oz1 = other.Pos.Z + other._rects[4 * j + 1],
      ox2 = other.Pos.X + other._rects[4 * j + 2],
      oz2 = other.Pos.Z + other._rects[4 * j + 3];

    float z1 = MathF.Max(mz1, oz1);
    float z2 = MathF.Min(mz2, oz2);
    if (z2 - z1 > Tolerance) {
      if (Reaches(ox1, ox2, mx2, outward: 1))
        Drop(mx2, z1, mx2, z2);
      if (Reaches(ox1, ox2, mx1, outward: -1))
        Drop(mx1, z1, mx1, z2);
    }
    float x1 = MathF.Max(mx1, ox1);
    float x2 = MathF.Min(mx2, ox2);
    if (x2 - x1 > Tolerance) {
      if (Reaches(oz1, oz2, mz2, outward: 1))
        Drop(x1, mz2, x2, mz2);
      if (Reaches(oz1, oz2, mz1, outward: -1))
        Drop(x1, mz1, x2, mz1);
    }
  }

  // Whether the span o1..o2 holds the edge at e, touching it included, and runs on past it in the outward direction.
  private static bool Reaches(float o1, float o2, float e, int outward) =>
    outward > 0
      ? o1 <= e + Tolerance && o2 > e + Tolerance
      : o2 >= e - Tolerance && o1 < e - Tolerance;

  protected override void DrawBeyond(
    IRenderAPI render,
    IStandardShaderProgram shader,
    Vec3d camPos
  ) {
    CollectSteps(_steps);
    if (_steps.Count == 0)
      return;

    if (!_stepMeshUploaded) {
      _stepMesh = Api.Render.UploadMesh(BuildStepQuad());
      _stepMeshUploaded = true;
    }
    for (int i = 0; i < _steps.Count; i++) {
      MoltenStep step = _steps[i];
      bool alongX = step.Z1 == step.Z2;
      float length = alongX ? step.X2 - step.X1 : step.Z2 - step.Z1;
      shader.ModelMatrix = _stepMat
        .Identity()
        .Translate(
          (step.X1 + step.X2) / 2f - camPos.X,
          (step.Low + step.High) / 2f - camPos.Y,
          (step.Z1 + step.Z2) / 2f - camPos.Z
        )
        .RotateY(alongX ? 0f : MathF.PI / 2f)
        .Scale(length / 2f, (step.High - step.Low) / 2f, 1f)
        .Values;
      render.RenderMesh(_stepMesh);
    }
  }

  // A quad in the xy plane from -1 to 1 either way, whose UV spans the whole texture.
  private static MeshData BuildStepQuad() {
    MeshData quad = QuadMeshUtil.GetQuad();
    quad.Rgba = new byte[16];
    quad.Rgba.Fill(byte.MaxValue);
    quad.Flags = new int[4];
    quad.Uv = [1f, 1f, 0f, 1f, 0f, 0f, 1f, 0f];
    return quad;
  }

  public override void Dispose() {
    if (
      Joined.TryGetValue(Api, out var at) && at.TryGetValue(_key, out var here)
    ) {
      here.Remove(this);
      if (here.Count == 0)
        at.Remove(_key);
    }
    _stepMesh?.Dispose();
    _stepMesh = null;
    _stepMeshUploaded = false;
    base.Dispose();
  }

  protected override bool ShouldRender => FillRatio > 0f && MetalStack != null;

  // Y offset from the trough floor, rising fillHeightLevels 1/16-unit steps at ratio 1; an inclined surface's plane at z 0.
  protected override float SurfaceY =>
    _slope == null ? HeightAtFill(FillRatio) : StartY - Pitch * _startZ;

  // Selects the cross-section box for the current fill level; single-box footprints always resolve to 0.
  protected override int SelectMeshIndex() =>
    (int)(FillRatio * MeshRefs.Length);

  protected override void ConfigureShader(
    IStandardShaderProgram shader,
    IRenderAPI render
  ) => HeatShader.Surface(Api, shader, MetalStack!, Temperature);

  protected override bool BindSurfaceTexture(IRenderAPI render) =>
    BindMetalTexture(render, MetalStack!, ref TextureName);

  /// <summary>Binds the texture of <paramref name="metal"/>, falling back to the last <paramref name="textureName"/>; false when none loads.</summary>
  public static bool BindMetalTexture(
    IRenderAPI render,
    ItemStack metal,
    ref AssetLocation? textureName
  ) {
    var firstTex =
      metal.Item?.FirstTexture ?? metal.Block?.FirstTextureInventory;
    if (firstTex != null) {
      textureName = firstTex
        .Base.Clone()
        .WithPathPrefixOnce("textures/")
        .WithPathAppendixOnce(".png");
    }

    if (textureName == null)
      return false;

    int texId = render.GetOrLoadTexture(textureName);
    if (texId == 0)
      return false;

    render.BindTexture2d(texId);
    return true;
  }
}
