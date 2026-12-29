using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using ExpandedLib.Blocks;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Common;
using Vintagestory.Common.Database;
using Vintagestory.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="RememberedServerChunkPatch"/> on the game's own server map, by the methods that load, replace and
/// unload a chunk.</summary>
[Collection(ExHarmonyCollection.Name)]
public class RememberedServerChunkPatchTests : IDisposable {
  private const string Id = "exlibtest.rememberedserver";
  private const int X = 1;
  private const int Z = 3;

  private readonly Harmony _harmony = new(Id);
  private readonly RecordingLogger _log = new();
  private readonly ServerMain _server = Bare<ServerMain>();
  private readonly ServerWorldMap _map = Bare<ServerWorldMap>();
  private readonly ChunkDataPool _pool;
  private readonly FrameProfilerUtil? _profiler = ServerMain.FrameProfiler;

  public RememberedServerChunkPatchTests() {
    var api = Bare<ServerCoreAPI>();
    Set(api, "eventapi", Hidden("ServerEventAPI"));
    Set(_server, "api", api);
    Set(_server, "WorldMap", _map);
    Set(_server, "Config", Bare<ServerConfig>());
    Set(_server, "RunPhase", EnumServerRunPhase.RunGame);
    Set(_server, "loadedChunks", new Dictionary<long, ServerChunk>());
    Set(_server, "loadedChunksLock", new FastRWLock(_server));
    Set(
      _server,
      "loadedMapChunks",
      new ConcurrentDictionary<long, ServerMapChunk>()
    );
    Set(_server, "unloadedChunks", new ConcurrentQueue<long>());
    Set(_server, "ChunkColumnRequested", new ConcurrentDictionary<long, int>());
    _pool = new ChunkDataPool(32, _server);
    Set(_server, "serverChunkDataPool", _pool);
    Set(_map, "server", _server);
    Set(_map, "mapsize", new Vec3i(1024000, 32, 1024000));
    Set(_map, "chunkMapSizeY", 1);
    Set(_map, "index3dMulX", 2097152);
    Set(_map, "index3dMulZ", 2097152);
    ServerMain.FrameProfiler = new FrameProfilerUtil(_ => { });
    Assert.True(RememberedServerChunkPatch.Apply(_harmony, _log));
  }

  public void Dispose() {
    _harmony.UnpatchAll(Id);
    ServerMain.FrameProfiler = _profiler;
  }

  private static T Bare<T>() =>
    (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

  // The game keeps these of its server's types to itself.
  private static Type Kept(string name) =>
    AccessTools.TypeByName("Vintagestory.Server." + name);

  private static object Hidden(string name) =>
    RuntimeHelpers.GetUninitializedObject(Kept(name));

  private static void Set(object on, string name, object? value) =>
    AccessTools.Field(on.GetType(), name).SetValue(on, value);

  private static int Prefixes() =>
    Harmony
      .GetPatchInfo(
        AccessTools.Method(typeof(ServerWorldMap), "GetUnpackedChunkFast")
      )
      ?.Prefixes.Count(p => p.owner == Id)
    ?? 0;

  private IWorldChunk? Ask() => _map.GetUnpackedChunkFast(X, 0, Z);

  private ServerChunk Load(BlockEntity? holds = null) {
    var column = Bare<ServerMapChunk>();
    Set(column, "NewBlockEntities", new HashSet<BlockPos>());
    ServerChunk chunk = ServerChunk.CreateNew(_pool);
    Set(chunk, "serverMapChunk", column);
    if (holds != null)
      chunk.BlockEntities[holds.Pos] = holds;
    var request = Bare<ChunkColumnLoadRequest>();
    Set(request, "chunkX", X);
    Set(request, "chunkZ", Z);
    Set(request, "Chunks", new[] { chunk });
    Set(request, "MapChunk", column);
    object supply = Hidden("ServerSystemSupplyChunks");
    Set(supply, "server", _server);
    Set(supply, "entitiesToRemove", new List<long>());
    AccessTools
      .Method(supply.GetType(), "mainThreadLoadChunkColumn")
      .Invoke(supply, [request]);
    return chunk;
  }

  private void Unload(ServerChunk chunk) =>
    AccessTools
      .Method(Kept("ServerSystemUnloadChunks"), "TryUnloadChunk")
      .Invoke(
        null,
        [
          _map.ChunkIndex3D(X, 0, Z),
          new ChunkPos(X, 0, Z, 0),
          chunk,
          Activator.CreateInstance(
            typeof(List<>).MakeGenericType(Kept("ServerChunkWithCoord"))
          ),
          _server,
        ]
      );

  private sealed class Asker(Func<IWorldChunk?> ask) : BlockEntity {
    public IWorldChunk? Found { get; private set; }

    public override void Initialize(ICoreAPI api) => Found = ask();
  }

  // Fails without the prefix.
  [Fact]
  public void A_chunk_asked_for_while_absent_is_found_once_loaded() {
    Assert.Null(Ask());
    ServerChunk chunk = Load();
    Assert.Same(chunk, Ask());
  }

  // Fails when the answer is forgotten only as the load ends.
  [Fact]
  public void A_block_entity_finds_its_own_chunk_while_that_loads() {
    var asker = new Asker(Ask) {
      Pos = new BlockPos(X * 32, 0, Z * 32, 0),
      Block = new Block { Code = new AssetLocation("test", "asker") },
    };
    Assert.Null(Ask());
    ServerChunk chunk = Load(asker);
    Assert.Same(chunk, asker.Found);
  }

  // Fails when only an absent chunk is forgotten; the game disposes of an unsaved one no sooner than it is saved.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_unloaded_chunk_is_gone(bool unsaved) {
    ServerChunk chunk = Load();
    Set(chunk, "DirtyForSaving", unsaved);
    Assert.Same(chunk, Ask());
    Unload(chunk);
    Assert.Equal(!unsaved, chunk.Disposed);
    Assert.Null(Ask());
  }

  // Fails when only an absent or a disposed chunk is forgotten.
  [Fact]
  public void A_replaced_chunk_gives_way_to_the_new_one() {
    ServerChunk old = Load();
    Assert.Same(old, Ask());
    _server.CreateChunkColumnForDimension(X, Z, 0);
    IWorldChunk? now = Ask();
    Assert.NotNull(now);
    Assert.NotSame(old, now);
    Assert.Same(_map.GetServerChunk(X, 0, Z), now);
  }

  // Fails when only an absent chunk is forgotten; a deadlock of load and lookup ends it too.
  [Fact]
  public async Task Lookups_on_other_threads_neither_block_nor_mislead_a_load() {
    var token = CancellationToken.None;
    int wrong = 0;
    bool loading = true;
    Task[] others =
    [
      .. Enumerable
        .Range(0, 3)
        .Select(_ =>
          Task.Factory.StartNew(
            () =>
            {
              while (Volatile.Read(ref loading))
                Ask();
            },
            token,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
          )
        ),
    ];
    var loads = Task.Factory.StartNew(
      () => {
        // The game keeps one profiler a thread.
        ServerMain.FrameProfiler = new FrameProfilerUtil(_ => { });
        for (int i = 0; i < 500; i++) {
          ServerChunk chunk = Load();
          if (!ReferenceEquals(chunk, Ask()))
            wrong++;
          Unload(chunk);
          if (Ask() != null)
            wrong++;
        }
      },
      token,
      TaskCreationOptions.LongRunning,
      TaskScheduler.Default
    );
    Task first = await Task.WhenAny(loads, Task.Delay(20000, token));
    Volatile.Write(ref loading, false);
    Assert.Same(loads, first);
    await loads;
    await Task.WhenAll(others);
    Assert.Equal(0, wrong);
  }

  // Fails when the forgotten X is -1, which the lookup then takes for the one it remembers.
  [Fact]
  public void A_lookup_beyond_the_edge_is_not_answered_with_the_last_chunk() {
    ServerChunk chunk = Load();
    Assert.Same(chunk, Ask());
    Assert.Null(_map.GetUnpackedChunkFast(-1, 0, Z));
  }

  // Fails when a second call stacks a second prefix.
  [Fact]
  public void A_second_apply_patches_nothing_more() {
    Assert.True(RememberedServerChunkPatch.Apply(_harmony, _log));
    Assert.Equal(1, Prefixes());
  }

  // Each fails when its member is not looked for before the patch goes on; the last when the field's type is not.
  [Theory]
  [InlineData("lookup", "ServerWorldMap.gone")]
  [InlineData("x", "ServerWorldMap.gone")]
  [InlineData("type", "ServerWorldMap.prevChunk")]
  public void A_member_the_game_lacks_is_warned_of_and_patches_nothing(
    string what,
    string named
  ) {
    var own = new RememberedServerChunkPatch.Names();
    var names = what switch {
      "lookup" => own with { Lookup = "gone" },
      "x" => own with { X = "gone" },
      _ => own with { X = "prevChunk" },
    };
    _harmony.UnpatchAll(Id);
    _log.Expect(EnumLogType.Warning, "light in newly loaded chunks is off");
    Assert.False(RememberedServerChunkPatch.Apply(_harmony, _log, names));
    Assert.EndsWith(named, Assert.Single(_log.Warnings));
    Assert.Equal(0, Prefixes());
  }
}
