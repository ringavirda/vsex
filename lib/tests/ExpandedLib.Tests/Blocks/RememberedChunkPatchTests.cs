using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using ExpandedLib.Blocks;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Client;
using Vintagestory.Client.NoObf;
using Vintagestory.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="RememberedChunkPatch"/> on the game's own client map, by the methods that load, replace and
/// unload a chunk.</summary>
[Collection(ExHarmonyCollection.Name)]
public class RememberedChunkPatchTests : IDisposable {
  private const string Id = "exlibtest.remembered";
  private const int X = 1;
  private const int Y = 2;
  private const int Z = 3;
  private const int UnloadPacket = 11;

  private static readonly (Type Type, string Method)[] Targets =
  [
    (typeof(ClientWorldMap), "loadChunkMT"),
    (typeof(ClientWorldMap), "OverloadChunkMT"),
    (typeof(SystemUnloadChunks), "HandleChunkUnload"),
  ];

  private readonly Harmony _harmony = new(Id);
  private readonly RecordingLogger _log = new();
  private readonly ClientMain _game = Bare<ClientMain>();
  private readonly ClientWorldMap _map = Bare<ClientWorldMap>();
  private readonly ClientChunkDataPool _pool;
  private readonly FrameProfilerUtil? _profiler = ScreenManager.FrameProfiler;

  public RememberedChunkPatchTests() {
    var platform = Bare<ClientPlatformWindows>();
    Set(platform, "uptimeStopWatch", Stopwatch.StartNew());
    Set(platform, "logger", new NullLogger());
    var api = Bare<ClientCoreAPI>();
    Set(api, "eventapi", Bare<ClientEventAPI>());
    Set(_game, "Platform", platform);
    Set(_game, "WorldMap", _map);
    Set(_game, "api", api);
    Set(_game, "IsPaused", true);
    Set(_game, "PacketHandlers", new ServerPacketHandler<Packet_Server>[256]);
    Set(_map, "game", _game);
    Set(_map, "mapsize", new Vec3i());
    Set(_map, "chunksLock", new object());
    Set(_map, "chunks", new Dictionary<long, ClientChunk>());
    Set(_map, "MapChunks", new Dictionary<long, ClientMapChunk>());
    Set(_map, "index3dMulX", 2097152);
    Set(_map, "index3dMulZ", 2097152);
    Set(_map, "prevChunkX", -1);
    _pool = new ClientChunkDataPool(32, _game);
    _ = new SystemUnloadChunks(_game);
    ScreenManager.FrameProfiler = new FrameProfilerUtil(_ => { });
    Assert.True(RememberedChunkPatch.Apply(_harmony, _log));
  }

  public void Dispose() {
    _harmony.UnpatchAll(Id);
    ScreenManager.FrameProfiler = _profiler;
  }

  private static T Bare<T>() =>
    (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

  private static void Set(object on, string name, object? value) =>
    AccessTools.Field(on.GetType(), name).SetValue(on, value);

  private static int[] Postfixes() =>
    [
      .. Targets.Select(t =>
        Harmony
          .GetPatchInfo(AccessTools.Method(t.Type, t.Method))
          ?.Postfixes.Count(p => p.owner == Id)
        ?? 0
      ),
    ];

  private IWorldChunk? Ask() =>
    ((IChunkProvider)_map).GetUnpackedChunkFast(X, Y, Z);

  private ClientChunk Arrive(string method) {
    ClientChunk chunk = ClientChunk.CreateNew(_pool);
    var packet = new Packet_ServerChunk {
      X = X,
      Y = Y,
      Z = Z,
    };
    AccessTools
      .Method(typeof(ClientWorldMap), method)
      .Invoke(_map, [packet, chunk]);
    return chunk;
  }

  private void Unload() {
    var gone = new Packet_UnloadServerChunk();
    gone.SetX([X]);
    gone.SetY([Y]);
    gone.SetZ([Z]);
    _game.PacketHandlers[UnloadPacket](
      new Packet_Server { UnloadChunk = gone }
    );
  }

  // Fails without the patch of loadChunkMT.
  [Fact]
  public void A_chunk_asked_for_while_absent_is_found_once_loaded() {
    Assert.Null(Ask());
    ClientChunk chunk = Arrive("loadChunkMT");
    Assert.Same(chunk, Ask());
  }

  // Fails without the patch of OverloadChunkMT.
  [Fact]
  public void A_replaced_chunk_gives_way_to_the_new_one() {
    ClientChunk old = Arrive("loadChunkMT");
    // The game puts a replacement off within 500 ms of the last tesselation.
    Set(old, "lastTesselationMs", -1000L);
    Assert.Same(old, Ask());
    ClientChunk chunk = Arrive("OverloadChunkMT");
    Assert.Same(chunk, Ask());
  }

  // Fails without the patch of HandleChunkUnload.
  [Fact]
  public void An_unloaded_chunk_is_gone() {
    ClientChunk chunk = Arrive("loadChunkMT");
    Assert.Same(chunk, Ask());
    Unload();
    Assert.True(chunk.Disposed);
    Assert.Null(Ask());
  }

  // Fails when the reset does not take the lock a lookup on another thread holds.
  [Fact]
  public void The_reset_waits_for_a_lookup_on_another_thread() {
    ClientChunk chunk = Arrive("loadChunkMT");
    Assert.Same(chunk, Ask());
    var reset = new Thread(() => RememberedChunkPatch.Forget(_map)) {
      IsBackground = true,
    };
    FieldInfo remembered = AccessTools.Field(
      typeof(ClientWorldMap),
      "prevChunk"
    );
    lock (AccessTools
      .Field(typeof(ClientWorldMap), "chunksLock")
      .GetValue(_map)!) {
      reset.Start();
      Assert.False(reset.Join(200));
      Assert.Same(chunk, remembered.GetValue(_map));
    }
    Assert.True(reset.Join(5000));
    Assert.Null(remembered.GetValue(_map));
  }

  // Fails when a second call stacks a second postfix.
  [Fact]
  public void A_second_apply_patches_nothing_more() {
    Assert.True(RememberedChunkPatch.Apply(_harmony, _log));
    Assert.Equal([1, 1, 1], Postfixes());
  }

  // Each fails when its member is not looked for before the patches go on; the last when a failure to bind is thrown on.
  [Theory]
  [InlineData("load", "ClientWorldMap.gone")]
  [InlineData("replace", "ClientWorldMap.gone")]
  [InlineData("unload", "SystemUnloadChunks.gone")]
  [InlineData("game", "ClientSystem.gone")]
  [InlineData("lock", "ClientWorldMap.gone")]
  [InlineData("x", "ClientWorldMap.gone")]
  [InlineData("chunk", "ClientWorldMap.gone")]
  [InlineData("type", "prevChunk")]
  public void A_member_the_game_lacks_is_warned_of_and_patches_nothing(
    string what,
    string named
  ) {
    var own = new RememberedChunkPatch.Names();
    var names = what switch {
      "load" => own with { Load = "gone" },
      "replace" => own with { Replace = "gone" },
      "unload" => own with { Unload = "gone" },
      "game" => own with { Game = "gone" },
      "lock" => own with { Lock = "gone" },
      "x" => own with { X = "gone" },
      "chunk" => own with { Chunk = "gone" },
      _ => own with { X = "prevChunk" },
    };
    _harmony.UnpatchAll(Id);
    _log.Expect(EnumLogType.Warning, "light in newly loaded chunks is off");
    Assert.False(RememberedChunkPatch.Apply(_harmony, _log, names));
    Assert.Contains(named, Assert.Single(_log.Warnings));
    Assert.Equal([0, 0, 0], Postfixes());
  }
}
