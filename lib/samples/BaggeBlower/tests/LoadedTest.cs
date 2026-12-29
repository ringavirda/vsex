using System;
using ExpandedLib.Testing;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The collection whose classes take turns with one loaded game; it runs apart from every other
/// test.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LoadedGame : ICollectionFixture<LoadedGame.Held> {
  public const string Name = "LoadedGame";

  public sealed class Held : IDisposable {
    public void Dispose() => GameWorlds.Release();
  }
}

/// <summary>A test on the game loaded with the sample and its recipes, put back to how it loaded after each
/// case.</summary>
[Collection(LoadedGame.Name)]
public abstract class LoadedTest : IDisposable {
  private TestWorld? _world;

  protected TestWorld World =>
    _world ??= GameWorlds.Get(
      [RepoPaths.Mod("bbm")],
      restore: world => {
        world.LoadRecipes();
        world.MarkSwept();
      }
    );

  public void Dispose() {
    if (_world?.Sweep() != null)
      GameWorlds.Release();
    GC.SuppressFinalize(this);
  }
}
