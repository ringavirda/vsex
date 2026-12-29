using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The iron rod, the horn routes' blank, is heated on the forge: vanilla's forge takes only items that set
/// <c>forgable</c>, and the patch sets it on the iron rod alone.</summary>
[Collection(SharedIiex.Name)]
public class RodForgableTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private bool Forgable(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code));
    Assert.NotNull(item);
    return item.Attributes?.IsTrue("forgable") == true;
  }

  // Fails when the patch is deleted, its path or file moves, or its type pattern misses the iron rod.
  [Fact]
  public void The_iron_rod_is_forgable() {
    Assert.True(Forgable("game:rod-iron"));
  }

  // Fails when the patch is made for every metal's rod.
  [Fact]
  public void Another_metals_rod_is_not() {
    Assert.False(Forgable("game:rod-copper"));
  }
}
