using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Motion;

/// <summary>A mesh uploaded for the game's <c>instanced</c> shader, one draw an atlas page for every instance.</summary>
/// <param name="capi">The client.</param>
/// <param name="mesh">The mesh; its pieces take the instance floats, so pass one nobody else uploads.</param>
internal sealed class InstancedMesh(ICoreClientAPI capi, MeshData mesh)
  : IDisposable {
  private const int StartCapacity = 64;
  private const int Floats = 20;

  /// <summary>Uploads a piece turns through, one more than the frames a card may have waiting.</summary>
  internal const int Ring = 3;

  private readonly MeshData _update = new();
  private List<Piece>? _pieces;
  private float[] _values = [];
  private bool _stale;
  private int _uploaded;
  private int _turn;

  /// <summary>Instances the instance buffer holds.</summary>
  public int Capacity { get; private set; } = StartCapacity;

  /// <summary>Uploads the mesh when it is not uploaded yet or its buffer is too small for
  /// <paramref name="count"/> instances.</summary>
  public void Reserve(int count) {
    int wanted = CapacityFor(count, Capacity);
    if (_pieces != null && wanted == Capacity)
      return;
    Capacity = wanted;
    _values = new float[Floats * Capacity];
    Dispose();
    _stale = true;
    _turn = 0;
    int fallback =
      capi.BlockTextureAtlas.Positions.FirstOrDefault()?.atlasTextureId ?? 0;
    MeshData[] parts = mesh.SplitByTextureId();
    _pieces = [];
    for (int n = 0; n < parts.Length; n++) {
      MeshData part = parts[n];
      part.CustomFloats = new CustomMeshDataPartFloat(Floats * Capacity) {
        Instanced = true,
        InterleaveOffsets = [0, 16, 32, 48, 64],
        InterleaveSizes = [4, 4, 4, 4, 4],
        InterleaveStride = 16 + 4 * 16,
        StaticDraw = false,
      };
      part.CustomFloats.SetAllocationSize(Floats * Capacity);
      _pieces.Add(
        new Piece(
          part,
          [capi.Render.UploadMesh(part)],
          mesh.TextureIds.Length > n ? mesh.TextureIds[n] : fallback
        )
      );
    }
  }

  /// <summary>Writes one instance; <see cref="Reserve"/> has made room for it.</summary>
  /// <param name="index">Place in the buffer, from 0.</param>
  /// <param name="light">Block light in rgb, sun light in a.</param>
  /// <param name="matrix">Column-major, from the mesh to the camera's origin, in blocks.</param>
  public void Write(int index, Vec4f light, float[] matrix) {
    int j = index * Floats;
    Set(j, light.R);
    Set(j + 1, light.G);
    Set(j + 2, light.B);
    Set(j + 3, light.A);
    for (int i = 0; i < 16; i++)
      Set(j + 4 + i, matrix[i]);
  }

  private void Set(int at, float value) {
    if (_values[at] == value)
      return;
    _values[at] = value;
    _stale = true;
  }

  /// <summary>Draws the first <paramref name="count"/> instances with <paramref name="program"/>, which is in
  /// use, each atlas page bound to <c>tex</c>. The instances are uploaded only when they differ from those drawn
  /// last, and never into the buffer of the last <see cref="Ring"/> - 1 uploads: a driver may wait for the card
  /// before it writes one still being read.</summary>
  public void Draw(IShaderProgram program, int count) {
    bool upload = _stale || count != _uploaded;
    if (upload && _uploaded > 0)
      _turn = (_turn + 1) % Ring;
    foreach (Piece piece in _pieces ?? []) {
      if (piece.Refs.Count == _turn)
        piece.Refs.Add(capi.Render.UploadMesh(piece.Mesh));
      MeshRef mesh = piece.Refs[_turn];
      program.BindTexture2D("tex", piece.TextureId, 0);
      if (upload) {
        piece.Mesh.CustomFloats.Values = _values;
        piece.Mesh.CustomFloats.Count = count * Floats;
        _update.CustomFloats = piece.Mesh.CustomFloats;
        capi.Render.UpdateMesh(mesh, _update);
      }
      capi.Render.RenderMeshInstanced(mesh, count);
    }
    _stale = false;
    _uploaded = count;
  }

  /// <summary>Frees the uploads; <see cref="Reserve"/> makes them again.</summary>
  public void Dispose() {
    foreach (Piece piece in _pieces ?? [])
      foreach (MeshRef upload in piece.Refs)
        upload.Dispose();
    _pieces = null;
    _uploaded = 0;
  }

  /// <summary>The instance buffer size, in instances, that holds <paramref name="count"/> instances:
  /// <paramref name="capacity"/> doubled until it does.</summary>
  internal static int CapacityFor(int count, int capacity) {
    while (capacity < count)
      capacity *= 2;
    return capacity;
  }

  /// <summary>The part of the mesh on one atlas page, with its uploads, each with an instance buffer of its own; those past the
  /// first are made when the instances first change.</summary>
  private sealed record Piece(MeshData Mesh, List<MeshRef> Refs, int TextureId);
}
