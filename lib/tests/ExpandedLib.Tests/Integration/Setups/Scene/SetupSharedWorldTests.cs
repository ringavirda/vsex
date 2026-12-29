using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests.Setups;

/// <summary>Two setup scenes over one loaded world.</summary>
public class SetupSharedWorldTests {
  // Fails when the scenes' players share a uid: the first entity then answers with the second player,
  // whose hotbar a construction stage reads and finds empty.
  [Fact]
  public void Each_scene_has_a_player_its_own_entity_answers_with() {
    using var world = new TestWorld();
    using SetupScene first = SetupScene.Over(world, "first");
    using SetupScene second = SetupScene.Over(world, "second");
    TestPlayer one = first.Player;
    TestPlayer two = second.Player;

    Assert.Same(one.Player, one.Entity.Player);
    Assert.Same(two.Player, two.Entity.Player);
  }
}
