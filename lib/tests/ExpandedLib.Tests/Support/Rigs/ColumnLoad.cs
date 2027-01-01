using System;
using System.Collections.Generic;
using System.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ExpandedLib.Tests;

/// <summary>Raises what the game raises on the server as a chunk column streams in, in its order.</summary>
internal static class ColumnLoad {
  /// <summary>Runs every handler given to <see cref="EnumServerRunPhase.RunGame"/>, in a world with no column
  /// loaded.</summary>
  /// <param name="api">The API the systems under test were started on.</param>
  /// <param name="tall">The world's height in chunk sections.</param>
  public static void RunGame(ICoreServerAPI api, int tall = 1) {
    api.WorldManager.MapSizeY.Returns(tall * GlobalConstants.ChunkSize);
    api.WorldManager.AllLoadedMapchunks.Returns([]);
    foreach (
      object?[] args in api
        .Event.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IServerEventAPI.ServerRunPhase)
        )
        .Select(c => c.GetArguments())
        .ToList()
    )
      if (args[0] is EnumServerRunPhase.RunGame)
        ((Action)args[1]!)();
  }

  /// <summary>Loads one column: <c>ChunkColumnLoaded</c> while no section of it is loaded, then for each section,
  /// bottom to top, <c>ChunkDirty</c> with <see cref="EnumChunkDirtyReason.NewlyLoaded"/> once that section
  /// is.</summary>
  /// <param name="entered">Runs between the two events; puts the column's blocks into the world.</param>
  public static void Raise(
    ICoreServerAPI api,
    int chunkX,
    int chunkZ,
    IServerChunk[] chunks,
    Action? entered = null,
    int dimension = 0
  ) {
    int bottom = dimension * GlobalConstants.DimensionSizeInChunks;
    int loaded = 0;
    api.WorldManager.GetChunk(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>())
      .Returns(ci => {
        int section = ci.ArgAt<int>(1) - bottom;
        return
          ci.ArgAt<int>(0) == chunkX
          && ci.ArgAt<int>(2) == chunkZ
          && section >= 0
          && section < loaded
          ? chunks[section]
          : null;
      });
    api.Event.ChunkColumnLoaded +=
      NSubstitute.Raise.Event<ChunkColumnLoadedDelegate>(
        new Vec2i(chunkX, chunkZ),
        chunks
      );
    entered?.Invoke();
    for (int section = 0; section < chunks.Length; section++) {
      loaded = section + 1;
      api.Event.ChunkDirty += NSubstitute.Raise.Event<ChunkDirtyDelegate>(
        new Vec3i(chunkX, bottom + section, chunkZ),
        chunks[section],
        EnumChunkDirtyReason.NewlyLoaded
      );
    }
  }
}
