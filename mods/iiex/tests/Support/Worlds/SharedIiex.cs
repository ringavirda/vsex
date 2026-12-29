using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The collection whose classes read one loaded iiex world; it runs apart from every other test, as
/// <see cref="ItemViewsCollection"/> does.</summary>
[CollectionDefinition(SharedIiex.Name, DisableParallelization = true)]
public sealed class SharedIiexCollection : ICollectionFixture<SharedIiex>;

/// <summary>One loaded game with iiex, its recipes, the craft-sequence gate, the normal recipe costs and the
/// stackfoot furnaces and casing irons set up, for the classes that only read it. A class that places, registers
/// or sets anything keeps a world of its own.</summary>
public sealed class SharedIiex : IDisposable {
  public const string Name = "SharedIiex";

  private static Stopwatch _since = new();

  /// <summary>The shared world; read per use, since another load in the process replaces it.</summary>
  public TestWorld World => Get();

  /// <summary>The shared world, loaded on first use and again after any other load in the process.</summary>
  internal static TestWorld Get() {
    _since = Stopwatch.StartNew();
    return GameWorlds.Get([RepoPaths.Mod("iiex")], restore: Prepare);
  }

  internal static void Prepare(TestWorld world) {
    ItemViewsCollection.LogLoad("load", _since.Elapsed.TotalSeconds);
    ItemViewsCollection.Reseed();
    CraftWalkGuards.AddRecipes(world);
    CraftSequenceGate.Register(world.Api.Event);
    Dictionary<string, RecipeCostEntry> catalogue =
      IiexRecipeConfig.DefaultCatalogue();
    ExRecipeCosts.EnsureNormalExtracted(world.Api, catalogue);
    ExRecipeCosts.Apply(world.Api, catalogue, ExRecipeCosts.ProfileNormal);
    foreach (
      Block block in world.World.Blocks.Where(b =>
        b?.Code?.Path.StartsWith("furnace-stackfoot") == true
      )
    )
      block.OnLoadedNative(world.Api);
    CasingIrons.Attach(world.Api);
  }

  public void Dispose() {
    GameWorlds.Release();
    ItemViewsCollection.Reseed();
  }
}
