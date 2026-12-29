using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.DevTools;
using ExpandedLib.Scenarios;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>The live <c>pickup</c> step: the entity it chooses, the stack it takes and what it refuses.</summary>
public class PickUpStepTests {
  private static readonly BlockPos Cell = new(100, 50, 100);

  private static EntityItem Spawned(
    long id,
    ItemStack stack,
    double x,
    bool alive = true
  ) {
    var item = new EntityItem {
      EntityId = id,
      Itemstack = stack,
      Alive = alive,
    };
    item.Pos.SetPos(x, 50.5, 100.5);
    return item;
  }

  private static void Lie(LiveFixture fixture, params EntityItem[] items) =>
    fixture
      .Test.World.GetEntitiesInsideCuboid(
        Arg.Any<BlockPos>(),
        Arg.Any<BlockPos>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(call => {
        var min = call.ArgAt<BlockPos>(0);
        var max = call.ArgAt<BlockPos>(1);
        var test = call.ArgAt<ActionConsumable<Entity>>(2);
        return items
          .Where(e =>
            e.Pos.X >= min.X
            && e.Pos.X <= max.X
            && e.Pos.Y >= min.Y
            && e.Pos.Y <= max.Y
            && e.Pos.Z >= min.Z
            && e.Pos.Z <= max.Z
            && test(e)
          )
          .Cast<Entity>()
          .ToArray();
      });

  private static LiveFixture Packed(int flint) {
    ScenarioCase scenario = LiveFixture.Case(
      "[]",
      "{ pack: { scope: \"stacks\", gathered: { \"game:flint\": "
        + flint
        + " }, ends: { stacks: {} } } }"
    );
    var fixture = new LiveFixture();
    fixture.Context.Pack = SetupPack.Start(scenario.Model, _ => null);
    return fixture;
  }

  private static EntityItem MarkedFlint(LiveFixture fixture) {
    Item flint = fixture.Test.RegisterItem("game:flint");
    var stack = new ItemStack(flint, 2);
    stack.Attributes.SetString("stockForm", "flat");
    return Spawned(7, stack, 100.5);
  }

  /// <summary>Fails when the live runner refuses <c>pickup</c> again, with or without a <c>code</c> or an
  /// <c>offHand</c>.</summary>
  [Fact]
  public void A_pickup_is_accepted_by_the_live_runner() {
    LiveFixture.Case("""[{ "pickup": { "at": [0, 1, 0] } }]""");
    LiveFixture.Case(
      """[{ "pickup": { "at": [0, 1, 0], "code": "game:flint" } }]"""
    );
    LiveFixture.Case(
      """[{ "pickup": { "at": [0, 1, 0], "offHand": { "stack": "game:tongs" } } }]"""
    );
  }

  /// <summary>Fails when the choice is not the lowest entity id (the answer is 9 without the order), or
  /// when a dead entity is a candidate (the answer is 1 without the filter).</summary>
  [Fact]
  public void The_lowest_live_entity_id_within_one_cell_is_chosen() {
    var fixture = new LiveFixture();
    Item flint = fixture.Test.RegisterItem("game:flint");
    ItemStack One() => new(flint, 1);
    Lie(
      fixture,
      Spawned(9, One(), 100.5),
      Spawned(4, One(), 101.5),
      Spawned(2, One(), 102.5),
      Spawned(1, One(), 100.5, alive: false)
    );

    List<EntityItem> near = PickUpStep.Around(fixture.Context, Cell);
    int? chosen = SetupPickUp.Pick(
      [.. near.Select(e => (e.Itemstack, e.Pos.XYZ))],
      Cell,
      null,
      "plot (0, 0, 0)",
      out string? problem
    );

    Assert.Null(problem);
    Assert.Equal(4, near[chosen!.Value].EntityId);
  }

  /// <summary>Fails when the taken stack is not a clone with its attribute tree (without the tree
  /// <c>stockForm</c> is gone), when the pack is drawn for a spawn it was never given (without the
  /// <c>SpawnsSeen</c> check the second pack falls to 0), when a given spawn is not drawn (the first pack stays
  /// at 2), or when the entity is not recorded as seen (the second set lacks 7).</summary>
  [Fact]
  public void A_taken_stack_keeps_its_attributes_and_is_drawn_only_when_given() {
    LiveFixture given = Packed(2);
    EntityItem item = MarkedFlint(given);
    given.Context.SpawnsSeen.Add(7);
    var slot = new DummySlot();

    PickUpStep.Take(given.Context, slot, item, null);

    Assert.Equal("flat", slot.Itemstack.Attributes.GetString("stockForm"));
    Assert.Equal(2, slot.Itemstack.StackSize);
    Assert.NotSame(item.Itemstack, slot.Itemstack);
    Assert.Equal(0, given.Context.Pack!.Held("game:flint"));

    LiveFixture unseen = Packed(2);
    EntityItem outside = MarkedFlint(unseen);

    PickUpStep.Take(unseen.Context, new DummySlot(), outside, null);

    Assert.Equal(2, unseen.Context.Pack!.Held("game:flint"));
    Assert.Contains(7, unseen.Context.SpawnsSeen);
  }

  /// <summary>Fails when the code filter is skipped, so a flint is taken for a stick.</summary>
  [Fact]
  public void A_pickup_whose_code_matches_nothing_names_what_lies_there() {
    var fixture = new LiveFixture();
    Item flint = fixture.Test.RegisterItem("game:flint");
    fixture.Test.RegisterItem("game:stick");
    (ItemStack, Vec3d)[] lying =
    [
      (new ItemStack(flint, 2), new Vec3d(100.5, 50.5, 100.5)),
      (new ItemStack(flint, 3), new Vec3d(101.5, 50.5, 100.5)),
    ];

    int? chosen = SetupPickUp.Pick(
      lying,
      Cell,
      "game:stick",
      "plot (0, 0, 0)",
      out string? problem
    );

    Assert.Null(chosen);
    Assert.Equal(
      "no item entity within one cell of plot (0, 0, 0) is game:stick; there: game:flint x2, game:flint x3.",
      problem
    );
  }

  /// <summary>Fails when the heat refusal is skipped in the take (the first half does not throw), when the
  /// refusal changes the slot or <c>SpawnsSeen</c>, or when tongs do not allow the take or the click does not
  /// hold the taken stack.</summary>
  [Fact]
  public void A_hot_stack_is_taken_only_with_tongs_and_is_what_the_next_click_holds() {
    var fixture = new LiveFixture();
    Item ingot = fixture.Test.RegisterItem("game:ingot");
    var hot = new ItemStack(ingot, 1);
    ingot.SetTemperature(fixture.Test.World, hot, 900f);
    var tongs = new Item {
      Code = new AssetLocation("game:tongs"),
      ItemId = 990,
      Attributes = new JsonObject(
        JToken.Parse("""{ "heatResistant": true }""")
      ),
    };
    var item = Spawned(7, hot, 100.5);
    var slot = new DummySlot();

    var refusal = Assert.Throws<StepFailure>(() =>
      PickUpStep.Take(fixture.Context, slot, item, null)
    );

    Assert.Contains("too hot to hold", refusal.Message);
    Assert.Equal(Suspect.Scenario, refusal.Suspect);
    Assert.Null(slot.Itemstack);
    Assert.DoesNotContain(7, fixture.Context.SpawnsSeen);

    ItemStack taken = PickUpStep.Take(
      fixture.Context,
      slot,
      item,
      new ItemStack(tongs)
    );

    Assert.True(ingot.GetTemperature(fixture.Test.World, taken) > 850f);
    Assert.Same(taken, InteractStep.ClickStack(null, slot));
  }

  /// <summary>Fails when the live runner accepts a <c>pickup</c> inside a <c>during</c> (the refusal in
  /// <c>SetupFileModel.ParseDuring</c> removed).</summary>
  [Fact]
  public void A_pickup_in_a_during_is_refused_when_the_live_runner_loads_the_file() {
    var e = Assert.Throws<SetupFileException>(() =>
      LiveFixture.Case(
        """[{ "wait": 1 }]""",
        """{ during: [{ at: 2, steps: [{ pickup: { at: [0, 1, 0] } }] }] }"""
      )
    );

    Assert.Contains("\"pickup\" is not a step in a \"during\"", e.Message);
    Assert.Contains("a live during gives its spawns only at settle", e.Message);
  }

  /// <summary>Fails when a slot that already held the item, or holds another, is taken for the one that
  /// gained it, or the stack is not brought to the active slot.</summary>
  [Fact]
  public void The_collected_stack_is_found_and_brought_to_the_active_slot() {
    var code = new AssetLocation("game:blank");
    var item = new Item { Code = code, MaxStackSize = 8 };
    var other = new Item {
      Code = new AssetLocation("game:other"),
      MaxStackSize = 8,
    };
    DummySlot[] slots =
    [
      new(),
      new(new ItemStack(item, 2)),
      new(new ItemStack(other, 1)),
      new(new ItemStack(item, 1)),
    ];

    ItemSlot? gained = PickUpStep.Gained(slots, [0, 2, 0, 0], code);

    Assert.Same(slots[3], gained);
    Assert.Null(PickUpStep.Gained(slots, [0, 2, 0, 1], code));
    Assert.True(PickUpStep.Bring(gained!, 0, slots[0]));
    Assert.Equal(1, slots[0].StackSize);
    Assert.Null(slots[3].Itemstack);
    Assert.False(PickUpStep.Bring(slots[0], 0, slots[0]));
    Assert.Equal(1, slots[0].StackSize);
  }

  /// <summary>Fails when the whole stack of the slot that merged the collected item is moved.</summary>
  [Fact]
  public void Only_what_a_slot_gained_is_brought_to_the_active_slot() {
    var item = new Item {
      Code = new AssetLocation("game:blank"),
      MaxStackSize = 8,
    };
    DummySlot from = new(new ItemStack(item, 5));
    DummySlot active = new();

    Assert.True(PickUpStep.Bring(from, 3, active));

    Assert.Equal(2, active.StackSize);
    Assert.Equal(3, from.StackSize);
  }

  /// <summary>Fails when a cold stack, a missing off hand or no pickup keeps the off hand, or a hot one does
  /// not.</summary>
  [Fact]
  public void The_off_hand_is_kept_only_while_the_picked_stack_is_too_hot() {
    var fixture = new LiveFixture();
    Item ingot = fixture.Test.RegisterItem("game:ingot");
    var hot = new ItemStack(ingot, 1);
    ingot.SetTemperature(fixture.Test.World, hot, 900f);
    var tongs = new ItemStack(new Item(), 1);
    IWorldAccessor world = fixture.Test.World;

    Assert.True(PickUpStep.Keeps(world, hot, tongs));
    Assert.False(PickUpStep.Keeps(world, hot, null));
    Assert.False(PickUpStep.Keeps(world, null, tongs));
    Assert.False(PickUpStep.Keeps(world, new ItemStack(ingot, 1), tongs));
  }

  /// <summary>Fails when emptying drops the tongs under a hot stack, when they stay once nothing hot is held,
  /// when a later step's stack does not return them, when they are given back twice or counted as the step's
  /// own, or when the end of a case leaves them in the slot.</summary>
  [Fact]
  public void Kept_tongs_stay_under_a_hot_stack_and_go_back_once() {
    var fixture = new LiveFixture();
    Item ingot = fixture.Test.RegisterItem("game:ingot");
    var hot = new ItemStack(ingot, 1);
    ingot.SetTemperature(fixture.Test.World, hot, 900f);
    var tool = new Item {
      Code = new AssetLocation("game:tongs"),
      ItemId = 990,
      StorageFlags = EnumItemStorageFlags.Offhand,
      Attributes = new JsonObject(
        JToken.Parse("""{ "heatResistant": true }""")
      ),
    };
    var tongs = new ItemStack(tool);
    var next = new ItemStack(tool);
    IWorldAccessor world = fixture.Test.World;
    var slot = new DummySlot(tongs);
    var kept = new KeptOffHand();
    int given = 0;
    kept.Keep(tongs, () => given++);

    kept.Put(world, slot, null, hot);

    Assert.Same(tongs, slot.Itemstack);
    Assert.Null(kept.Lent(slot));
    Assert.Equal(0, given);

    kept.Put(world, slot, null, null);

    Assert.Null(slot.Itemstack);
    Assert.Equal(1, given);

    slot.Itemstack = tongs;
    kept.Keep(tongs, () => given++);
    kept.Put(world, slot, next, hot);

    Assert.Same(next, slot.Itemstack);
    Assert.Same(next, kept.Lent(slot));
    Assert.Equal(2, given);

    slot.Itemstack = tongs;
    kept.Keep(tongs, () => given++);
    kept.Return(slot);
    kept.Return(slot);

    Assert.Null(slot.Itemstack);
    Assert.Equal(3, given);
  }

  /// <summary>Fails when a spawn is not noted as it happens (the pack stays at 2), when a later poll gives it
  /// again or the box loses its near side (the pack reads 6).</summary>
  [Fact]
  public void An_item_collected_before_the_next_tick_is_given_as_it_spawns() {
    LiveFixture fixture = Packed(2);
    Item flint = fixture.Test.RegisterItem("game:flint");
    fixture.Context.Carried = () => [new DummySlot()];
    fixture.Context.Placed.Add(new BlockPos(0, 0, 0));
    EntityItem item = Spawned(7, new ItemStack(flint, 2), 100.5);
    EntityItem outside = Spawned(8, new ItemStack(flint, 2), 98.5);

    PackLedger.Spawned(fixture.Context, item);
    PackLedger.Spawned(fixture.Context, outside);

    Assert.Equal(4, fixture.Context.Pack!.Held("game:flint"));
    Lie(fixture, item);
    PackLedger.GiveSpawns(fixture.Context);

    Assert.Equal(4, fixture.Context.Pack!.Held("game:flint"));
    Assert.Same(item, Assert.Single(fixture.Context.Drops).Item);
  }

  // A fixture whose joined player carries the given slots and has seen the item lie, then collect.
  private static EntityItem Seen(
    LiveFixture fixture,
    ItemStack stack,
    DummySlot[] slots
  ) {
    EntityItem item = Spawned(7, stack, 100.5);
    fixture.Context.Carried = () => slots;
    fixture.Context.Placed.Add(new BlockPos(0, 0, 0));
    Lie(fixture, item);
    PackLedger.GiveSpawns(fixture.Context);
    return item;
  }

  private static void Collect(
    LiveFixture fixture,
    EntityItem item,
    ItemSlot into
  ) {
    ItemStack stack = item.Itemstack.Clone();
    if (into.Itemstack == null)
      into.Itemstack = stack;
    else
      into.Itemstack.StackSize += stack.StackSize;
    item.Itemstack.StackSize = 0;
    item.Alive = false;
    Lie(fixture);
  }

  /// <summary>Fails when a spawn is not noted for a joined player, with or without a pack, or is noted with no
  /// joined player.</summary>
  [Fact]
  public void A_spawn_beside_the_case_is_noted_only_while_a_joined_player_could_collect_it() {
    var fixture = new LiveFixture();
    Item flint = fixture.Test.RegisterItem("game:flint");
    DummySlot[] slots = [new(), new(new ItemStack(flint, 3))];

    Seen(fixture, new ItemStack(flint, 2), slots);

    PickUpStep.Drop drop = Assert.Single(fixture.Context.Drops);
    Assert.Equal(2, drop.Stack.StackSize);
    Assert.Equal([0, 3], drop.Before);

    LiveFixture alone = Packed(1);
    alone.Context.Placed.Add(new BlockPos(0, 0, 0));
    Lie(alone, MarkedFlint(alone));

    PackLedger.GiveSpawns(alone.Context);

    Assert.Empty(alone.Context.Drops);
    Assert.Equal(3, alone.Context.Pack!.Held("game:flint"));
  }

  /// <summary>Fails when a collected drop is not found, or is found while its entity still lies there, for
  /// another code, or in a slot that did not gain its count (the count check removed).</summary>
  [Fact]
  public void A_drop_is_collected_only_when_a_slot_gained_its_count() {
    var fixture = new LiveFixture();
    Item flint = fixture.Test.RegisterItem("game:flint");
    fixture.Test.RegisterItem("game:stick");
    DummySlot[] slots = [new(), new()];
    EntityItem item = Seen(fixture, new ItemStack(flint, 2), slots);
    (PickUpStep.Drop, ItemSlot)? Gone(string code) =>
      PickUpStep.Gone(fixture.Context, Cell, code, slots);

    slots[1].Itemstack = new ItemStack(flint, 2);
    Assert.Null(Gone("game:flint"));
    Lie(fixture);
    Assert.Null(Gone("game:flint"));
    slots[1].Itemstack = null;

    Collect(fixture, item, slots[1]);

    Assert.Same(slots[1], Gone("game:flint")!.Value.Item2);
    Assert.Null(Gone("game:stick"));
    slots[1].Itemstack!.StackSize = 1;
    Assert.Null(Gone("game:flint"));
    slots[1].Itemstack!.StackSize = 2;
    Lie(fixture, Spawned(8, new ItemStack(flint, 1), 100.5));
    Assert.Null(Gone("game:flint"));
  }

  /// <summary>Fails when the collected count is not brought to the active slot, the pack that was given it is not
  /// drawn, or the drop stays to answer a second step.</summary>
  [Fact]
  public void A_collected_drop_is_brought_to_the_active_slot_and_drawn() {
    LiveFixture fixture = Packed(1);
    Item flint = fixture.Test.RegisterItem("game:flint");
    DummySlot[] slots = [new(), new(new ItemStack(flint, 1))];
    EntityItem item = Seen(fixture, new ItemStack(flint, 2), slots);
    Collect(fixture, item, slots[1]);
    Assert.Equal(3, fixture.Context.Pack!.Held("game:flint"));
    var gone = PickUpStep.Gone(fixture.Context, Cell, null, slots)!.Value;

    bool moved = PickUpStep.Accept(
      fixture.Context,
      gone,
      slots,
      slots[0],
      null
    );

    Assert.True(moved);
    Assert.Equal(2, slots[0].StackSize);
    Assert.Equal(1, slots[1].StackSize);
    Assert.Equal(1, fixture.Context.Pack!.Held("game:flint"));
    Assert.Empty(fixture.Context.Drops);
  }

  /// <summary>Fails when a collected drop already in the active slot is refused as a full hand, when one
  /// elsewhere is moved onto a full hand, or when a stack too hot for the step's off hand is
  /// accepted.</summary>
  [Fact]
  public void A_collected_drop_is_refused_on_a_full_hand_or_too_hot() {
    var fixture = new LiveFixture();
    Item ingot = fixture.Test.RegisterItem("game:ingot");
    Item flint = fixture.Test.RegisterItem("game:flint");
    DummySlot[] slots = [new(), new()];
    EntityItem item = Seen(fixture, new ItemStack(ingot, 1), slots);
    Collect(fixture, item, slots[1]);
    var gone = PickUpStep.Gone(fixture.Context, Cell, null, slots)!.Value;
    slots[0].Itemstack = new ItemStack(flint, 1);

    var full = Assert.Throws<StepFailure>(() =>
      PickUpStep.Accept(fixture.Context, gone, slots, slots[0], null)
    );
    ingot.SetTemperature(fixture.Test.World, slots[1].Itemstack, 900f);
    var hot = Assert.Throws<StepFailure>(() =>
      PickUpStep.Accept(fixture.Context, gone, slots, slots[1], null)
    );

    Assert.Contains("takes into an empty hand", full.Message);
    Assert.Contains("too hot to hold", hot.Message);
    Assert.Single(fixture.Context.Drops);
    ingot.SetTemperature(fixture.Test.World, slots[1].Itemstack, 20f);
    Assert.False(
      PickUpStep.Accept(fixture.Context, gone, slots, slots[1], null)
    );
  }

  /// <summary>Fails when a drop a <c>pickup</c> took from the ground stays noted.</summary>
  [Fact]
  public void A_drop_taken_from_the_ground_is_no_longer_noted() {
    var fixture = new LiveFixture();
    Item flint = fixture.Test.RegisterItem("game:flint");
    EntityItem item = Seen(fixture, new ItemStack(flint, 2), [new()]);

    PickUpStep.Take(fixture.Context, new DummySlot(), item, null);

    Assert.Empty(fixture.Context.Drops);
  }
}
