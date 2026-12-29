using System;
using System.Collections.Generic;
using System.Numerics;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Motion;

/// <summary>One mesh a machine moves, as <see cref="MotionRenderer"/> draws it: a shape part or a carried item.</summary>
/// <param name="mesh">The mesh at its rest place in the block's cell, in blocks, facing north. Two parts given the
/// same object are drawn together; never changed.</param>
/// <param name="upload">The same mesh uploaded, an item's with its own atlas pages; not freed here. Null for a part
/// that casts no shadow; a part with a work temperature needs one.</param>
/// <param name="pos">The machine's cell.</param>
/// <param name="turn">The block's turn about the cell's middle, degrees, as its shape's <c>rotateX</c>,
/// <c>rotateY</c> and <c>rotateZ</c>.</param>
/// <param name="path">The box the mesh stays in through its whole path, in blocks, facing north; see
/// <see cref="PathOf"/>.</param>
/// <param name="pose">How far the part stands from its rest place now, as a row-vector matrix in voxels facing north.
/// Asked at most once a frame, and only for a part that is seen and not paused.</param>
/// <param name="light">The light of the part, over the machine's footprint.</param>
/// <param name="shift">The block shape's offset, in blocks, applied after the turn; null for none.</param>
/// <param name="glow">The machine's glow for the part; null leaves <see cref="Glow"/> to the renderer.</param>
/// <param name="workItem">As <see cref="MotionAttachment.WorkItem"/>.</param>
internal sealed class MotionPart(
  MeshData mesh,
  MultiTextureMeshRef? upload,
  BlockPos pos,
  Vec3f turn,
  Cuboidf path,
  System.Func<Matrix4x4> pose,
  MotionLight light,
  Vec3f? shift = null,
  System.Func<MotionGlow?>? glow = null,
  bool workItem = false
) {
  // Levels are whole multiples: each one in use holds an upload of the mesh.
  private const int GlowStep = 17;

  private readonly Matrix4x4 _turned = Turned(turn, shift);
  private float[]? _color;
  private readonly Vector3 _middle = Middle(BoxOf(mesh));
  private Matrix4x4? _placed;
  private Matrix4x4 _posed;
  private Vector3 _lit;
  private (int X, int Y, int Z) _litCell;
  private Vec4f? _at;
  private int _since;
  private Vec4f? _tinted;
  private bool _fresh;

  internal MeshData Mesh => mesh;

  /// <summary>The mesh's own upload, for a draw of the part by itself; null when it casts no shadow.</summary>
  internal MultiTextureMeshRef? Upload => upload;

  /// <summary>The machine's cell.</summary>
  internal BlockPos Cell => pos;

  /// <summary>The glow level, 0 to 255; set by <see cref="MotionRenderer.Glow"/>.</summary>
  internal int Glow { get; set; }

  /// <summary>The temperature in C the part is drawn at as a work piece, set by <see cref="AskGlow"/>; null while it
  /// is drawn with the parts of its mesh.</summary>
  internal float? WorkTempC { get; private set; }

  /// <summary>Whether <see cref="WorkTempC"/> is a smithing work item's, drawn with the anvil's shader.</summary>
  internal bool WorkItem => workItem;

  /// <summary>The box of the whole path in the world.</summary>
  internal Cuboidd Reach { get; } = At(pos, Moved(path, Turned(turn, shift)));

  /// <summary>Asks the machine for the glow now and keeps its colour for <see cref="Light"/>.</summary>
  /// <returns>The level to draw at; <see cref="Glow"/> when the part has no glow of the machine's.</returns>
  internal int AskGlow() {
    if (glow == null && !workItem)
      return Glow;
    MotionGlow asked = glow?.Invoke() ?? default;
    if (workItem) {
      WorkTempC = asked.WorkTempC ?? 0f;
      return 0;
    }
    WorkTempC =
      asked.WorkTempC is { } temp && HeatGlow.Vertex(temp) > 0 ? temp : null;
    if (WorkTempC != null) {
      _color = null;
      return 0;
    }
    _color = asked.Color;
    return (Math.Clamp(asked.Level, 0, 255) + GlowStep / 2)
      / GlowStep
      * GlowStep;
  }

  /// <summary>Marks the pose as an earlier frame's.</summary>
  internal void NextFrame() => _fresh = false;

  /// <summary>Takes the present pose, once a frame; a paused part that has one keeps it.</summary>
  internal void TakePose(in MotionView.Eye eye) {
    if (_fresh || (_placed != null && MotionView.Paused(eye, Reach)))
      return;
    _fresh = true;
    Matrix4x4 now = pose();
    if (_placed != null && now == _posed)
      return;
    _posed = now;
    Matrix4x4 placed = InBlocks(now) * _turned;
    _placed = placed;
    _lit = Vector3.Transform(_middle, placed);
    var cell = (
      (int)Math.Floor(_lit.X),
      (int)Math.Floor(_lit.Y),
      (int)Math.Floor(_lit.Z)
    );
    if (cell != _litCell) {
      _litCell = cell;
      _at = null;
    }
  }

  // The pose now, in blocks, from the mesh to the principal's cell: moved, then turned and offset as the block.
  internal Matrix4x4 InCell() => Moved() * _turned;

  // The pose now, in blocks, before the block's turn.
  internal Matrix4x4 Moved() => InBlocks(pose());

  private static Matrix4x4 InBlocks(Matrix4x4 moved) {
    moved.Translation /= 16f;
    return moved;
  }

  /// <summary>The light at the middle of the part's box, where the pose taken last puts it, turned toward the glow's
  /// colour by the share <see cref="Glow"/> is of 255.</summary>
  /// <param name="every">Calls between two reads of the cell's light while the middle stays in the cell.</param>
  internal Vec4f Light(int every = 1) {
    if (_at == null || ++_since >= every) {
      _since = 0;
      _at = light.At(pos.X + _lit.X, pos.InternalY + _lit.Y, pos.Z + _lit.Z);
    }
    Vec4f at = _at;
    if (_color is not { } color || Glow == 0)
      return at;
    float share = Glow / 255f;
    _tinted ??= new Vec4f();
    _tinted.X = at.R + (color[0] - at.R) * share;
    _tinted.Y = at.G + (color[1] - at.G) * share;
    _tinted.Z = at.B + (color[2] - at.B) * share;
    _tinted.W = at.A;
    return _tinted;
  }

  /// <summary>The pose taken last as the shaders take it: column-major, from the mesh to the camera's origin, in
  /// blocks.</summary>
  internal float[] Matrix(Vec3d camera) {
    float[] matrix = new float[16];
    Matrix(camera, matrix);
    return matrix;
  }

  // As Matrix(camera), into sixteen floats of the caller's.
  internal void Matrix(Vec3d camera, float[] into) {
    Matrix4x4 m = _placed!.Value;
    into[0] = m.M11;
    into[1] = m.M12;
    into[2] = m.M13;
    into[3] = m.M14;
    into[4] = m.M21;
    into[5] = m.M22;
    into[6] = m.M23;
    into[7] = m.M24;
    into[8] = m.M31;
    into[9] = m.M32;
    into[10] = m.M33;
    into[11] = m.M34;
    into[12] = (float)(pos.X - camera.X + m.M41);
    into[13] = (float)(pos.InternalY - camera.Y + m.M42);
    into[14] = (float)(pos.Z - camera.Z + m.M43);
    into[15] = m.M44;
  }

  /// <summary>The box a mesh stays in over the poses given, for <c>path</c>.</summary>
  /// <param name="mesh">The mesh at rest.</param>
  /// <param name="poses">The poses of the path, close enough together that the part does not swing out of the box
  /// between two; each as the part's <c>pose</c> gives it. With none the rest box answers.</param>
  internal static Cuboidf PathOf(MeshData mesh, IEnumerable<Matrix4x4> poses) {
    Cuboidf rest = BoxOf(mesh);
    Cuboidf? path = null;
    foreach (Matrix4x4 pose in poses) {
      Matrix4x4 moved = pose;
      moved.Translation /= 16f;
      Cuboidf box = Moved(rest, moved);
      if (path == null)
        path = box;
      else
        path = new Cuboidf(
          Math.Min(path.X1, box.X1),
          Math.Min(path.Y1, box.Y1),
          Math.Min(path.Z1, box.Z1),
          Math.Max(path.X2, box.X2),
          Math.Max(path.Y2, box.Y2),
          Math.Max(path.Z2, box.Z2)
        );
    }
    return path ?? rest;
  }

  internal static Matrix4x4 Turned(Vec3f degrees, Vec3f? shift = null) =>
    Matrix4x4.CreateTranslation(-0.5f, -0.5f, -0.5f)
    * Matrix4x4.CreateRotationZ(degrees.Z * GameMath.DEG2RAD)
    * Matrix4x4.CreateRotationY(degrees.Y * GameMath.DEG2RAD)
    * Matrix4x4.CreateRotationX(degrees.X * GameMath.DEG2RAD)
    * Matrix4x4.CreateTranslation(
      0.5f + (shift?.X ?? 0f),
      0.5f + (shift?.Y ?? 0f),
      0.5f + (shift?.Z ?? 0f)
    );

  private static Vector3 Middle(Cuboidf box) =>
    new((box.X1 + box.X2) / 2, (box.Y1 + box.Y2) / 2, (box.Z1 + box.Z2) / 2);

  private static Cuboidf BoxOf(MeshData mesh) {
    var from = new Vector3(float.MaxValue);
    var to = new Vector3(float.MinValue);
    for (int i = 0; i < mesh.VerticesCount; i++) {
      var vertex = new Vector3(
        mesh.xyz[i * 3],
        mesh.xyz[i * 3 + 1],
        mesh.xyz[i * 3 + 2]
      );
      from = Vector3.Min(from, vertex);
      to = Vector3.Max(to, vertex);
    }
    return new Cuboidf(from.X, from.Y, from.Z, to.X, to.Y, to.Z);
  }

  private static Cuboidf Moved(Cuboidf box, Matrix4x4 by) {
    var from = new Vector3(float.MaxValue);
    var to = new Vector3(float.MinValue);
    for (int corner = 0; corner < 8; corner++) {
      Vector3 at = Vector3.Transform(
        new Vector3(
          (corner & 1) == 0 ? box.X1 : box.X2,
          (corner & 2) == 0 ? box.Y1 : box.Y2,
          (corner & 4) == 0 ? box.Z1 : box.Z2
        ),
        by
      );
      from = Vector3.Min(from, at);
      to = Vector3.Max(to, at);
    }
    return new Cuboidf(from.X, from.Y, from.Z, to.X, to.Y, to.Z);
  }

  private static Cuboidd At(BlockPos pos, Cuboidf box) =>
    new(
      pos.X + box.X1,
      pos.InternalY + box.Y1,
      pos.Z + box.Z1,
      pos.X + box.X2,
      pos.InternalY + box.Y2,
      pos.Z + box.Z2
    );
}
