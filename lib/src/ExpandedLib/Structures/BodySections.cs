using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>Cuts the body a footprint machine draws in the chunk mesh into sections, one for each cell, so each is
/// drawn by the filler of its cell in that cell's chunk and lit from there. <see cref="Principal"/> is the principal's
/// side of it, <see cref="AddCell"/> a filler's.</summary>
/// <remarks>Every block with a footprint of more than one cell and a JSON draw type is cut, whoever adds the mesh: the
/// block's own, its entity or a behaviour. A mesh that is not made of quads stays whole in the principal's cell. Runs on
/// the tesselation thread.</remarks>
internal static class BodySections {
  private const int SplitsKept = 32;

  // One mesh shared out: the cell of each face, and each cell's faces in that cell's frame.
  private sealed record Shared(
    int Hash,
    Vec3i[] At,
    Dictionary<Vec3i, MeshData> Sections
  );

  private sealed class Placed {
    internal int Last;
    internal volatile HashSet<Vec3i> Lent = [];
    internal Block? Block;
    internal HashSet<Vec3i> Cells = [];
    internal readonly Dictionary<(int, int), Shared> ByContent = [];
  }

  // Keyed by the principal's entity, or by its chunk where it has none, then by its position.
  private static readonly ConditionalWeakTable<
    object,
    ConcurrentDictionary<BlockPos, Placed>
  > _placed = [];

  private static readonly ConditionalWeakTable<MeshData, Shared> _shared = [];

  /// <summary>Set where the principal's side cannot be cut, so that no filler draws its body a second time.</summary>
  internal static bool Off { get; set; }

  private sealed class CellPool : ITerrainMeshPool {
    internal List<(MeshData Mesh, float[]? Transform, int Lod)> Given { get; } =
    [];

    public void AddMeshData(MeshData data, int lodLevel = 1) {
      if (data != null)
        Given.Add((data, null, lodLevel));
    }

    public void AddMeshData(MeshData data, float[] tfMatrix, int lodLevel = 1) {
      if (data != null)
        Given.Add((data, tfMatrix, lodLevel));
    }

    public void AddMeshData(
      MeshData data,
      ColorMapData colorMapData,
      int lodLevel = 1
    ) => AddMeshData(data, lodLevel);
  }

  /// <summary>One tesselation of a principal's cell: <see cref="Cut"/> every mesh it adds, then
  /// <see cref="End"/>.</summary>
  internal sealed class Principal {
    private readonly IWorldAccessor _world;
    private readonly BlockPos _at;
    private readonly Placed _to;
    private readonly HashSet<Vec3i> _lent = [];
    private HashCode _given;
    private bool _gave;

    private Principal(IWorldAccessor world, BlockPos at, Placed to) {
      _world = world;
      _at = at;
      _to = to;
      IBlockAccessor blocks = world.BlockAccessor;
      foreach (Vec3i cell in to.Cells) {
        BlockPos pos = at.AddCopy(cell.X, cell.Y, cell.Z);
        // A loaded cell with no filler of this principal's is drawn here.
        if (
          !IsOrigin(cell)
          && blocks.GetChunkAtBlockPos(pos) != null
          && !(
            blocks.GetBlockEntity(pos) is BlockEntityStructureFiller filler
            && at.Equals(filler.Principal)
          )
        )
          _lent.Add(cell);
      }
    }

    /// <returns>Null for a block that is not cut, or while <see cref="Off"/>.</returns>
    internal static Principal? Begin(
      IWorldAccessor world,
      BlockPos at,
      Block block
    ) =>
      !Off && Sectioned(block) && PlacedAt(world, at, block) is { } placed
        ? new Principal(world, at, placed)
        : null;

    /// <summary>Replaces <paramref name="mesh"/> and its <paramref name="transform"/> with the part the principal's
    /// cell draws.</summary>
    /// <returns>False when the principal draws none of it.</returns>
    internal bool Cut(ref MeshData mesh, ref float[]? transform) {
      if (!Quads(mesh))
        return true;
      MeshData body = Turned(mesh, transform);
      Shared shared = Share(_to, body);
      _given.Add(shared.Hash);
      _gave = true;
      bool Mine(int face) =>
        IsOrigin(shared.At[face]) || _lent.Contains(shared.At[face]);
      int[] kept = [.. Enumerable.Range(0, shared.At.Length).Where(Mine)];
      if (kept.Length == shared.At.Length)
        return true;
      if (kept.Length == 0)
        return false;
      mesh = Take(body, kept, new Vec3i(), _to.Block);
      transform = null;
      return true;
    }

    /// <summary>Asks for a redraw of the footprint's other chunks when the body differs from the one given
    /// last.</summary>
    internal void End() {
      _to.Lent = _lent;
      int given = _gave ? _given.ToHashCode() : 0;
      if (given == _to.Last)
        return;
      _to.Last = given;
      // Every cell, not only those with a section now: the body before may have had one there.
      var elsewhere = new Dictionary<Vec3i, BlockPos>();
      foreach (Vec3i cell in _to.Cells) {
        BlockPos pos = _at.AddCopy(cell.X, cell.Y, cell.Z);
        Vec3i chunk = ChunkOf(pos);
        if (!chunk.Equals(ChunkOf(_at)))
          elsewhere.TryAdd(chunk, pos);
      }
      if (elsewhere.Count == 0)
        return;
      IWorldAccessor world = _world;
      world.Api.Event.EnqueueMainThreadTask(
        () => {
          foreach (BlockPos pos in elsewhere.Values)
            world.BlockAccessor.MarkBlockDirty(pos);
        },
        "exlib-body-sections"
      );
    }
  }

  /// <summary>True while a filler asks for its section, so nothing but the body matters.</summary>
  internal static bool AsksForCell(ITerrainMeshPool mesher) =>
    mesher is CellPool;

  /// <summary>Adds to <paramref name="mesher"/> what <paramref name="filler"/>'s principal draws in its cell; nothing
  /// while the principal's chunk is not loaded or its entity is not yet initialised.</summary>
  internal static void AddCell(
    BlockEntityStructureFiller filler,
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Off || filler.Principal is not { } at)
      return;
    IWorldAccessor world = filler.Api.World;
    IBlockAccessor blocks = world.BlockAccessor;
    Block? block = blocks.GetBlock(at);
    if (block == null || !Sectioned(block))
      return;
    BlockEntity? owner = blocks.GetBlockEntity(at);
    if (
      owner is BlockEntityStructureFiller
      || (owner == null ? block.EntityClass != null : owner.Api == null)
      || PlacedAt(world, at, block) is not { } placed
    )
      return;
    BlockPos pos = filler.Pos;
    var cell = new Vec3i(pos.X - at.X, pos.Y - at.Y, pos.Z - at.Z);
    var pool = new CellPool();
    if (
      owner?.OnTesselation(pool, tesselator) != true
      && OwnMesh(filler.Api, tesselator, block) is { } own
    )
      pool.AddMeshData(own, block.DoNotRenderAtLod2 ? 2 : 1);
    foreach ((MeshData mesh, float[]? transform, int lod) in pool.Given) {
      if (
        Quads(mesh)
        && Share(placed, Turned(mesh, transform))
          .Sections.TryGetValue(cell, out MeshData? section)
      )
        mesher.AddMeshData(section, lod);
    }
    if (placed.Lent.Contains(cell))
      world.Api.Event.EnqueueMainThreadTask(
        () => blocks.MarkBlockDirty(at),
        "exlib-body-sections"
      );
  }

  /// <summary>True for a block whose body is cut: a JSON draw type, which alone passes through the game's JSON
  /// tesselator, and a footprint.</summary>
  internal static bool Sectioned(Block block) =>
    block.DrawType
      is EnumDrawType.JSON
        or EnumDrawType.JSONAndWater
        or EnumDrawType.JSONAndSnowLayer
    && MegablockFootprint.Of(block) != null;

  private static MeshData? OwnMesh(
    ICoreAPI api,
    ITesselatorAPI tesselator,
    Block block
  ) {
    MeshData? own = (
      api as ICoreClientAPI
    )?.TesselatorManager?.GetDefaultBlockMesh(block);
    if (own == null)
      tesselator.TesselateBlock(block, out own);
    return own;
  }

  private static Placed? PlacedAt(
    IWorldAccessor world,
    BlockPos at,
    Block block
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    object? key =
      (object?)blocks.GetBlockEntity(at) ?? blocks.GetChunkAtBlockPos(at);
    if (key == null)
      return null;
    Placed placed = _placed
      .GetOrCreateValue(key)
      .GetOrAdd(at.Copy(), _ => new Placed());
    if (placed.Block != block) {
      placed.ByContent.Clear();
      placed.Cells = CellsAt(world, at, block);
      placed.Block = block;
    }
    return placed.Cells.Count > 1 ? placed : null;
  }

  // The footprint may be another mod's code, and an exception of it would leave the rest of the chunk undrawn.
  private static HashSet<Vec3i> CellsAt(
    IWorldAccessor world,
    BlockPos at,
    Block block
  ) {
    try {
      return
      [
        new(0, 0, 0),
        .. MegablockFootprint
          .Of(block)!
          .ReservedCellsAt(world, at)
          .Select(c => new Vec3i(
            c.Pos.X - at.X,
            c.Pos.Y - at.Y,
            c.Pos.Z - at.Z
          )),
      ];
    } catch (Exception e) {
      world.Logger.Error(
        "The footprint of {0} at {1} could not be read, so its body is drawn whole and lit from one cell: {2}",
        block.Code,
        at,
        e
      );
      return [new(0, 0, 0)];
    }
  }

  private static bool Quads(MeshData mesh) =>
    mesh.VerticesPerFace == 4
    && mesh.IndicesPerFace == 6
    && mesh.XyzFacesCount > 0
    && mesh.XyzFacesCount * 4 == mesh.VerticesCount;

  private static MeshData Turned(MeshData mesh, float[]? transform) =>
    transform == null ? mesh : mesh.Clone().MatrixTransform(transform);

  // A mesh object is taken to keep its content; a fresh one of equal content is shared once.
  private static Shared Share(Placed placed, MeshData body) {
    if (_shared.TryGetValue(body, out Shared? shared))
      return shared;
    var hash = new HashCode();
    int vertices = body.VerticesCount;
    hash.AddBytes(MemoryMarshal.AsBytes(body.xyz.AsSpan(0, vertices * 3)));
    hash.AddBytes(MemoryMarshal.AsBytes(body.Uv.AsSpan(0, vertices * 2)));
    hash.AddBytes(MemoryMarshal.AsBytes(body.Flags.AsSpan(0, vertices)));
    if (body.Rgba != null)
      hash.AddBytes(body.Rgba.AsSpan(0, vertices * 4));
    if (body.CustomInts is { } ints)
      hash.AddBytes(MemoryMarshal.AsBytes(ints.Values.AsSpan(0, ints.Count)));
    if (body.CustomFloats is { } floats)
      hash.AddBytes(
        MemoryMarshal.AsBytes(floats.Values.AsSpan(0, floats.Count))
      );
    if (body.CustomShorts is { } shorts)
      hash.AddBytes(
        MemoryMarshal.AsBytes(shorts.Values.AsSpan(0, shorts.Count))
      );
    for (int face = 0; face < body.XyzFacesCount; face++)
      hash.Add(body.TextureIds[body.TextureIndices[face]]);
    var key = (vertices, hash.ToHashCode());
    if (!placed.ByContent.TryGetValue(key, out shared)) {
      Vec3i[] at = Assign(body, placed.Cells);
      shared = new Shared(key.Item2, at, Split(body, at, placed.Block));
      if (placed.ByContent.Count >= SplitsKept)
        placed.ByContent.Clear();
      placed.ByContent[key] = shared;
    }
    _shared.AddOrUpdate(body, shared);
    return shared;
  }

  /// <summary>Shares the faces of <paramref name="body"/> out to <paramref name="cells"/>, each whole to the cell
  /// behind its middle, in that cell's own frame. A face over no cell goes to the one with the smallest gap to its
  /// bounding box, on a tie the one nearest its middle.</summary>
  /// <param name="body">Quads, in blocks from the principal's corner.</param>
  /// <param name="cells">Offsets from the principal, its own (0, 0, 0) among them.</param>
  /// <param name="block">The principal's block, whose render pass, frost and vertex flags the sections carry, or
  /// null to keep the mesh's own.</param>
  internal static Dictionary<Vec3i, MeshData> Split(
    MeshData body,
    HashSet<Vec3i> cells,
    Block? block = null
  ) => Split(body, Assign(body, cells), block);

  private static Dictionary<Vec3i, MeshData> Split(
    MeshData body,
    Vec3i[] at,
    Block? block
  ) =>
    Enumerable
      .Range(0, at.Length)
      .GroupBy(face => at[face])
      .ToDictionary(g => g.Key, g => Take(body, g, g.Key, block));

  private static Vec3i[] Assign(MeshData body, HashSet<Vec3i> cells) {
    var at = new Vec3i[body.XyzFacesCount];
    for (int i = 0; i < at.Length; i++) {
      Face face = FaceOf(body, i);
      Vec3f p = face.Behind;
      var own = new Vec3i(
        (int)MathF.Floor(p.X),
        (int)MathF.Floor(p.Y),
        (int)MathF.Floor(p.Z)
      );
      at[i] = cells.Contains(own) ? own : cells.MinBy(c => Away(face, c))!;
    }
    return at;
  }

  /// <summary>One quad in blocks: its bounding box and the point 0.01 behind its middle.</summary>
  internal readonly record struct Face(Vec3f Low, Vec3f High, Vec3f Behind);

  /// <summary>The quad <paramref name="face"/> of <paramref name="mesh"/>, counted from 0.</summary>
  internal static Face FaceOf(MeshData mesh, int face) {
    int v = face * 4;
    float[] xyz = mesh.xyz;
    var normal = new float[4];
    VertexFlags.UnpackNormal(mesh.Flags[v], normal);
    var behind = new Vec3f(
      -normal[0] * 0.01f,
      -normal[1] * 0.01f,
      -normal[2] * 0.01f
    );
    var low = new Vec3f(float.MaxValue, float.MaxValue, float.MaxValue);
    var high = new Vec3f(float.MinValue, float.MinValue, float.MinValue);
    for (int p = v * 3; p < (v + 4) * 3; p += 3) {
      behind.Add(xyz[p] / 4, xyz[p + 1] / 4, xyz[p + 2] / 4);
      low.Set(
        Math.Min(low.X, xyz[p]),
        Math.Min(low.Y, xyz[p + 1]),
        Math.Min(low.Z, xyz[p + 2])
      );
      high.Set(
        Math.Max(high.X, xyz[p]),
        Math.Max(high.Y, xyz[p + 1]),
        Math.Max(high.Z, xyz[p + 2])
      );
    }
    return new Face(low, high, behind);
  }

  /// <summary>How far <paramref name="cell"/> is from <paramref name="face"/>, in blocks squared. A face is drawn by the
  /// cell of its footprint with the least <c>Box</c>, on a tie the least <c>Behind</c>.</summary>
  /// <param name="cell">The cell's lowest corner, in the face's frame.</param>
  /// <returns>The distance to the face's bounding box and the one to the point behind its middle; both 0 for the cell
  /// that holds the point.</returns>
  internal static (float Box, float Behind) Away(Face face, Vec3i cell) =>
    (
      Gap(face.Low.X, face.High.X, cell.X)
        + Gap(face.Low.Y, face.High.Y, cell.Y)
        + Gap(face.Low.Z, face.High.Z, cell.Z),
      Outside(face.Behind.X - cell.X)
        + Outside(face.Behind.Y - cell.Y)
        + Outside(face.Behind.Z - cell.Z)
    );

  // The named faces of the body, in the frame of the cell at origin.
  private static MeshData Take(
    MeshData body,
    IEnumerable<int> faces,
    Vec3i origin,
    Block? block
  ) {
    MeshData into = new MeshData(64, 96)
      .WithXyzFaces()
      .WithColorMaps()
      .WithRenderpasses();
    float[] xyz = body.xyz;
    float[] uv = body.Uv;
    int flags = block?.VertexFlags?.All ?? 0;
    int[] taken = [.. faces];
    if (body.CustomInts is { } ints) {
      into.CustomInts = ints.Clone();
      into.CustomInts.Values = OfFaces(ints.Values, ints.Count, body, taken);
      into.CustomInts.Count = into.CustomInts.Values.Length;
    }
    if (body.CustomFloats is { } floats) {
      into.CustomFloats = floats.Clone();
      into.CustomFloats.Values = OfFaces(
        floats.Values,
        floats.Count,
        body,
        taken
      );
      into.CustomFloats.Count = into.CustomFloats.Values.Length;
    }
    if (body.CustomShorts is { } shorts) {
      into.CustomShorts = shorts.Clone();
      into.CustomShorts.Values = OfFaces(
        shorts.Values,
        shorts.Count,
        body,
        taken
      );
      into.CustomShorts.Count = into.CustomShorts.Values.Length;
    }
    foreach (int face in taken) {
      int v = face * 4;
      int first = into.VerticesCount;
      for (int c = v; c < v + 4; c++)
        into.AddVertexWithFlags(
          xyz[c * 3] - origin.X,
          xyz[c * 3 + 1] - origin.Y,
          xyz[c * 3 + 2] - origin.Z,
          uv[c * 2],
          uv[c * 2 + 1],
          body.Rgba == null ? -1 : BitConverter.ToInt32(body.Rgba, c * 4),
          body.Flags[c] | flags
        );
      into.AddQuadIndices(first);
      into.AddXyzFace(body.XyzFaces[face]);
      into.AddTextureId(body.TextureIds[body.TextureIndices[face]]);
      byte climate = body.ClimateColorMapIds?[face] ?? 0;
      byte season = body.SeasonColorMapIds?[face] ?? 0;
      bool? frost = body.FrostableBits?[face] ?? block?.Frostable;
      if (frost is { } frosts)
        into.AddColorMapIndex(climate, season, frosts);
      else
        into.AddColorMapIndex(climate, season);
      short pass = body.RenderPassesAndExtraBits is { Length: > 0 } passes
        ? passes[face]
        : (short)-1;
      into.AddRenderPass(
        pass < 0 && block != null ? (short)block.RenderPass : pass
      );
    }
    return into;
  }

  // The named faces' values of a custom part that holds count values, the same number for each vertex.
  private static T[] OfFaces<T>(
    T[] values,
    int count,
    MeshData body,
    int[] faces
  ) {
    int stride = count / body.VerticesCount * 4;
    var of = new T[faces.Length * stride];
    for (int i = 0; i < faces.Length; i++)
      Array.Copy(values, faces[i] * stride, of, i * stride, stride);
    return of;
  }

  private static bool IsOrigin(Vec3i cell) =>
    cell.X == 0 && cell.Y == 0 && cell.Z == 0;

  private static Vec3i ChunkOf(BlockPos pos) =>
    new(pos.X >> 5, pos.InternalY >> 5, pos.Z >> 5);

  // The squared distance along one axis from the span low to high to the cell starting at cell.
  private static float Gap(float low, float high, int cell) =>
    MathF.Pow(MathF.Max(0f, MathF.Max(cell - high, low - (cell + 1))), 2);

  private static float Outside(float along) =>
    MathF.Pow(along - Math.Clamp(along, 0f, 1f), 2);
}
