using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.Client.NoObf;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="OvertakenChunkPatch"/> on the game's own queue of chunk meshes that wait for their
/// upload.</summary>
[Collection(ExHarmonyCollection.Name)]
public class OvertakenChunkPatchTests : IDisposable {
  private const string Id = "exlibtest.overtaken";
  private const string Skipper = "exlibtest.overtaken.skipper";

  private readonly Harmony _harmony = new(Id);
  private readonly RecordingLogger _log = new();
  private readonly SortableQueue<TesselatedChunk> _queue = new();
  private readonly ChunkTesselatorManager _manager = (ChunkTesselatorManager)
    RuntimeHelpers.GetUninitializedObject(typeof(ChunkTesselatorManager));

  public OvertakenChunkPatchTests() {
    var game = (ClientMain)
      RuntimeHelpers.GetUninitializedObject(typeof(ClientMain));
    var map = (ClientWorldMap)
      RuntimeHelpers.GetUninitializedObject(typeof(ClientWorldMap));
    Set(game, "WorldMap", map);
    Set(map, "chunks", Make(map, "chunks"));
    Set(map, "chunksLock", new object());
    Set(_manager, "game", game);
    Set(_manager, "tessChunksQueue", _queue);
    Set(_manager, "tessChunksQueueLock", new object());
    Assert.True(OvertakenChunkPatch.Apply(_harmony, _log));
  }

  public void Dispose() {
    _harmony.UnpatchAll(Id);
    _harmony.UnpatchAll(Skipper);
  }

  private static int Prefixes() =>
    Harmony
      .GetPatchInfo(
        AccessTools.Method(typeof(ChunkTesselatorManager), "TesselateChunk")
      )
      ?.Prefixes.Count
    ?? 0;

  private static bool Skip() => false;

  private static FieldInfo Field(object on, string name) =>
    AccessTools.Field(on.GetType(), name);

  private static void Set(object on, string name, object? value) =>
    Field(on, name).SetValue(on, value);

  private static object Make(object on, string name) =>
    Activator.CreateInstance(Field(on, name).FieldType)!;

  private TesselatedChunk Waiting(int x, int y = 64, int z = 96) {
    var chunk = new TesselatedChunk();
    Set(chunk, "positionX", x * 32);
    Set(chunk, "positionYAndDimension", y);
    Set(chunk, "positionZ", z);
    Set(chunk, "centerParts", Array.Empty<TesselatedChunkPart>());
    Set(chunk, "edgeParts", Array.Empty<TesselatedChunkPart>());
    _queue.Enqueue(chunk);
    return chunk;
  }

  private static (bool Centre, bool Edge) Held(TesselatedChunk chunk) =>
    (
      Field(chunk, "centerParts").GetValue(chunk) != null,
      Field(chunk, "edgeParts").GetValue(chunk) != null
    );

  // The chunk itself is absent from the map, so the game's own method ends after the patch.
  private void Tesselate(bool priority, bool edgeOnly) =>
    _manager.TesselateChunk(1, 2, 3, priority, edgeOnly, out _);

  // Fails when the prefix is not applied, or drops no centre or no edge; the other chunk when it compares no place.
  [Fact]
  public void A_priority_pass_throws_away_the_waiting_mesh_of_its_chunk_alone() {
    TesselatedChunk waiting = Waiting(1);
    TesselatedChunk other = Waiting(2);
    Tesselate(priority: true, edgeOnly: false);
    Assert.Equal((false, false), Held(waiting));
    Assert.Equal((true, true), Held(other));
  }

  // Fails when the centre is dropped whatever the pass covers.
  [Fact]
  public void An_edge_pass_leaves_the_waiting_centre() {
    TesselatedChunk waiting = Waiting(1);
    Tesselate(priority: true, edgeOnly: true);
    Assert.Equal((true, false), Held(waiting));
  }

  // Fails without the return on a pass that has no priority.
  [Fact]
  public void A_pass_without_priority_leaves_what_waits_to_the_merge() {
    TesselatedChunk waiting = Waiting(1);
    Tesselate(priority: false, edgeOnly: false);
    Assert.Equal((true, true), Held(waiting));
  }

  // Each fails when its axis is not compared.
  [Theory]
  [InlineData(96, 96)]
  [InlineData(64, 64)]
  public void A_waiting_mesh_that_differs_in_one_axis_stays(int y, int z) {
    TesselatedChunk other = Waiting(1, y, z);
    Tesselate(priority: true, edgeOnly: false);
    Assert.Equal((true, true), Held(other));
  }

  // Fails on a walk by the queue's RunForEach, which visits nothing at this count.
  [Fact]
  public void A_full_queue_is_walked() {
    TesselatedChunk first = Waiting(1);
    for (int x = 2; x <= 26; x++)
      Waiting(x);
    TesselatedChunk last = Waiting(1);
    Assert.Equal(_queue.maxSize, _queue.Count);
    Tesselate(priority: true, edgeOnly: false);
    Assert.Equal((false, false), Held(first));
    Assert.Equal((false, false), Held(last));
  }

  // Fails when the parts are unset without their buffers going back.
  [Fact]
  public void The_buffers_of_a_dropped_mesh_go_back_to_the_recycler() {
    MeshDataRecycler? before = MeshData.Recycler;
    var recycler = new MeshDataRecycler(null);
    MeshData.Recycler = recycler;
    try {
      TesselatedChunk waiting = Waiting(1);
      MeshData centre = Part(waiting, "centerParts");
      MeshData edge = Part(waiting, "edgeParts");
      Tesselate(priority: true, edgeOnly: false);
      Assert.Equal(
        [centre, edge],
        (IEnumerable<MeshData>)
          Field(recycler, "forRecycling").GetValue(recycler)!
      );
    } finally {
      MeshData.Recycler = before;
    }
  }

  private static MeshData Part(TesselatedChunk chunk, string parts) {
    var mesh = new MeshData(4, 6) { Recyclable = true };
    var part = new TesselatedChunkPart();
    Set(part, "modelDataLod0", mesh);
    Set(chunk, parts, new[] { part });
    return mesh;
  }

  // Fails when the prefix ignores __runOriginal, or runs before the prefix that skips.
  [Fact]
  public void A_skipped_tesselation_leaves_the_waiting_mesh() {
    new Harmony(Skipper).Patch(
      AccessTools.Method(typeof(ChunkTesselatorManager), "TesselateChunk"),
      prefix: new HarmonyMethod(
        AccessTools.Method(typeof(OvertakenChunkPatchTests), nameof(Skip))
      )
    );
    TesselatedChunk waiting = Waiting(1);
    Tesselate(priority: true, edgeOnly: false);
    Assert.Equal((true, true), Held(waiting));
  }

  // Fails when a second call stacks a second prefix.
  [Fact]
  public void A_second_apply_patches_nothing_more() {
    Assert.True(OvertakenChunkPatch.Apply(_harmony, _log));
    Assert.Equal(1, Prefixes());
  }

  // Fails when a missing member is not named, or when a failure to bind is thrown on.
  [Theory]
  [InlineData("field", "TesselatedChunk.gone")]
  [InlineData("target", "ChunkTesselatorManager.gone")]
  [InlineData("method", "TesselatedChunk.gone")]
  [InlineData("type", "chunk")]
  public void A_member_the_game_lacks_is_warned_of_and_patches_nothing(
    string what,
    string named
  ) {
    var names = what switch {
      "field" => new OvertakenChunkPatch.Names { X = "gone" },
      "target" => new OvertakenChunkPatch.Names { Target = "gone" },
      "method" => new OvertakenChunkPatch.Names { Free = "gone" },
      _ => new OvertakenChunkPatch.Names { X = "chunk" },
    };
    _harmony.UnpatchAll(Id);
    _log.Expect(EnumLogType.Warning, "overtaken chunk meshes is off");
    Assert.False(OvertakenChunkPatch.Apply(_harmony, _log, names));
    Assert.Contains(named, Assert.Single(_log.Warnings));
    Assert.Equal(0, Prefixes());
  }

  // Fails when a game that refuses the older mesh is patched all the same.
  [Fact]
  public void A_game_that_refuses_the_older_mesh_is_left_alone() {
    _harmony.UnpatchAll(Id);
    var names = new OvertakenChunkPatch.Names { Refused = "positionX" };
    Assert.False(OvertakenChunkPatch.Apply(_harmony, _log, names));
    Assert.Empty(_log.Warnings);
    Assert.Equal(0, Prefixes());
  }
}
