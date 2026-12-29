using System;
using System.Diagnostics;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The loaded game with iiex, shared by every test of a class. Tests that place blocks take a cell of their
/// own from <see cref="Cell"/>.</summary>
/// <remarks>The classes of <see cref="IiexWorldCollection"/> take turns with one world, swept back to how it was after
/// its load when each ends, and loaded again when a class changed what a sweep cannot put back.</remarks>
public sealed class IiexWorld : IDisposable {
  private const int ChunkSize = 32;
  private readonly TestWorld _world = Shared();
  private string? _user;
  private int _next;

  public TestWorld World {
    get {
      _user ??= UserOf(new StackTrace());
      return _world;
    }
  }

  private static TestWorld Shared() {
    var watch = Stopwatch.StartNew();
    return GameWorlds.Get(
      [RepoPaths.Mod("iiex")],
      restore: world => {
        ItemViewsCollection.Reseed();
        world.MarkSwept();
        ItemViewsCollection.LogLoad("load", watch.Elapsed.TotalSeconds);
      },
      variant: "swept"
    );
  }

  // The test class whose constructor first reads the world: a base class of tests is the inner frame.
  private static string UserOf(StackTrace stack) =>
    stack
      .GetFrames()
      .Select(f => f.GetMethod()?.DeclaringType)
      .LastOrDefault(t =>
        t?.GetInterfaces()
          .Any(i =>
            i.IsGenericType
            && i.GetGenericTypeDefinition() == typeof(IClassFixture<>)
          ) == true
      )
      ?.Name
    ?? "?";

  /// <summary>The next unused corner on the ground layer of the loaded chunk, <paramref name="stride"/> blocks
  /// from its neighbours. The cells run out after (32 / stride)^2 calls.</summary>
  public BlockPos Cell(int stride = 4) {
    int perRow = ChunkSize / stride;
    World.Drops.Clear();
    World.Spawns.Clear();
    int n = _next++;
    if (n >= perRow * perRow) {
      throw new InvalidOperationException(
        "No free cell left in the loaded chunk."
      );
    }
    return new BlockPos(n % perRow * stride, 0, n / perRow * stride);
  }

  /// <summary>Gives the cell most recently taken from <see cref="Cell"/> back, for a test that leaves nothing in it.
  /// Call it before any other test of the class takes a cell.</summary>
  public void ReleaseLast() => _next--;

  public void Dispose() {
    if (_world.Sweep() is { } dirty) {
      ItemViewsCollection.LogDirty(_user ?? "?", dirty);
      GameWorlds.Release();
    }
    ItemViewsCollection.Reseed();
  }
}
