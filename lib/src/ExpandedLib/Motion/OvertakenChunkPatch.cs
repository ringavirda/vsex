using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.Client.NoObf;

namespace ExpandedLib.Motion;

/// <summary>Throws away a chunk mesh that waits for its upload once the same chunk is tesselated with priority. The
/// game 1.22 uploads the priority mesh first and the older one over it, which takes a still body out of the chunk
/// until its next redraw; from 1.23 the game refuses the older one itself.</summary>
/// <remarks>Patched by hand: no attribute may name a game type, so a renamed one costs this mend alone. The prefix
/// runs on the tesselation thread. A pass over the chunk's edge alone leaves a waiting centre.</remarks>
internal static class OvertakenChunkPatch {
  /// <summary>The game's member names the mend reads.</summary>
  internal sealed record Names {
    public string Target { get; init; } = "TesselateChunk";
    public string Queue { get; init; } = "tessChunksQueue";
    public string Lock { get; init; } = "tessChunksQueueLock";
    public string Entries { get; init; } = "array";
    public string X { get; init; } = "positionX";
    public string Y { get; init; } = "positionYAndDimension";
    public string Z { get; init; } = "positionZ";
    public string Centre { get; init; } = "centerParts";
    public string Edge { get; init; } = "edgeParts";
    public string Free { get; init; } = "Dispose";

    // The field by which a game that refuses the older mesh itself is known.
    public string Refused { get; init; } = "centerTesselationId";
  }

  private const int ChunkSize = 32;

  /// <summary>The game's members as bound: the fields to read and write, and the call that frees a mesh.</summary>
  private sealed record Members(
    AccessTools.FieldRef<
      ChunkTesselatorManager,
      SortableQueue<TesselatedChunk>?
    > Queue,
    AccessTools.FieldRef<ChunkTesselatorManager, object> Lock,
    AccessTools.FieldRef<
      SortableQueue<TesselatedChunk>,
      TesselatedChunk?[]
    > Entries,
    AccessTools.FieldRef<TesselatedChunk, int> X,
    AccessTools.FieldRef<TesselatedChunk, int> Y,
    AccessTools.FieldRef<TesselatedChunk, int> Z,
    AccessTools.FieldRef<TesselatedChunk, TesselatedChunkPart[]?> Centre,
    AccessTools.FieldRef<TesselatedChunk, TesselatedChunkPart[]?> Edge,
    Action<TesselatedChunk, TesselatedChunkPart[]?> Free
  );

  // Set before the patch goes on, so the prefix never meets null.
  private static Members _game = null!;

  /// <summary>Patches the game's tesselation under <paramref name="harmony"/>'s id. For a client: only a client
  /// tesselates.</summary>
  /// <param name="harmony">The id whose <c>UnpatchAll</c> takes the patch off.</param>
  /// <param name="logger">Receives one warning when a member is missing or the patch does not apply.</param>
  /// <param name="names">The members to bind; null for the game's own.</param>
  /// <returns>True when the patch is on; false with the warning, or without one on a game that needs no
  /// patch. Never throws.</returns>
  internal static bool Apply(
    Harmony harmony,
    ILogger logger,
    Names? names = null
  ) {
    try {
      return Bind(harmony, logger, names ?? new Names());
    } catch (Exception e) {
      Off(logger, e.Message);
      return false;
    }
  }

  private static void Off(ILogger logger, string why) =>
    logger.Warning(
      "The mend of overtaken chunk meshes is off, so a block or machine may be drawn incomplete until its chunk is redrawn: {0}",
      why
    );

  // Never inlined: a renamed game type fails this method's compilation, which must happen inside Apply's try.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static bool Bind(Harmony harmony, ILogger logger, Names names) {
    if (AccessTools.Field(typeof(TesselatedChunk), names.Refused) != null)
      return false;

    List<string> missing =
    [
      .. new (Type Type, string Field)[]
      {
        (typeof(ChunkTesselatorManager), names.Queue),
        (typeof(ChunkTesselatorManager), names.Lock),
        (typeof(SortableQueue<TesselatedChunk>), names.Entries),
        (typeof(TesselatedChunk), names.X),
        (typeof(TesselatedChunk), names.Y),
        (typeof(TesselatedChunk), names.Z),
        (typeof(TesselatedChunk), names.Centre),
        (typeof(TesselatedChunk), names.Edge),
      }
        .Where(m => AccessTools.Field(m.Type, m.Field) == null)
        .Select(m => $"{m.Type.Name}.{m.Field}"),
    ];
    MethodInfo? target = AccessTools.Method(
      typeof(ChunkTesselatorManager),
      names.Target
    );
    if (target == null)
      missing.Add($"{nameof(ChunkTesselatorManager)}.{names.Target}");
    MethodInfo? free = AccessTools.Method(
      typeof(TesselatedChunk),
      names.Free,
      [typeof(TesselatedChunkPart[])]
    );
    if (free == null)
      missing.Add($"{nameof(TesselatedChunk)}.{names.Free}");
    if (missing.Count > 0) {
      Off(logger, "the game has no " + string.Join(", ", missing));
      return false;
    }

    _game = new Members(
      AccessTools.FieldRefAccess<
        ChunkTesselatorManager,
        SortableQueue<TesselatedChunk>?
      >(names.Queue),
      AccessTools.FieldRefAccess<ChunkTesselatorManager, object>(names.Lock),
      AccessTools.FieldRefAccess<
        SortableQueue<TesselatedChunk>,
        TesselatedChunk?[]
      >(names.Entries),
      AccessTools.FieldRefAccess<TesselatedChunk, int>(names.X),
      AccessTools.FieldRefAccess<TesselatedChunk, int>(names.Y),
      AccessTools.FieldRefAccess<TesselatedChunk, int>(names.Z),
      AccessTools.FieldRefAccess<TesselatedChunk, TesselatedChunkPart[]?>(
        names.Centre
      ),
      AccessTools.FieldRefAccess<TesselatedChunk, TesselatedChunkPart[]?>(
        names.Edge
      ),
      AccessTools.MethodDelegate<
        Action<TesselatedChunk, TesselatedChunkPart[]?>
      >(free)
    );

    MethodInfo prefix = AccessTools.Method(
      typeof(OvertakenChunkPatch),
      nameof(Prefix)
    );
    if (
      Harmony.GetPatchInfo(target)?.Prefixes.Any(p => p.PatchMethod == prefix)
      != true
    )
      // Last, so that __runOriginal carries what every other prefix decided.
      harmony.Patch(
        target,
        prefix: new HarmonyMethod(prefix) { priority = Priority.Last }
      );
    return true;
  }

  private static void Prefix(
    ChunkTesselatorManager __instance,
    int chunkX,
    int chunkY,
    int chunkZ,
    bool priority,
    bool skipChunkCenter,
    bool __runOriginal
  ) {
    // A skipped tesselation makes no mesh to replace the waiting one.
    if (!priority || !__runOriginal)
      return;
    var at = new Vec3i(
      chunkX * ChunkSize,
      chunkY * ChunkSize,
      chunkZ * ChunkSize
    );
    lock (_game.Lock(__instance)) {
      SortableQueue<TesselatedChunk>? queue = _game.Queue(__instance);
      if (queue == null)
        return;
      // Every slot, free ones null: the game's RunForEach visits nothing in a full queue.
      foreach (TesselatedChunk? waiting in _game.Entries(queue)) {
        if (
          waiting == null
          || _game.X(waiting) != at.X
          || _game.Y(waiting) != at.Y
          || _game.Z(waiting) != at.Z
        )
          continue;
        if (!skipChunkCenter)
          Take(waiting, _game.Centre);
        Take(waiting, _game.Edge);
      }
    }
  }

  private static void Take(
    TesselatedChunk waiting,
    AccessTools.FieldRef<TesselatedChunk, TesselatedChunkPart[]?> parts
  ) {
    _game.Free(waiting, parts(waiting));
    parts(waiting) = null;
  }
}
