using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary><see cref="IiexWorld"/>: a class that leaves the shared world sweepable hands it on, one that does not has
/// it loaded again.</summary>
[Collection(IiexWorldCollection.Name)]
public class IiexWorldTests {
  // Fails when Dispose does not release a refused world, or the world shares its key with SharedIiex.
  [Fact]
  public void The_next_fixture_takes_the_swept_world_and_not_a_refused_one() {
    var first = new IiexWorld();
    TestWorld held = first.World;
    first.Dispose();

    var second = new IiexWorld();
    Assert.Same(held, second.World);
    Item rod = held.GetItem(new AssetLocation("game:rod-iron"));
    rod.Durability++;
    second.Dispose();

    var third = new IiexWorld();
    TestWorld loaded = third.World;
    Assert.NotSame(held, loaded);
    third.Dispose();

    Assert.NotSame(loaded, SharedIiex.Get());
  }
}
