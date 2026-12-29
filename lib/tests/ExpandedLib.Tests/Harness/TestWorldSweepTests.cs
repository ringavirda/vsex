using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="TestWorld.Sweep"/>: what a test class did to a world is gone when the next one takes it, or the
/// sweep refuses the world.</summary>
[Collection("ItemViews")]
public class TestWorldSweepTests {
  private static readonly BlockPos Here = new(3, 0, 3);

  private static TestWorld Marked(Action<TestWorld>? before = null) {
    var world = new TestWorld();
    before?.Invoke(world);
    world.MarkSwept();
    return world;
  }

  [Fact]
  public void An_unmarked_world_is_not_swept() {
    using var world = new TestWorld();

    Assert.Throws<InvalidOperationException>(() => world.Sweep());
  }

  // Fails when Networks.Forget is not called: the node of the first class still joins what the second places.
  [Fact]
  public void A_node_placed_before_a_sweep_is_in_no_network_after_it() {
    using TestWorld world = Marked(w =>
      w.RegisterNetwork("test", sys => new StubNetwork(sys))
    );
    world.PlaceNode(Here, "test", "ns");
    Assert.NotNull(world.NetworkAt(Here));

    Assert.Null(world.Sweep());

    Assert.Null(world.NetworkAt(Here));
    BlockPos next = Here.SouthCopy();
    world.PlaceNode(next, "test", "ns");
    Assert.Single(world.NetworkAt(next)!.Nodes);
  }

  private sealed class Water : Block {
    public override bool ForFluidsLayer => true;
  }

  // Fails when one of the stores is not cleared.
  [Fact]
  public void Blocks_fluids_entities_and_unloaded_chunks_go() {
    using TestWorld world = Marked();
    var water = TestBlocks.Configure(new Water(), "test:water", 71);
    var far = new BlockPos(100, 0, 100);
    world.Place(Here, water);
    world.Place(
      far,
      TestBlocks.Configure(new Block(), "test:solid", 72),
      new TestMemberBlockEntity()
    );
    world.UnloadChunkAt(far, unloadEntities: true);
    BlockPos near = Here.EastCopy();
    world.Place(
      near,
      TestBlocks.Configure(new Block(), "test:near", 73),
      new TestMemberBlockEntity()
    );

    Assert.Null(world.Sweep());

    Assert.Same(world.Air, world.GetBlock(Here));
    Assert.True(world.IsChunkLoaded(far));
    Assert.Same(world.Air, world.GetBlock(far));
    Assert.Null(world.GetBlockEntity(far));
    world.LoadChunkAt(far);
    Assert.Null(world.GetBlockEntity(far));
    Assert.Null(world.GetBlockEntity(near));
    Assert.Null(world.Accessor.GetBlock(new AssetLocation("test:solid")));
    Assert.DoesNotContain(world.World.Blocks, b => b?.Id == 72);
  }

  public static TheoryData<string> Changes() => [.. Changed.Keys];

  private static readonly Dictionary<string, Action<Block>> Changed = new() {
    ["Attributes"] = b => b.Attributes = new JsonObject(new JObject()),
    ["CombustibleProps"] = b => b.CombustibleProps = new(),
    ["Textures"] = b => b.Textures = new Dictionary<string, CompositeTexture>(),
    ["Shape"] = b => b.Shape = new CompositeShape(),
    ["Sounds"] = b => b.Sounds = new BlockSounds(),
    ["Durability"] = b => b.Durability = 7,
    ["StorageFlags"] = b => b.StorageFlags = EnumItemStorageFlags.Offhand,
    ["Tool"] = b => b.Tool = EnumTool.Hammer,
    ["MaxStackSize"] = b => b.MaxStackSize = 3,
    ["Id"] = b => b.BlockId = 9999,
    ["Variant"] = b =>
      b.Variant = new RelaxedReadOnlyDictionary<string, string>(
        new Dictionary<string, string>()
      ),
    ["CollectibleBehaviors"] = b =>
      b.CollectibleBehaviors = new CollectibleBehavior[1],
    ["BlockBehaviors"] = b => b.BlockBehaviors = new BlockBehavior[1],
    ["BlockEntityBehaviors"] = b =>
      b.BlockEntityBehaviors = new BlockEntityBehaviorType[1],
    ["EntityClass"] = b => b.EntityClass = "test",
    ["Drops"] = b => b.Drops = new BlockDropItemStack[1],
    ["SelectionBoxes"] = b => b.SelectionBoxes = [new Cuboidf()],
    ["CollisionBoxes"] = b => b.CollisionBoxes = [new Cuboidf()],
    ["CreativeInventoryStacks"] = b =>
      b.CreativeInventoryStacks = new CreativeTabAndStackList[1],
    ["CreativeInventoryTabs"] = b => b.CreativeInventoryTabs = ["test"],
  };

  // Fails when the comparison of the marked collectibles, or the field of the row, is left out.
  [Theory]
  [MemberData(nameof(Changes))]
  public void A_changed_field_of_a_collectible_refuses_the_sweep(string field) {
    var block = TestBlocks.Configure(new Block(), "test:watched", 70);
    using TestWorld world = Marked(w => w.Register(block));
    world.Place(Here, TestBlocks.Configure(new Block(), "test:left", 71));

    Changed[field](block);

    Assert.Equal($"test:watched {field}", world.Sweep());
    Assert.Equal("test:left", world.GetBlock(Here).Code.ToString());
  }

  // Fails when only the blocks are watched, or the code is not.
  [Fact]
  public void A_recoded_item_refuses_the_sweep() {
    Item item = null!;
    using TestWorld world = Marked(w => item = w.RegisterItem("test:item"));

    item.Code = new AssetLocation("test:other");

    Assert.Equal("test:other Code", world.Sweep());
  }

  // Fails when the attribute tree is compared by its reference alone.
  [Fact]
  public void A_write_into_the_attributes_refuses_the_sweep() {
    var block = TestBlocks.Configure(new Block(), "test:watched", 70);
    block.Attributes = new JsonObject(JObject.Parse("""{ "a": { "b": 1 } }"""));
    using TestWorld world = Marked(w => w.Register(block));

    block.Attributes.Token["a"]!["b"] = 2;

    Assert.Equal("test:watched Attributes", world.Sweep());
  }

  private class Tiered : Block {
    private int _tier;
    private int[]? _boxes;

    public (int Tier, int[]? Boxes) Own {
      get => (_tier, _boxes);
      set => (_tier, _boxes) = value;
    }
  }

  private sealed class TieredChild : Tiered;

  // Fails when a block class's own fields are not put back, or only those the last class of the chain declares.
  [Fact]
  public void The_fields_a_block_class_adds_are_those_of_the_mark() {
    var block = TestBlocks.Configure(new TieredChild(), "test:tiered", 70);
    int[] boxes = [1];
    block.Own = (2, boxes);
    using TestWorld world = Marked(w => w.Register(block));
    block.Own = (3, null);

    Assert.Null(world.Sweep());

    Assert.Equal((2, boxes), block.Own);
  }

  // Fails when a field Block declares and no refusal watches is left as the first class wrote it.
  [Fact]
  public void A_field_of_the_base_block_is_that_of_the_mark() {
    var block = TestBlocks.Configure(new Block(), "test:base", 70);
    using TestWorld world = Marked(w => w.Register(block));
    block.PlacedPriorityInteract = true;

    Assert.Null(world.Sweep());

    Assert.False(block.PlacedPriorityInteract);
  }

  private sealed class Remembering : BlockBehavior {
    public object? Seen;

    public Remembering(Block block)
      : base(block) { }
  }

  private sealed class Counting : CollectibleBehavior {
    public int Count;

    public Counting(CollectibleObject held)
      : base(held) { }
  }

  // Fails when the behaviours of a block, or those of an item, are not marked.
  [Fact]
  public void The_fields_of_the_behaviours_are_those_of_the_mark() {
    var block = TestBlocks.Configure(new Block(), "test:behaved", 70);
    var remembering = new Remembering(block);
    block.BlockBehaviors = [remembering];
    block.CollectibleBehaviors = [];
    Counting counting = null!;
    using TestWorld world = Marked(w => {
      w.Register(block);
      Item item = w.RegisterItem("test:behaved");
      counting = new Counting(item);
      item.CollectibleBehaviors = [counting];
    });
    remembering.Seen = world;
    counting.Count = 3;

    Assert.Null(world.Sweep());

    Assert.Null(remembering.Seen);
    Assert.Equal(0, counting.Count);
  }

  private sealed class Caching : Block {
    public readonly Dictionary<string, int> Boxes = new() { ["kept"] = 1 };
    public readonly HashSet<int> Cells = [1];
    public readonly int[] Sides = [1, 2];
    public readonly Queue<int> Waiting = new([1]);
    public readonly List<int> Behind = [1];
    public readonly ReadOnlyCollection<int> View;

    public Caching() => View = Behind.AsReadOnly();
  }

  // Fails when a collection is put back by its reference alone, or a kind of them is not refilled.
  [Fact]
  public void Collections_filled_in_place_are_those_of_the_mark() {
    var block = TestBlocks.Configure(new Caching(), "test:caching", 70);
    using TestWorld world = Marked(w => w.Register(block));
    block.Boxes["late"] = 2;
    block.Boxes["kept"] = 9;
    block.Cells.Add(2);
    block.Sides[1] = 9;

    Assert.Null(world.Sweep());

    Assert.Equal(new Dictionary<string, int> { ["kept"] = 1 }, block.Boxes);
    Assert.Equal([1], block.Cells);
    Assert.Equal([1, 2], block.Sides);
  }

  // Fails when a collection that cannot be refilled changes and the world is still taken as swept.
  [Theory]
  [InlineData("Waiting")]
  [InlineData("View")]
  public void A_fixed_collection_changed_in_place_refuses_the_sweep(
    string field
  ) {
    var block = TestBlocks.Configure(new Caching(), "test:caching", 70);
    using TestWorld world = Marked(w => w.Register(block));
    if (field == "Waiting")
      block.Waiting.Enqueue(2);
    else
      block.Behind.Add(2);

    Assert.Equal($"test:caching {field}", world.Sweep());
  }

  // Fails when the stores of registered things are not put back, the ones added or the one removed.
  [Fact]
  public void Registered_things_are_those_of_the_mark() {
    using TestWorld world = Marked(w => {
      w.RegisterItem("test:before");
      w.Api.ObjectCache["before"] = 1;
    });
    int tools = world.World.Items.Count;
    world.Register(TestBlocks.Configure(new Block(), "test:late", 70));
    world.RegisterItem("test:late");
    world.Api.ObjectCache["late"] = 1;
    world.Api.ObjectCache.Remove("before");
    world.ClientApi.ObjectCache["late"] = 1;
    world.Mods.Add("late", "1.0.0").Register(new LateSystem());
    world.Mods.Add("em", "1.0.0").Without("gone");
    BlockStructureFiller filler = world.Filler;
    int id = world.RegisterItem("test:last").Id;

    Assert.Null(world.Sweep());

    Assert.NotNull(world.GetItem(new AssetLocation("test:before")));
    Assert.Null(world.GetItem(new AssetLocation("test:late")));
    Assert.Null(world.Accessor.GetBlock(new AssetLocation("test:late")));
    Assert.Equal(tools, world.World.Items.Count);
    Assert.Null(world.GetItem(id));
    Assert.Equal(1, world.Api.ObjectCache["before"]);
    Assert.DoesNotContain("late", world.Api.ObjectCache.Keys);
    Assert.DoesNotContain("late", world.ClientApi.ObjectCache.Keys);
    Assert.Null(world.Mods.GetMod("late"));
    Assert.Null(world.Mods.GetModSystem<LateSystem>());
    Assert.False(world.Mods.IsModEnabled("em"));
    Assert.True(world.Mods.IsModEnabled("gone"));
    Assert.Equal(id - 1, world.RegisterItem("test:late").Id);
    Assert.NotSame(filler, world.Filler);
  }

  private sealed class LateSystem : ModSystem;

  // Fails when a factory of the first class still builds its entity or behaviour in the second.
  [Fact]
  public void Factories_are_those_of_the_mark() {
    using TestWorld world = Marked(w => w.RegisterVanillaClasses());
    var block = new Block { EntityClass = "late" };
    world.RegisterBlockEntityFactory("late", () => new TestMemberBlockEntity());
    world.RegisterBlockEntityBehaviorFactory(
      "late",
      be => new BEBehaviorNetworkMember(be)
    );
    Assert.NotNull(world.NewBlockEntityFor(block));
    Assert.NotNull(world.Api.ClassRegistry.GetBlockEntityBehaviorClass("late"));

    Assert.Null(world.Sweep());

    Assert.Null(world.NewBlockEntityFor(block));
    Assert.Null(world.Api.ClassRegistry.GetBlockEntityBehaviorClass("late"));
  }

  // Fails when a recipe, a recipe match handler or a land claim of the first class stays.
  [Fact]
  public void Recipes_their_handlers_and_claims_are_those_of_the_mark() {
    int asked = 0;
    using TestWorld world = Marked();
    world.World.GridRecipes.Add(new GridRecipe());
    world.World.FastSearchRecipesByIngredient[
      Substitute.For<IRecipeIngredientBase>()
    ] = [];
    world.Api.WorldManager.LandClaims.Add(new LandClaim());
    world.Api.Event.MatchesGridRecipe += (_, _, _, _) => asked++ >= 0;
    world.Api.Event.TriggerMatchesRecipe(null!, new GridRecipe(), [], 3);
    Assert.Equal(1, asked);

    Assert.Null(world.Sweep());

    Assert.Empty(world.World.GridRecipes);
    Assert.Empty(world.World.FastSearchRecipesByIngredient);
    Assert.Empty(world.Api.WorldManager.LandClaims);
    world.Api.Event.TriggerMatchesRecipe(null!, new GridRecipe(), [], 3);
    Assert.Equal(1, asked);
  }

  // Fails when Mark(_tickListeners) or Mark(_callbacks) is left out: the first class still ticks in the second.
  [Fact]
  public void A_listener_of_the_first_class_does_not_tick_in_the_second() {
    int before = 0;
    int first = 0;
    using TestWorld world = Marked(w =>
      w.World.RegisterGameTickListener(_ => before++, 1000)
    );
    long id = world.World.RegisterGameTickListener(_ => first++, 1000);
    world.World.RegisterCallback(_ => first++, 1500);
    world.FireBlockEntityTicks();
    Assert.Equal((1, 1), (before, first));

    Assert.Null(world.Sweep());
    world.FireBlockEntityTicks(times: 3);

    Assert.Equal((4, 1), (before, first));
    Assert.Equal(id, world.World.RegisterGameTickListener(_ => { }, 1000));
  }

  // Fails when the time a listener has waited at the sweep is kept: it fires early in the second class.
  [Fact]
  public void A_listener_of_the_mark_waits_its_whole_interval() {
    int ticks = 0;
    using TestWorld world = Marked(w =>
      w.World.RegisterGameTickListener(_ => ticks++, 1000)
    );
    world.AdvanceBlockEntityTime(600);

    Assert.Null(world.Sweep());

    world.AdvanceBlockEntityTime(600);
    Assert.Equal(0, ticks);
    world.AdvanceBlockEntityTime(400);
    Assert.Equal(1, ticks);
  }

  // Fails when the sweep leaves the harness inside a second or between two network fires.
  [Fact]
  public void The_next_class_starts_on_a_whole_second() {
    const int half = BlockNetworkModSystem.ListenerIntervalMs / 2 + 1;
    int fires = 0;
    using TestWorld world = Marked();
    world.RunSlice(half, new HashSet<long>(), () => fires++, null);

    Assert.Null(world.Sweep());

    Assert.Equal(0, world.MsIntoSecond);
    world.RunSlice(half, new HashSet<long>(), () => fires++, null);
    Assert.Equal(0, fires);
  }

  // Fails when a listener taken away is not put back.
  [Fact]
  public void A_listener_the_first_class_removed_ticks_again() {
    int ticks = 0;
    long id = 0;
    using TestWorld world = Marked(w =>
      id = w.World.RegisterGameTickListener(_ => ticks++, 1000)
    );
    world.World.UnregisterGameTickListener(id);

    Assert.Null(world.Sweep());
    world.FireBlockEntityTicks();

    Assert.Equal(1, ticks);
  }

  // Fails when a substitute's returns, actions or event handlers are not put back, or the made-up claims are not
  // marked with the substitute that made them up.
  [Fact]
  public void Stubs_are_those_of_the_mark() {
    int raised = 0;
    int called = 0;
    using TestWorld world = Marked();
    IModLoader madeUp = world.ClientApi.ModLoader;
    IPlayer player = world.Player().Player;
    bool Claimed() =>
      world.World.Claims.TryAccess(
        player,
        Here,
        EnumBlockAccessFlags.BuildOrBreak
      );
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(false);
    world.World.SeaLevel.Returns(777);
    world.World.When(w => w.HighlightBlocks(null, 5, null)).Do(_ => called++);
    world.Api.Event.PlayerJoin += _ => raised++;
    world.Api.Event.PlayerJoin += Raise.Event<PlayerDelegate>(
      player as IServerPlayer
    );
    world.World.HighlightBlocks(null, 5, null);
    Assert.Equal((1, 1, false), (raised, called, Claimed()));

    Assert.Null(world.Sweep());

    player = world.Player().Player;
    world.Api.Event.PlayerJoin += Raise.Event<PlayerDelegate>(
      player as IServerPlayer
    );
    world.World.HighlightBlocks(null, 5, null);
    Assert.Equal((1, 1, true), (raised, called, Claimed()));
    Assert.NotEqual(777, world.World.SeaLevel);
    Assert.NotSame(madeUp, world.ClientApi.ModLoader);
  }

  // Fails when the players of the mark are cleared with the later ones, or a later player stays.
  [Fact]
  public void Players_are_those_of_the_mark() {
    IPlayer early = null!;
    using TestWorld world = Marked(w => early = w.Player("early").Player);
    world.Player("late");
    world.Player("early", "Another");

    Assert.Null(world.Sweep());

    Assert.Null(world.World.PlayerByUid("late"));
    Assert.Same(early, world.World.PlayerByUid("early"));
    Assert.Equal("Tester", early.PlayerName);
    world.ForgetCalls();
    Assert.Empty(early.ReceivedCalls());
  }

  // Fails when a channel of the mark keeps what the first class sent or handles it with the first class's handler.
  [Fact]
  public void A_channel_of_the_mark_forgets_the_first_class() {
    var got = new List<string>();
    using TestWorld world = Marked(w => {
      w.Channels("test").Server.RegisterMessageType<string>();
      w.Channels("test")
        .Server.SetMessageHandler<string>((_, m) => got.Add($"before {m}"));
      w.Channels("test").Client.SendPacket("kept");
      w.Channels("test").Server.BroadcastPacket("kept");
    });
    TestChannels channels = world.Channels("test");
    channels.Server.SetMessageHandler<string>((_, m) => got.Add($"first {m}"));
    channels.Client.SetMessageHandler<string>(m => got.Add($"client {m}"));
    channels.Client.SendPacket("one");
    channels.Server.BroadcastPacket("two");
    channels.Server.RegisterMessageType<int>();
    TestChannels late = world.Channels("late");

    Assert.Null(world.Sweep());

    Assert.NotSame(late, world.Channels("late"));
    Assert.Same(channels, world.Channels("test"));
    Assert.Equal(["kept"], channels.SentToServer);
    Assert.Equal(["kept"], channels.SentToClients);
    channels.Client.SendPacket("three");
    channels.Server.BroadcastPacket("four");
    Assert.Equal(
      ["before kept", "first one", "client two", "before three"],
      got
    );
    Assert.Equal("test", channels.Sender.PlayerUID);
    Assert.Throws<InvalidOperationException>(() =>
      channels.Client.SendPacket(5)
    );
  }

  // Fails when a client store is not cleared: a renderer or a tick of the first class runs in the second.
  [Fact]
  public void The_client_side_is_empty() {
    IModLoader unstarted = null!;
    using TestWorld world = Marked(w => unstarted = w.ClientApi.ModLoader);
    var entity = new ClientHeavy();
    world.Place(
      Here,
      TestBlocks.Configure(new Block(), "test:drawn", 70),
      entity
    );
    world.Initialize(entity);
    ClientTwin twin = ClientTwin.Stand(world, entity)[0];
    DrawTesselator drawn = world.DrawTesselator;
    twin.Twin.MarkDirty(true);
    entity.MarkDirty();
    Assert.Equal(
      (1, 1, 1),
      (
        world.ClientRendererCount,
        world.ClientTickCount,
        world.QueuedMainThreadTasks
      )
    );
    Assert.NotNull(world.StandingTwin(Here));

    Assert.Null(world.Sweep());

    Assert.Equal(
      (0, 0, 0),
      (
        world.ClientRendererCount,
        world.ClientTickCount,
        world.QueuedMainThreadTasks
      )
    );
    Assert.Null(world.StandingTwin(Here));
    Assert.False(world.TakeServerDirty(Here));
    Assert.False(world.ClientMarkedDirty(Here));
    Assert.False(world.TakeRedrawMark(Here));
    Assert.NotSame(drawn, world.DrawTesselator);
    Assert.Same(unstarted, world.ClientApi.ModLoader);
    world.Place(Here, entity.Block, entity);
    ClientTwin.Stand(world, entity);
    Assert.NotSame(unstarted, world.ClientApi.ModLoader);
  }

  private sealed class ClientHeavy : BlockEntity {
    public override void Initialize(ICoreAPI api) {
      base.Initialize(api);
      if (api is not ICoreClientAPI capi)
        return;
      capi.Event.RegisterRenderer(
        Substitute.For<IRenderer>(),
        EnumRenderStage.Opaque,
        "test"
      );
      RegisterGameTickListener(_ => { }, 50);
      capi.Event.EnqueueMainThreadTask(() => { }, "test");
    }
  }

  // Fails when the World Config, its nested trees or the config files keep a write of the first class.
  [Fact]
  public void The_config_is_that_of_the_mark() {
    using TestWorld world = Marked(w => {
      w.Config.Tree.SetInt("kept", 1);
      w.Config.Tree.GetOrAddTreeAttribute("nested").SetInt("kept", 1);
      w.ConfigFiles.Write("kept.json", 1);
    });
    for (int sweeps = 0; sweeps < 2; sweeps++) {
      world.Config.Tree.SetInt("kept", 2);
      world.Config.Tree.SetInt("late", 2);
      world.Config.Tree.GetTreeAttribute("nested").SetInt("kept", 2);
      world.ConfigFiles.Write("kept.json", 2);
      world.ConfigFiles.Write("late.json", 2);

      Assert.Null(world.Sweep());

      Assert.Equal(1, world.Config.Tree.GetInt("kept"));
      Assert.False(world.Config.Tree.HasAttribute("late"));
      Assert.Equal(
        1,
        world.Config.Tree.GetTreeAttribute("nested").GetInt("kept")
      );
      Assert.Equal(["kept.json"], world.ConfigFiles.Files);
      Assert.Equal(1, world.ConfigFiles.Read<int>("kept.json"));
    }
  }

  // Fails when the clock, the calendar, the random sequence, the drops, the log or a switch is not put back.
  [Fact]
  public void The_clock_the_drops_the_log_and_the_switches_are_those_of_the_mark() {
    using TestWorld world = Marked(w => w.Log.Notification("before"));
    long elapsed = world.World.ElapsedMilliseconds;
    double hours = world.Calendar.TotalHours;
    int random = world.World.Rand.Next();
    world.AdvanceDays(3);
    world.FireBlockEntityTicks(times: 2);
    world.Drops.Add(new ItemStack(world.Air));
    world.Spawns.Add((new ItemStack(world.Air), new Vec3d()));
    world.Log.Notification("late");
    world.BreakRunsBlockHooks = false;
    world.RunsRemovalHooks = false;
    world.SpawnInitializesBeforeRegistering = true;
    world.ClientTesselates = true;
    world.FinishStructure = _ => { };
    world.Networks.FastForward.Replays = false;
    world.Networks.FastForward.BudgetMs = 5;
    world.Networks.FastForward.MaxStepsPerCall = 5;
    world.BreakSites = 4;

    Assert.Null(world.Sweep());

    Assert.Equal(elapsed, world.World.ElapsedMilliseconds);
    Assert.Equal(hours, world.Calendar.TotalHours);
    Assert.Equal(random, world.World.Rand.Next());
    Assert.Empty(world.Drops);
    Assert.Empty(world.Spawns);
    Assert.Equal("before", Assert.Single(world.Log.Entries).Message);
    Assert.True(world.BreakRunsBlockHooks);
    Assert.True(world.RunsRemovalHooks);
    Assert.False(world.SpawnInitializesBeforeRegistering);
    Assert.False(world.ClientTesselates);
    Assert.Null(world.FinishStructure);
    Assert.True(world.Networks.FastForward.Replays);
    Assert.Equal(0, world.Networks.FastForward.BudgetMs);
    Assert.Equal(int.MaxValue, world.Networks.FastForward.MaxStepsPerCall);
    Assert.Equal(0, world.BreakSites);
  }

  // Fails when Sweep does not empty the static registries placed blocks fill: the cell sheds snow in the next class.
  [Fact]
  public void A_cell_marked_against_snow_is_not_after_a_sweep() {
    using TestWorld world = Marked();
    NoSnowCells.Mark(Here, [Here.UpCopy()]);
    Assert.True(NoSnowCells.IsMarked(Here.UpCopy()));

    Assert.Null(world.Sweep());

    Assert.False(NoSnowCells.IsMarked(Here.UpCopy()));
  }

  public static TheoryData<string> Causes() => [.. Beyond.Keys];

  private static readonly Dictionary<string, Action<TestWorld>> Beyond = new() {
    ["class test.block"] = w => w.RegisterClass("test.block", typeof(Block)),
    ["client assets of test"] = w => w.ClientAssets("test", RepoPaths.Root),
    ["asset load"] = w => w.LoadAssets([]),
    ["vanilla load"] = w => w.LoadVanilla(["axle"], []),
    ["tag registries"] = w => w.DefineItems([]),
    ["network types"] = w =>
      w.RegisterNetwork("late", sys => new StubNetwork(sys)),
  };

  // Fails when the change of the row does not refuse the sweep, or a later mark does not start anew.
  [Theory]
  [MemberData(nameof(Causes))]
  public void A_change_a_sweep_cannot_undo_refuses_it(string cause) {
    using TestWorld world = Marked(w => w.RegisterVanillaClasses());

    Beyond[cause](world);

    Assert.Equal(cause, world.Sweep());
    world.MarkSwept();
    Assert.Null(world.Sweep());
  }

  // Fails when LoadRecipes does not refuse the sweep: it writes to the recipe caches of the process.
  [Fact]
  public void Loaded_recipes_refuse_the_sweep() {
    using TestWorld world = Marked(w => w.LoadAssets([]));

    world.LoadRecipes();

    Assert.Equal("recipes", world.Sweep());
  }

  // Fails when placing air changes what the mark watches, so every class that does it costs a load.
  [Fact]
  public void Placing_air_leaves_the_world_sweepable() {
    using TestWorld world = Marked();

    world.Place(Here, world.Air);

    Assert.Null(world.Sweep());
  }
}
