using System;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.StrokeCounter;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the shared stroke counter on a fixture block: fit, take off, drop, counting, the hidden
/// element paths and their persistence.</summary>
public class StrokeCounterBehaviourTests {
  private const string CounterCode = "iiex:strokecounter";
  private const string HiddenProperties =
    "{\"hiddenElements\":[\"Counter\",\"Drive/CrankShaft/CounterCam\"]}";

  private sealed class StubBlockEntity : BlockEntity;

  private static Shape Drawn() =>
    new() {
      Elements =
      [
        new ShapeElement { Name = "Counter" },
        new ShapeElement
        {
          Name = "Drive",
          Children =
          [
            new ShapeElement
            {
              Name = "CrankShaft",
              Children =
              [
                new ShapeElement { Name = "CounterCam" },
                new ShapeElement { Name = "CounterCollar" },
              ],
            },
          ],
        },
        new ShapeElement { Name = "CounterPad" },
      ],
    };

  private static BEBehaviorStrokeCounter Machine(TestWorld world) {
    var block = TestBlocks.Configure(
      new Block(),
      "iiex:strokecounterfixture",
      1
    );
    var be = new StubBlockEntity { Pos = new BlockPos(0, 0, 0), Block = block };
    world.Place(be.Pos, block, be);
    world.Attach(be);
    var counter = new BEBehaviorStrokeCounter(be);
    be.Behaviors.Add(counter);
    counter.Initialize(
      world.Api,
      new JsonObject(JToken.Parse(HiddenProperties))
    );
    return counter;
  }

  private static TestPlayer Holding(TestWorld world, string code) {
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(new ItemStack(world.RegisterItem(code)));
    return player;
  }

  // Fails when fitting leaves the counter in the hand, or does not set the fitted state.
  [Fact]
  public void Fitting_takes_one_counter_and_sets_the_state() {
    var world = new TestWorld();
    var counter = Machine(world);
    var player = Holding(world, CounterCode);

    Assert.True(counter.TryFit(player.ActiveSlot));

    Assert.True(counter.Fitted);
    Assert.True(player.ActiveSlot.Empty);
  }

  // Fails when a second counter is taken onto a machine that already carries one.
  [Fact]
  public void A_second_counter_is_refused_while_one_is_fitted() {
    var world = new TestWorld();
    var counter = Machine(world);
    var player = Holding(world, CounterCode);
    counter.TryFit(player.ActiveSlot);
    player.Hold(new ItemStack(world.RegisterItem(CounterCode)));

    Assert.False(counter.TryFit(player.ActiveSlot));

    Assert.True(counter.Fitted);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when a same-path item from another domain is fitted as the counter.
  [Fact]
  public void Another_domains_counter_item_is_refused() {
    var world = new TestWorld();
    var counter = Machine(world);
    var player = Holding(world, "othermod:strokecounter");

    Assert.False(counter.TryFit(player.ActiveSlot));

    Assert.False(counter.Fitted);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when an iiex item of another path is fitted as the counter.
  [Fact]
  public void Another_iiex_item_is_refused() {
    var world = new TestWorld();
    var counter = Machine(world);
    var player = Holding(world, "iiex:safetyvalve");

    Assert.False(counter.TryFit(player.ActiveSlot));

    Assert.False(counter.Fitted);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when strokes count on an unfitted machine, or a fitted counter drops its strokes.
  [Fact]
  public void Strokes_count_only_while_fitted() {
    var world = new TestWorld();
    var counter = Machine(world);

    counter.CountStrokes(5);
    Assert.Equal(0, counter.Strokes);

    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    counter.CountStrokes(5);
    counter.CountStrokes(3);
    Assert.Equal(8, counter.Strokes);
  }

  // Fails when a taken counter is lost instead of given to the player, or the fitted state stays set.
  [Fact]
  public void Taking_the_counter_off_gives_it_to_the_player() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    var player = TestPlayer.Create(world);
    player
      .Player.InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });

    Assert.True(counter.TryRemove(player.Player));

    Assert.False(counter.Fitted);
    player
      .Player.InventoryManager.Received()
      .TryGiveItemstack(
        Arg.Is<ItemStack>(s => s.Collectible.Code.ToString() == CounterCode)
      );
    Assert.Empty(world.Drops);
  }

  // Fails when taking off an unfitted counter reports a removal, or hands out an item.
  [Fact]
  public void Taking_off_with_none_fitted_does_nothing() {
    var world = new TestWorld();
    world.RegisterItem(CounterCode);
    var counter = Machine(world);
    var player = TestPlayer.Create(world);

    Assert.False(counter.TryRemove(player.Player));

    player
      .Player.InventoryManager.DidNotReceive()
      .TryGiveItemstack(Arg.Any<ItemStack>());
    Assert.Empty(world.Drops);
  }

  // Fails when a counter the full inventory refuses is lost instead of set at the player's feet.
  [Fact]
  public void A_counter_the_inventory_refuses_lands_at_the_feet() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    var player = TestPlayer.Create(world);
    player
      .Player.InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(false);

    Assert.True(counter.TryRemove(player.Player));

    Assert.Single(world.Drops);
  }

  // Fails when a break leaves a fitted counter on the machine, or drops one from an unfitted machine.
  [Fact]
  public void A_fitted_counter_drops_when_the_machine_breaks() {
    var world = new TestWorld();
    world.RegisterItem(CounterCode);
    var counter = Machine(world);
    counter.OnBlockBroken();
    Assert.Empty(world.Drops);

    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    counter.OnBlockBroken();

    Assert.False(counter.Fitted);
    Assert.Single(world.Drops);
  }

  // Fails when the hidden paths show while the counter is unfitted, or a declared path shows under a
  // fitted counter.
  [Fact]
  public void Declared_paths_are_hidden_only_while_unfitted() {
    var world = new TestWorld();
    var counter = Machine(world);

    Assert.True(counter.IsHidden("Counter"));
    Assert.True(counter.IsHidden("Counter/Lid/Hinge"));
    Assert.True(counter.IsHidden("Drive/CrankShaft/CounterCam"));

    counter.TryFit(Holding(world, CounterCode).ActiveSlot);

    Assert.False(counter.IsHidden("Counter"));
    Assert.False(counter.IsHidden("Drive/CrankShaft/CounterCam"));
  }

  // Fails when a declared path hides a sibling whose name only starts with it.
  [Fact]
  public void A_declared_path_does_not_hide_a_name_it_only_prefixes() {
    var world = new TestWorld();
    var counter = Machine(world);

    Assert.False(counter.IsHidden("CounterCollar"));
    Assert.False(counter.IsHidden("Drive/CrankShaft/CounterCollar"));
    Assert.False(counter.IsHidden("Drive/CrankShaft"));
  }

  // Fails when the fitted state or the count does not survive a save and load.
  [Fact]
  public void Fitted_state_and_strokes_persist() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    counter.CountStrokes(7);
    var tree = new TreeAttribute();
    counter.ToTreeAttributes(tree);

    var loaded = new BEBehaviorStrokeCounter(counter.Blockentity);
    loaded.FromTreeAttributes(tree, world.World);

    Assert.True(loaded.Fitted);
    Assert.Equal(7, loaded.Strokes);
  }

  // Fails when a wrench on a fitted seat leaves the counter on the machine, or does not reach the inventory.
  [Fact]
  public void A_wrench_takes_the_fitted_counter_off() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    var player = Holding(world, "game:wrench-steel");
    player
      .Player.InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });

    counter.Verb(player.Player, player.ActiveSlot)!();

    Assert.False(counter.Fitted);
    player
      .Player.InventoryManager.Received()
      .TryGiveItemstack(
        Arg.Is<ItemStack>(s => s.Collectible.Code.ToString() == CounterCode)
      );
  }

  // Fails when a tool other than a wrench takes the fitted counter off.
  [Fact]
  public void Another_tool_leaves_the_fitted_counter_on() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    var player = Holding(world, "game:hammer-iron");

    Assert.Null(counter.Verb(player.Player, player.ActiveSlot));

    Assert.True(counter.Fitted);
  }

  // Fails when the counter in hand does not fit an unfitted seat through the verb.
  [Fact]
  public void The_verb_fits_the_counter_into_an_unfitted_seat() {
    var world = new TestWorld();
    var counter = Machine(world);
    var player = Holding(world, CounterCode);

    Action? fit = counter.Verb(player.Player, player.ActiveSlot);
    Assert.NotNull(fit);
    fit!();

    Assert.True(counter.Fitted);
    Assert.True(player.ActiveSlot.Empty);
  }

  // Fails when the verb offers to fit another item onto the seat.
  [Fact]
  public void The_verb_refuses_another_item_for_the_seat() {
    var world = new TestWorld();
    var counter = Machine(world);
    var player = Holding(world, "iiex:safetyvalve");

    Assert.Null(counter.Verb(player.Player, player.ActiveSlot));

    Assert.False(counter.Fitted);
  }

  // Fails when fitting the counter does not redraw the block.
  [Fact]
  public void Fitting_redraws_the_block() {
    var world = new TestWorld();
    var counter = Machine(world);

    counter.TryFit(Holding(world, CounterCode).ActiveSlot);

    world.Accessor.Received(1).MarkBlockDirty(counter.Blockentity.Pos);
  }

  // Fails when taking the counter off does not redraw the block.
  [Fact]
  public void Taking_the_counter_off_redraws_the_block() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    world.Accessor.ClearReceivedCalls();

    counter.TryRemove(TestPlayer.Create(world).Player);

    world.Accessor.Received(1).MarkBlockDirty(counter.Blockentity.Pos);
  }

  // Fails when counting strokes redraws the block, though a count changes no mesh.
  [Fact]
  public void Counting_strokes_does_not_redraw_the_block() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    world.Accessor.ClearReceivedCalls();

    counter.CountStrokes(4);

    Assert.Equal(4, counter.Strokes);
    world.Accessor.DidNotReceive().MarkBlockDirty(Arg.Any<BlockPos>());
  }

  // Fails when a counter taken off comes back without the strokes it counted.
  [Fact]
  public void A_counter_taken_off_keeps_its_count_on_the_stack() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    counter.CountStrokes(7);
    var player = TestPlayer.Create(world);
    ItemStack? given = null;
    player
      .Player.InventoryManager.TryGiveItemstack(
        Arg.Do<ItemStack>(s => given = s)
      )
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });

    counter.TryRemove(player.Player);

    Assert.Equal(7, ItemStrokeCounter.StrokesOf(given));
    Assert.Equal(0, counter.Strokes);
  }

  // Fails when a counter fitted with a count on its stack starts the machine's count at zero.
  [Fact]
  public void A_fitted_counter_resumes_the_count_on_its_stack() {
    var world = new TestWorld();
    var counter = Machine(world);
    var player = Holding(world, CounterCode);
    ItemStrokeCounter.SetStrokes(player.ActiveSlot.Itemstack, 7);

    counter.TryFit(player.ActiveSlot);
    counter.CountStrokes(2);

    Assert.Equal(9, counter.Strokes);
  }

  // Fails when a counter dropped by a break loses the strokes it counted.
  [Fact]
  public void The_break_drop_carries_the_count() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    counter.CountStrokes(7);

    counter.OnBlockBroken();

    Assert.Equal(7, ItemStrokeCounter.StrokesOf(Assert.Single(world.Drops)));
  }

  // Fails when the tooltip omits the count of a used counter, or shows a line for a new one.
  [Fact]
  public void The_tooltip_shows_the_count_only_when_there_is_one() {
    var world = new TestWorld();
    var used = new ItemStack(world.RegisterItem(CounterCode));
    ItemStrokeCounter.SetStrokes(used, 7);
    var fresh = new ItemStack(world.RegisterItem(CounterCode));
    var shown = new StringBuilder();
    var blank = new StringBuilder();

    ItemStrokeCounter.AppendStrokes(used, shown);
    ItemStrokeCounter.AppendStrokes(fresh, blank);

    Assert.Contains("strokecounter-strokes", shown.ToString());
    Assert.DoesNotContain("strokecounter-strokes", blank.ToString());
  }

  // Fails when a hidden leaf is listed as visible, or a clean subtree is listed without its children.
  [Fact]
  public void The_visible_list_leaves_out_the_hidden_elements() {
    var world = new TestWorld();
    var counter = Machine(world);

    Assert.Equal(
      new[] { "Drive/CrankShaft/CounterCollar/*", "CounterPad/*" },
      counter.VisibleElements(Drawn())
    );

    counter.TryFit(Holding(world, CounterCode).ActiveSlot);

    Assert.Equal(
      new[] { "Counter/*", "Drive/*", "CounterPad/*" },
      counter.VisibleElements(Drawn())
    );
  }

  // Fails when a fitted tree reads back with the counter still hidden, or with the fitted state dropped.
  [Fact]
  public void A_fitted_tree_reads_back_with_the_counter_visible() {
    var world = new TestWorld();
    var counter = Machine(world);
    counter.TryFit(Holding(world, CounterCode).ActiveSlot);
    var tree = new TreeAttribute();
    counter.ToTreeAttributes(tree);

    var loaded = new BEBehaviorStrokeCounter(counter.Blockentity);
    loaded.Initialize(
      world.Api,
      new JsonObject(JToken.Parse(HiddenProperties))
    );
    loaded.FromTreeAttributes(tree, world.World);

    Assert.False(loaded.IsHidden("Counter"));
    Assert.Contains("Counter/*", loaded.VisibleElements(Drawn()));
  }
}
