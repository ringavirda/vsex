using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Tests;

/// <summary>The game's chunk illuminator over a 3x3x3 block of empty chunks, driven the way the client's relight
/// task drives it.</summary>
internal sealed class LightRig {
  private const int Size = 32;
  private readonly dynamic _illuminator;
  private readonly Chunks _chunks;
  private readonly IBlockAccessor _read;
  private readonly IList<Block> _blocks;

  internal LightRig(IBlockAccessor read, IList<Block> blocks) {
    _read = read;
    _blocks = blocks;
    Assembly lib = Assembly.Load(new AssemblyName("VintagestoryLib"));
    Type poolType = lib.GetType("Vintagestory.Common.ChunkDataPool", true)!;
    Type serverMain = lib.GetType("Vintagestory.Server.ServerMain", true)!;
    object pool = poolType
      .GetConstructor([typeof(int), serverMain])!
      .Invoke([Size, null]);
    MethodInfo create = lib.GetType("Vintagestory.Server.ServerChunk", true)!
      .GetMethod("CreateNew", BindingFlags.Public | BindingFlags.Static)!;
    _chunks = new Chunks(() => (IWorldChunk)create.Invoke(null, [pool])!);
    _illuminator = Activator.CreateInstance(
      lib.GetType("Vintagestory.Common.ChunkIlluminator", true)!,
      _chunks,
      read,
      Size
    )!;
    _illuminator.InitForWorld(blocks, (ushort)24, 1024, 256, 1024);
  }

  public int Light(BlockPos pos) =>
    _chunks.At(pos).Lighting.GetBlocklight(Index(pos));

  public int Sunlight(BlockPos pos) =>
    _chunks.At(pos).Lighting.GetSunlight(Index(pos));

  /// <summary>Lights every column of the rig from the sky, as world generation does, then floods the sunlight
  /// sideways. Call after the blocks are set.</summary>
  public void LightSky() {
    for (int x = 0; x < Chunks.Span; x++)
      for (int z = 0; z < Chunks.Span; z++) {
        IWorldChunk[] column = Column(x, z);
        _illuminator.Sunlight(column, x, Chunks.Span - 1, z, 0);
      }
    for (int x = 0; x < Chunks.Span; x++)
      for (int z = 0; z < Chunks.Span; z++)
        _illuminator.SunlightFlood(Column(x, z), x, Chunks.Span - 1, z);
  }

  private IWorldChunk[] Column(int x, int z) =>
    Enumerable
      .Range(0, Chunks.Span)
      .Select(y => _chunks.GetChunk(x, y, z)!)
      .ToArray();

  /// <summary>Puts a block in a cell and relights it as the client does after a set block.</summary>
  public void SetBlock(BlockPos pos, int id) {
    IWorldChunk chunk = _chunks.At(pos);
    int old = chunk.Data[Index(pos)];
    chunk.Data[Index(pos)] = id;
    Relight(pos, old, id);
  }

  /// <summary>Relights an exchange of a cell's block for itself.</summary>
  /// <returns>The value the block's light read at relight time.</returns>
  public byte SameBlockExchange(BlockPos pos, int id) => Relight(pos, id, id);

  public void Remove(byte[] hsv, BlockPos pos) =>
    _illuminator.RemoveBlockLight(hsv, pos.X, pos.Y, pos.Z);

  // The non-absorption branch of ClientSystemRelight.ProcessLightingTask.
  private byte Relight(BlockPos pos, int oldId, int newId) {
    byte[] oldHsv = _blocks[oldId].GetLightHsv(_read, pos);
    byte[] newHsv = _blocks[newId].GetLightHsv(_read, pos);
    if (oldHsv[2] > 0)
      _illuminator.RemoveBlockLight(oldHsv, pos.X, pos.Y, pos.Z);
    if (newHsv[2] > 0)
      _illuminator.PlaceBlockLight(newHsv, pos.X, pos.Y, pos.Z);
    int oldAbsorb = _blocks[oldId].LightAbsorption;
    int newAbsorb = _blocks[newId].LightAbsorption;
    if (oldHsv[2] == 0 && newHsv[2] == 0 && oldAbsorb != newAbsorb)
      _illuminator.UpdateBlockLight(oldAbsorb, newAbsorb, pos.X, pos.Y, pos.Z);
    return newHsv[2];
  }

  private static int Index(BlockPos pos) =>
    (pos.Y % Size * Size + pos.Z % Size) * Size + pos.X % Size;
}

internal sealed class Chunks(Func<IWorldChunk> make) : IChunkProvider {
  internal const int Span = 3;
  private readonly Dictionary<long, IWorldChunk> _made = [];

  public ILogger Logger { get; } = new RecordingLogger();

  public IWorldChunk At(BlockPos pos) =>
    GetChunk(pos.X / 32, pos.Y / 32, pos.Z / 32)!;

  public IWorldChunk? GetChunk(int chunkX, int chunkY, int chunkZ) {
    if (
      chunkX is < 0 or >= Span
      || chunkY is < 0 or >= Span
      || chunkZ is < 0 or >= Span
    )
      return null;
    long key = ChunkIndex3D(chunkX, chunkY, chunkZ);
    if (!_made.TryGetValue(key, out IWorldChunk? chunk))
      _made[key] = chunk = make();
    return chunk;
  }

  public IWorldChunk? GetUnpackedChunkFast(
    int chunkX,
    int chunkY,
    int chunkZ,
    bool notRecentlyAccessed = false
  ) => GetChunk(chunkX, chunkY, chunkZ);

  public long ChunkIndex3D(int chunkX, int chunkY, int chunkZ) =>
    ((long)chunkY * Span + chunkZ) * Span + chunkX;

  public long ChunkIndex3D(EntityPos pos) =>
    ChunkIndex3D((int)pos.X / 32, (int)pos.Y / 32, (int)pos.Z / 32);
}
