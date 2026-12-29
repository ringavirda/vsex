using System;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The collection whose classes take turns with the world of <see cref="IiexWorld"/>; it runs apart from every
/// other test, so no class that loads a world of its own runs between two of them.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class IiexWorldCollection
  : ICollectionFixture<IiexWorldCollection.Held> {
  public const string Name = "IiexWorld";

  /// <summary>Releases the held world and re-seeds the registries when the last class has run.</summary>
  public sealed class Held : IDisposable {
    public void Dispose() {
      GameWorlds.Release();
      ItemViewsCollection.Reseed();
    }
  }
}
