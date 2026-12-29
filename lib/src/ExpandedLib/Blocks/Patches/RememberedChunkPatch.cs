using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.Client.NoObf;

namespace ExpandedLib.Blocks;

/// <summary>Makes the client's map forget the chunk it looked up last whenever a chunk is loaded, replaced or unloaded.
/// The game keeps that one answer, an absent chunk too, and its light code then lights nothing, or a chunk that is
/// gone, until it asks for another.</summary>
/// <remarks>Patched by hand: no attribute may name a game type, so a renamed one costs this mend alone. The game reads
/// and writes the remembered chunk under the lock of its chunk table alone, and the postfixes run on the main thread
/// once the table has changed: a lookup before the reset is forgotten by it, a later one reads the changed
/// table.</remarks>
internal static class RememberedChunkPatch {
  /// <summary>The game's member names the mend reads.</summary>
  internal sealed record Names {
    public string Load { get; init; } = "loadChunkMT";
    public string Replace { get; init; } = "OverloadChunkMT";
    public string Unload { get; init; } = "HandleChunkUnload";
    public string Game { get; init; } = "game";
    public string Lock { get; init; } = "chunksLock";
    public string X { get; init; } = "prevChunkX";
    public string Chunk { get; init; } = "prevChunk";
  }

  /// <summary>The game's members as bound.</summary>
  private sealed record Members(
    AccessTools.FieldRef<ClientSystem, ClientMain> Game,
    AccessTools.FieldRef<ClientWorldMap, object> Lock,
    AccessTools.FieldRef<ClientWorldMap, int> X,
    AccessTools.FieldRef<ClientWorldMap, IWorldChunk?> Chunk
  );

  // Set before the patches go on, so a postfix never meets null.
  private static Members _game = null!;

  /// <summary>Patches the client's map under <paramref name="harmony"/>'s id. For a client: a server's map has its
  /// own lookup.</summary>
  /// <param name="harmony">The id whose <c>UnpatchAll</c> takes the patches off.</param>
  /// <param name="logger">Receives one warning when a member is missing or a patch does not apply.</param>
  /// <param name="names">The members to bind; null for the game's own.</param>
  /// <returns>True when the patches are on; false with the warning. Never throws.</returns>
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
      "The mend of light in newly loaded chunks is off, so a light placed there may leave its surroundings dark: {0}",
      why
    );

  // Never inlined: a renamed game type fails this method's compilation, which must happen inside Apply's try.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static bool Bind(Harmony harmony, ILogger logger, Names names) {
    List<string> missing =
    [
      .. new (Type Type, string Field)[]
      {
        (typeof(ClientSystem), names.Game),
        (typeof(ClientWorldMap), names.Lock),
        (typeof(ClientWorldMap), names.X),
        (typeof(ClientWorldMap), names.Chunk),
      }
        .Where(m => AccessTools.Field(m.Type, m.Field) == null)
        .Select(m => $"{m.Type.Name}.{m.Field}"),
    ];
    (Type Type, string Method, string Postfix)[] targets =
    [
      (typeof(ClientWorldMap), names.Load, nameof(MapPostfix)),
      (typeof(ClientWorldMap), names.Replace, nameof(MapPostfix)),
      (typeof(SystemUnloadChunks), names.Unload, nameof(UnloadPostfix)),
    ];
    missing.AddRange(
      targets
        .Where(t => AccessTools.Method(t.Type, t.Method) == null)
        .Select(t => $"{t.Type.Name}.{t.Method}")
    );
    if (missing.Count > 0) {
      Off(logger, "the game has no " + string.Join(", ", missing));
      return false;
    }

    _game = new Members(
      AccessTools.FieldRefAccess<ClientSystem, ClientMain>(names.Game),
      AccessTools.FieldRefAccess<ClientWorldMap, object>(names.Lock),
      AccessTools.FieldRefAccess<ClientWorldMap, int>(names.X),
      AccessTools.FieldRefAccess<ClientWorldMap, IWorldChunk?>(names.Chunk)
    );

    foreach ((Type type, string method, string name) in targets) {
      MethodInfo target = AccessTools.Method(type, method);
      MethodInfo postfix = AccessTools.Method(
        typeof(RememberedChunkPatch),
        name
      );
      if (
        Harmony
          .GetPatchInfo(target)
          ?.Postfixes.Any(p => p.PatchMethod == postfix) != true
      )
        harmony.Patch(target, postfix: new HarmonyMethod(postfix));
    }
    return true;
  }

  private static void MapPostfix(ClientWorldMap __instance) =>
    Forget(__instance);

  private static void UnloadPostfix(ClientSystem __instance) =>
    Forget(_game.Game(__instance).WorldMap);

  /// <summary>Sets the remembered chunk of <paramref name="map"/> to that of a new map, under the map's own lock. Any
  /// thread; needs an <see cref="Apply"/> that bound.</summary>
  internal static void Forget(ClientWorldMap map) {
    lock (_game.Lock(map)) {
      _game.X(map) = -1;
      _game.Chunk(map) = null;
    }
  }
}
