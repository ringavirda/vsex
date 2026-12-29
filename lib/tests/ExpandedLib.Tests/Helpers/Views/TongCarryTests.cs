using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A long item's carry clip while the piece is in tongs, through the load pass and the item's own call.</summary>
[Collection("ItemViews")]
public class TongCarryTests {
  private static string Fixture =>
    Path.Combine(
      RepoPaths.Root,
      "lib",
      "tests",
      "ExpandedLib.Tests",
      "Helpers",
      "Views",
      "Fixtures",
      "viewsfixture"
    );

  private static Item Tongs(bool heatResistant) =>
    new() {
      Code = new AssetLocation("game", "tongs"),
      Attributes = new JsonObject(
        new JObject { ["heatResistant"] = heatResistant }
      ),
    };

  private static string? Idle(TestWorld world, ItemStack held, Item? left) {
    var right = new DummySlot(held);
    var agent = new EntityAgent {
      World = world.World,
      RightHandItemSlot = right,
      LeftHandItemSlot = new DummySlot(
        left == null ? null : new ItemStack(left)
      ),
    };
    return held.Collectible.GetHeldTpIdleAnimation(
      right,
      agent,
      EnumHand.Right
    );
  }

  private static ItemStack Shaft(TestWorld world, float temperature) {
    var stack = new ItemStack(
      world.World.GetItem(new AssetLocation("viewsfixture:longshaft"))
    );
    stack.Collectible.SetTemperature(world.World, stack, temperature);
    return stack;
  }

  // Fails when the pass attaches nothing, or the behaviour passes a hot piece through.
  [Fact]
  public void A_hot_long_piece_in_tongs_has_no_carry() {
    using var world = new TestWorld();
    world.LoadAsGame([Fixture]);

    Assert.Null(Idle(world, Shaft(world, 900), Tongs(true)));
  }

  // Fails when the temperature is not read: the cold piece then loses its carry.
  [Fact]
  public void The_carry_follows_the_piece_as_it_cools_and_heats() {
    using var world = new TestWorld();
    world.LoadAsGame([Fixture]);
    ItemStack stack = Shaft(world, 20);

    Assert.Equal("exlib-longcarry2", Idle(world, stack, Tongs(true)));
    stack.Collectible.SetTemperature(world.World, stack, 900);
    Assert.Null(Idle(world, stack, Tongs(true)));
    stack.Collectible.SetTemperature(world.World, stack, 20);
    Assert.Equal("exlib-longcarry2", Idle(world, stack, Tongs(true)));
  }

  // Fails when the left hand is not read, or anything in it counts as tongs.
  [Fact]
  public void A_hot_long_piece_without_tongs_keeps_its_carry() {
    using var world = new TestWorld();
    world.LoadAsGame([Fixture]);

    Assert.Equal("exlib-longcarry2", Idle(world, Shaft(world, 900), null));
    Assert.Equal(
      "exlib-longcarry2",
      Idle(world, Shaft(world, 900), Tongs(false))
    );
  }

  // Fails when every piece gets the behaviour, or a second run adds another.
  [Fact]
  public void Only_a_long_carried_piece_gets_the_behaviour_once() {
    using var world = new TestWorld();
    world.LoadAsGame([Fixture]);
    ItemViewsPass.Run(world.Api);
    int Count(string code) =>
      world
        .World.GetItem(new AssetLocation(code))
        .CollectibleBehaviors.Count(b => b is CollectibleBehaviorTongCarry);

    Assert.Equal(1, Count("viewsfixture:longshaft"));
    Assert.Equal(0, Count("viewsfixture:plainbar"));
  }
}
