using System;
using ExpandedLib.Testing;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace BrassSconce.Tests;

/// <summary>The collection whose classes take turns with one loaded game; it runs apart from every other
/// test.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LoadedGame : ICollectionFixture<LoadedGame.Held> {
  public const string Name = "LoadedGame";

  public sealed class Held : IDisposable {
    public void Dispose() => GameWorlds.Release();
  }
}

/// <summary>A test on the game loaded with the shear, the sconce and their recipes, put back to how it loaded after each
/// case.</summary>
[Collection(LoadedGame.Name)]
public abstract class LoadedTest : IDisposable {
  private TestWorld? _world;

  protected TestWorld World => _world ??= Loaded();

  private static TestWorld Loaded() {
    TestWorld world = GameWorlds.Get(
      [RepoPaths.Mod("levershear"), RepoPaths.Mod("brasssconce")],
      restore: world => {
        world.LoadRecipes();
        world.MarkSwept();
      }
    );
    var power = new MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
    return world;
  }

  public void Dispose() {
    if (_world?.Sweep() != null)
      GameWorlds.Release();
    GC.SuppressFinalize(this);
  }
}
