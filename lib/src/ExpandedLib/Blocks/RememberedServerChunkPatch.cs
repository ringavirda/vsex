using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.Server;

namespace ExpandedLib.Blocks;

/// <summary>Makes the server's map read its chunk table at every lookup of its light code. The game keeps the last
/// answer, an absent or unloaded chunk too, and then lights nothing in a chunk that has come back until it asks for
/// another.</summary>
/// <remarks>Patched by hand: no attribute may name a game type, so a renamed one costs this mend alone. The relight
/// thread and the main thread look chunks up while the main thread changes the table, and block entities may ask for
/// light in the middle of a load, so the answer is forgotten by the lookup and not by the load.</remarks>
internal static class RememberedServerChunkPatch {
  /// <summary>The game's member names the mend reads.</summary>
  internal sealed record Names {
    public string Lookup { get; init; } = "GetUnpackedChunkFast";
    public string X { get; init; } = "prevChunkX";
  }

  /// <summary>Patches the server's map under <paramref name="harmony"/>'s id.</summary>
  /// <param name="harmony">The id whose <c>UnpatchAll</c> takes the patch off.</param>
  /// <param name="logger">Receives one warning when a member is missing or the patch does not apply.</param>
  /// <param name="names">The members to bind; null for the game's own.</param>
  /// <returns>True when the patch is on; false with the warning. Never throws.</returns>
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
      "The mend of the server's light in newly loaded chunks is off, so a light placed there may leave its surroundings dark: {0}",
      why
    );

  // Never inlined: a renamed game type fails this method's compilation, which must happen inside Apply's try.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static bool Bind(Harmony harmony, ILogger logger, Names names) {
    MethodInfo? lookup = AccessTools.Method(
      typeof(ServerWorldMap),
      names.Lookup
    );
    List<string> missing = [];
    if (lookup == null)
      missing.Add($"{nameof(ServerWorldMap)}.{names.Lookup}");
    if (
      AccessTools.Field(typeof(ServerWorldMap), names.X)?.FieldType
      != typeof(int)
    )
      missing.Add($"{nameof(ServerWorldMap)}.{names.X}");
    if (missing.Count > 0) {
      Off(logger, "the game has no " + string.Join(", ", missing));
      return false;
    }

    MethodInfo forget = AccessTools.Method(
      typeof(RememberedServerChunkPatch),
      nameof(Forget)
    );
    if (
      Harmony.GetPatchInfo(lookup)?.Prefixes.Any(p => p.PatchMethod == forget)
      != true
    )
      harmony.Patch(lookup, prefix: new HarmonyMethod(forget));
    return true;
  }

  // Takes no lock: what another thread remembers after this write it has read from the table after it.
  // No position has this chunk X; -1 is one a cell beyond the world's edge has.
  private static void Forget(ref int ___prevChunkX) =>
    ___prevChunkX = int.MinValue;
}
