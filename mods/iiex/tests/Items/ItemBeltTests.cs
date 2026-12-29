using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the belt item: holding a first end, stringing between two fitted pulleys, and every refusal.</summary>
public class ItemBeltTests {
  private const string FillerClass = "exlib.BlockEntityStructureFiller";

  private sealed class DrivenShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float DriveTorque(float speed) => 1000f;
  }

  // A drive well under the belt's grip, so a belt it turns holds.
  private sealed class SoftShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float DriveTorque(float speed) => 100f;
  }

  // A machine that loads 600 N*m running.
  private sealed class LoadShaft : BlockEntityCastIronShaft, IMpEnergyConsumer {
    public float LoadTorque(float speed) => 600f;
  }

  // A breast wheel's run with the normal flywheel: full drive at rest, none at the bare wheel's idle, 4.1 rad/s.
  private sealed class WheelShaft
    : BlockEntityCastIronShaft,
      IMpEnergyProducer,
      IMpEnergyStorage {
    private const float StallNm = 20000f;
    private const float IdleRadS = 4.1f;

    float IMpEnergyStorage.Inertia => 10300f;

    public float DriveTorque(float speed) =>
      MathF.Max(0f, StallNm * (1f - speed / IdleRadS));

    public float DriveSlope(float speed) =>
      speed < IdleRadS ? -StallNm / IdleRadS : 0f;
  }

  internal sealed class Cell(
    BlockEntityCastIronShaft be,
    BEBehaviorPulley pulley,
    BEBehaviorMpBelt belt
  ) {
    public BlockEntityCastIronShaft Be { get; } = be;
    public BEBehaviorPulley Pulley { get; } = pulley;
    public BEBehaviorMpBelt Belt { get; } = belt;
  }

  internal sealed class Rig {
    public TestWorld World { get; } = new();
    public TestPlayer Player { get; }
    public ItemBelt Item { get; } =
      new() { Code = new AssetLocation("iiex:belt"), ItemId = 950 };

    public Rig() {
      World.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
      var filler = TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        70
      );
      filler.EntityClass = FillerClass;
      World.Register(filler);
      World.RegisterBlockEntityFactory(
        FillerClass,
        () => new BlockEntityStructureFiller()
      );
      int id = 100;
      foreach (string orientation in new[] { "ns", "we" }) {
        Register(orientation, "main", new BlockCastIronShaft(), id++);
        Register(orientation, "pulley1", new BlockCastIronPulleyShaft(), id++);
        Register(orientation, "pulley2", new BlockCastIronPulleyShaft(), id++);
      }
      foreach (int size in new[] { 1, 2 })
        World.RegisterItem("iiex:pulley-" + size + "-main");
      World.Register(Item);
      Player = World.Player();
      BeltPaths.Start(World.Api);
    }

    private void Register(
      string orientation,
      string fit,
      BlockCastIronShaft block,
      int id
    ) {
      bool bare = fit == "main";
      TestBlocks.Configure(
        block,
        $"iiex:mpenergy-shaft-{fit}-{orientation}",
        id,
        ("type", "shaft"),
        (bare ? "size" : "fit", fit),
        ("orientation", orientation)
      );
      block.EntityClass = "iiex.CastIronShaft";
      block.Shape = new CompositeShape {
        Base = new AssetLocation("block/basic/cube"),
        rotateX = orientation == "ud" ? 90 : 0,
        rotateY = orientation == "we" ? 90 : 0,
      };
      block.SetNetworkTypeForTest("shaft");
      block.ApplyOrientationForTest(orientation);
      World.Register(block);
    }

    public Cell Place(
      BlockPos pos,
      int size,
      string orientation = "ns",
      BlockEntityCastIronShaft? be = null
    ) {
      be ??= new BlockEntityCastIronShaft();
      var pulley = new BEBehaviorPulley(be);
      var belt = new BEBehaviorMpBelt(be);
      be.Behaviors.Add(pulley);
      be.Behaviors.Add(belt);
      World.Place(
        pos,
        World.World.GetBlock(
          new AssetLocation($"iiex:mpenergy-shaft-main-{orientation}")
        ),
        be
      );
      BlockPos beside = orientation switch {
        "ns" => pos.SouthCopy(),
        "we" => pos.WestCopy(),
        _ => pos.DownCopy(),
      };
      World.Place(
        beside,
        World.World.GetBlock(
          new AssetLocation($"iiex:mpenergy-shaft-main-{orientation}")
        )
      );
      World.Place(
        orientation == "ud" ? beside.WestCopy() : beside.DownCopy(),
        TestBlocks.Configure(
          new Block { SideSolid = new SmallBoolArray(0x3F) },
          "game:anchorrock",
          72
        )
      );
      BlockPos front = orientation switch {
        "ns" => beside.SouthCopy(),
        "we" => beside.WestCopy(),
        _ => beside.DownCopy(),
      };
      World.Place(
        front,
        World.World.GetBlock(
          new AssetLocation($"iiex:mpenergy-shaft-main-{orientation}")
        )
      );
      World.Place(
        orientation == "ud" ? front.WestCopy() : front.DownCopy(),
        TestBlocks.Configure(
          new Block { SideSolid = new SmallBoolArray(0x3F) },
          "game:anchorrock",
          73
        )
      );
      World.Initialize(be);
      var stack = new ItemStack(
        World.World.GetItem(new AssetLocation($"iiex:pulley-{size}-main"))
      );
      Player.Hold(stack);
      Assert.True(pulley.Fit(Player.ActiveSlot, false, out _));
      Assert.Equal(size, pulley.Size);
      World.AddNode(pos, "mpshaft");
      return new Cell(be, pulley, belt);
    }

    public ItemStack Stack(float wear = 0f, int count = 1) {
      var stack = new ItemStack(Item, count);
      if (wear > 0f)
        stack.Attributes.SetFloat(ItemBelt.WearKey, wear);
      return stack;
    }

    public EnumHandHandling Click(
      BlockPos pos,
      ItemStack? held = null,
      bool sneak = false
    ) {
      if (held != null)
        Player.Hold(held);
      Player.Entity.Controls.ShiftKey = sneak;
      var handling = EnumHandHandling.NotHandled;
      Item.OnHeldInteractStart(
        Player.ActiveSlot,
        Player.Entity,
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        },
        null,
        true,
        ref handling
      );
      return handling;
    }

    public int Dropped(string code) =>
      World.Drops.Count(stack => stack.Collectible.Code.ToString() == code);

    public void PlaceInPath(BlockPos pos) {
      World.Place(
        pos,
        TestBlocks.Configure(
          new Block { CollisionBoxes = [new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f)] },
          "test:stone",
          71
        )
      );
      World.Api.Event.DidPlaceBlock += Raise.Event<BlockPlacedDelegate>(
        Player.ServerPlayer!,
        0,
        new BlockSelection { Position = pos.Copy() },
        null
      );
    }

    /// <summary>Sets a main shaft cell as the game loads it: the collision box its definition names.</summary>
    public void PlaceShaft(BlockPos pos) {
      JToken box = BlockCastIronShaft.Definitions("iiex").First().ToJson()[
        "collisionbox"
      ]!;
      World.Place(
        pos,
        TestBlocks.Configure(
          new Block {
            CollisionBoxes =
            [
              new Cuboidf(
                (float)box["x1"]!,
                (float)box["y1"]!,
                (float)box["z1"]!,
                (float)box["x2"]!,
                (float)box["y2"]!,
                (float)box["z2"]!
              ),
            ],
          },
          "iiex:mpenergy-shaft-main-ns",
          74
        )
      );
    }

    public void AssertError(string code) =>
      Player
        .ServerPlayer!.Received()
        .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

    public void AssertSaid(int times) =>
      Player
        .ServerPlayer!.ReceivedWithAnyArgs(times)
        .SendMessage(default, default!, default);

    public float SpeedAt(BlockPos pos) {
      var run = (MpShaftNetwork)World.NetworkAt(pos)!;
      return run.Store.NodeSpeed(run.Store.IndexOf(NodeKey.Centre(pos)));
    }

    /// <summary>True while the run holds the node at <paramref name="pos"/> in a jammed group.</summary>
    public bool JammedAt(BlockPos pos) {
      var run = (MpShaftNetwork)World.NetworkAt(pos)!;
      return run.Store.Jammed(
        run.Store.GroupOf(run.Store.IndexOf(NodeKey.Centre(pos)))
      );
    }

    public void Turn(BlockPos a, float speedA, BlockPos b, float speedB) {
      var store = new MpShaftStore();
      store.AddNode(NodeKey.Centre(a), store.AddGroup(speedA), 10f, 0f);
      store.AddNode(NodeKey.Centre(b), store.AddGroup(speedB), 10f, 0f);
      ReflectionHelpers.SetField(World.NetworkAt(a)!, "_store", store);
    }

    public void Tick(BlockPos pos, int steps, float dt = 0.2f) {
      for (int i = 0; i < steps; i++)
        ((MpShaftNetwork)World.NetworkAt(pos)!).OnTick(
          World.Accessor,
          dt,
          World.Networks
        );
    }
  }

  private static object[] BeltInfoArgs(
    Rig rig,
    BEBehaviorPulley pulley,
    string key = "iiex:pulley-belt"
  ) {
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();
    pulley.GetBlockInfo(rig.Player.Player, new StringBuilder());
    return TestLang
      .Service.ReceivedCalls()
      .Select(c => c.GetArguments())
      .Where(a => a[0] as string == key && a[1] is object[])
      .Select(a => (object[])a[1]!)
      .Single();
  }

  private static readonly BlockPos A = new(10, 10, 10);
  private static readonly BlockPos B = new(13, 10, 10);
  private static readonly BlockPos C = new(10, 13, 10);

  // Fails when BEBehaviorMpBelt.Connect is skipped: the far run then stands on no link.
  [Fact]
  public void Strung_belt_drives_the_far_run() {
    var rig = new Rig();
    rig.Place(A, 1, be: new DrivenShaft());
    var far = rig.Place(B, 1);
    ItemStack held = rig.Stack(count: 2);

    Assert.Equal(EnumHandHandling.PreventDefault, rig.Click(A, held));
    Assert.Equal(EnumHandHandling.PreventDefault, rig.Click(B));
    rig.Tick(A, 20);

    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));
    Assert.True(rig.SpeedAt(B) > 5f);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
    Assert.Equal(A, far.Belt.FarCell);
  }

  // Fails when the belt is strung 1:1 whatever the pulleys: the ratio is read from the two sizes.
  [Theory]
  [InlineData(1, 2)]
  [InlineData(2, 1)]
  [InlineData(2, 2)]
  public void Ratio_follows_pulley_sizes(int fromSize, int toSize) {
    var rig = new Rig();
    var near = rig.Place(A, fromSize);
    rig.Place(B, toSize);

    rig.Click(A, rig.Stack());
    rig.Click(B);

    Assert.Equal(B, near.Belt.FarCell);
    Assert.True(near.Belt.Engaged);
    Assert.Equal(1, near.Belt.Sign);
    Assert.Equal(
      MpBeltWear.PulleyDiameter(toSize) / MpBeltWear.PulleyDiameter(fromSize),
      near.Belt.Ratio
    );
  }

  // Fails when the strung belt starts at no wear: the stack's wear is not given to the link.
  [Fact]
  public void Strung_belt_keeps_the_stack_wear() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);

    rig.Click(A, rig.Stack(wear: 0.4f));
    rig.Click(B);

    Assert.Equal(0.4f, near.Belt.Wear);
  }

  // Fails when the first click strings the belt at once, spends it, sends a chat line (mutant: the SendMessage restored), or holds no end.
  [Fact]
  public void The_first_click_holds_the_end_without_a_chat_line() {
    var rig = new Rig();
    var near = rig.Place(A, 1);

    Assert.Equal(EnumHandHandling.PreventDefault, rig.Click(A, rig.Stack()));

    rig.AssertSaid(0);
    Assert.Equal(A, ItemBelt.ReadFirst(rig.Player.ActiveSlot.Itemstack!));
    Assert.Null(near.Belt.FarCell);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
  }

  // Fails when a click on a cell with no fitted pulley is taken as the belt's.
  [Fact]
  public void A_click_off_a_pulley_is_left_to_the_game() {
    var rig = new Rig();
    rig.Place(A, 1);

    Assert.Equal(
      EnumHandHandling.NotHandled,
      rig.Click(new BlockPos(11, 10, 10), rig.Stack())
    );
    rig.AssertSaid(0);
  }

  // Fails when a refusal keeps the first end: the next click then strings from the stale end.
  [Fact]
  public void Refusal_clears_the_first_end() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1, "we");
    var third = rig.Place(C, 1);

    rig.Click(A, rig.Stack(count: 2));
    rig.Click(B);
    rig.Click(C);

    rig.AssertError(BeltPath.NotParallel);
    Assert.Null(near.Belt.FarCell);
    Assert.Null(third.Belt.FarCell);
    rig.AssertSaid(0);
  }

  // Fails when the path check is skipped and a belt between axes that differ is strung.
  [Fact]
  public void Axes_that_differ_refuse_the_belt() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1, "we");

    rig.Click(A, rig.Stack());
    rig.Click(B);

    rig.AssertError(BeltPath.NotParallel);
    Assert.Null(near.Belt.FarCell);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
  }

  // Fails when the second click on the first end's own pulley strings the belt to itself.
  [Fact]
  public void The_same_pulley_twice_is_refused() {
    var rig = new Rig();
    var near = rig.Place(A, 1);

    rig.Click(A, rig.Stack());
    rig.Click(A);

    rig.AssertError(ItemBelt.SameCode);
    Assert.Null(near.Belt.FarCell);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
  }

  // Fails when a pulley that carries a belt can still hold the first end of another.
  [Fact]
  public void A_belted_pulley_holds_no_first_end() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack(count: 2));
    rig.Click(B);

    rig.Click(A);

    rig.AssertError(ItemBelt.TakenCode);
    Assert.Equal(B, near.Belt.FarCell);
    rig.AssertSaid(0);
  }

  // Fails when a pulley that carries a belt, at either end, can still take the second end of another.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_belted_pulley_takes_no_second_end(bool holder) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    var third = rig.Place(C, 1);
    rig.Click(A, rig.Stack(count: 3));
    rig.Click(B);

    rig.Click(C);
    rig.Click(holder ? A : B);

    rig.AssertError(ItemBelt.TakenCode);
    Assert.Null(third.Belt.FarCell);
    Assert.Equal(B, near.Belt.FarCell);
    Assert.Equal(A, far.Belt.FarCell);
  }

  // Fails when a first end whose pulley was taken off in between strings anyway.
  [Fact]
  public void A_first_pulley_taken_off_refuses_the_second_click() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    Assert.True(near.Pulley.TakeOff());

    rig.Click(B);

    rig.AssertError(ItemBelt.GoneCode);
    Assert.Null(far.Belt.FarCell);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
  }

  // Fails when TryString passes no crossed to Connect: a crossed fit gets Sign +1 and the far run turns forward.
  [Fact]
  public void Crossed_belt_turns_the_far_run_backward() {
    var rig = new Rig();
    var near = rig.Place(A, 1, be: new DrivenShaft());
    rig.Place(B, 1);

    rig.Click(A, rig.Stack(count: 2));
    Assert.Equal(EnumHandHandling.PreventDefault, rig.Click(B, sneak: true));
    rig.Tick(A, 20);

    Assert.Equal(-1, near.Belt.Sign);
    Assert.True(rig.SpeedAt(B) < -5f);
  }

  // Fails when a second click without sneak is strung crossed.
  [Fact]
  public void A_plain_second_click_strings_open() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);

    rig.Click(A, rig.Stack());
    rig.Click(B);

    Assert.Equal(1, near.Belt.Sign);
  }

  // Fails when the first click reads crossed and strings: sneak there holds the end and strings nothing.
  [Fact]
  public void A_sneak_first_click_only_holds() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);

    rig.Click(A, rig.Stack(), sneak: true);

    Assert.Null(near.Belt.FarCell);
    Assert.NotNull(
      rig.Player.ActiveSlot.Itemstack!.Attributes.GetTreeAttribute("beltFirst")
    );
    rig.Click(B);
    Assert.Equal(1, near.Belt.Sign);
  }

  // Fails when TryString passes no crossed to Connect, or the ring the crossed belt closes is left turning (mutant: BuildJoints leaves out SetJam; BlockEntityCastIronShaft.StoreJammed keeps nothing).
  [Fact]
  public void A_crossed_belt_closing_a_ring_strings_and_jams() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.World.PlaceMemberBlock(A.AddCopy(0, 0, 1), "mpshaft", "ne", 810);
    rig.World.PlaceMemberBlock(A.AddCopy(1, 0, 1), "mpshaft", "we", 811);
    rig.World.PlaceMemberBlock(A.AddCopy(2, 0, 1), "mpshaft", "we", 812);
    rig.World.PlaceMemberBlock(B.AddCopy(0, 0, 1), "mpshaft", "wn", 813);
    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));

    rig.Click(A, rig.Stack());
    rig.Click(B, sneak: true);
    rig.Tick(A, 3);

    Assert.Equal(B, near.Belt.FarCell);
    Assert.True(rig.JammedAt(A));
    Assert.True(
      ((BlockEntityCastIronShaft)rig.World.GetBlockEntity(A)!).Jammed
    );
  }

  // Fails when the shift code is dropped from the crossed line, or a line is shown for the wrong state.
  [Fact]
  public void The_held_help_shows_both_second_clicks_once_an_end_is_held() {
    var rig = new Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    ItemSlot slot = rig.Player.ActiveSlot;
    rig.Player.Hold(rig.Stack());

    WorldInteraction hold = Assert.Single(
      rig.Item.GetHeldInteractionHelp(slot)
    );
    Assert.Equal("iiex:heldhelp-belt-hold", hold.ActionLangCode);
    Assert.Null(hold.HotKeyCode);

    rig.Click(A);
    WorldInteraction[] help = rig.Item.GetHeldInteractionHelp(slot);

    Assert.Equal(2, help.Length);
    Assert.Equal("iiex:heldhelp-belt-open", help[0].ActionLangCode);
    Assert.Null(help[0].HotKeyCode);
    Assert.Equal("iiex:heldhelp-belt-crossed", help[1].ActionLangCode);
    Assert.Equal("shift", help[1].HotKeyCode);
  }

  // Fails when a ring that cannot turn is left turning or one that can is jammed (mutant: BuildJoints leaves out SetJam; MpShaftStore.TryAddEdge refuses every joint within one group).
  [Theory]
  [InlineData(2, true)]
  [InlineData(1, false)]
  public void A_belt_closing_a_ring_strings_and_jams_only_when_it_cannot_turn(
    int toSize,
    bool jams
  ) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, toSize);
    rig.World.PlaceMemberBlock(A.AddCopy(0, 0, 1), "mpshaft", "ne", 810);
    rig.World.PlaceMemberBlock(A.AddCopy(1, 0, 1), "mpshaft", "we", 811);
    rig.World.PlaceMemberBlock(A.AddCopy(2, 0, 1), "mpshaft", "we", 812);
    rig.World.PlaceMemberBlock(B.AddCopy(0, 0, 1), "mpshaft", "wn", 813);
    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));

    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Tick(A, 3);

    Assert.Equal(B, near.Belt.FarCell);
    Assert.Equal(jams, rig.JammedAt(A));
    Assert.Equal(
      jams,
      ((BlockEntityCastIronShaft)rig.World.GetBlockEntity(A)!).Jammed
    );
  }

  private static readonly BlockPos InPath = new(11, 10, 10);

  private static readonly BlockPos Big = new(-3, -2, -8);
  private static readonly BlockPos Small = new(0, -4, -8);

  // Fails when the shaft's collision box is the 6 voxels again (mutant: BlockCastIronShaft.Shaft sets 0.3125 to 0.6875): its edge then reaches into the loop.
  [Fact]
  public void A_main_shaft_clear_of_the_strap_does_not_refuse_the_belt() {
    var rig = new Rig();
    var near = rig.Place(Big, 2);
    rig.Place(Small, 1);
    rig.PlaceShaft(new BlockPos(0, -3, -8));

    rig.Click(Big, rig.Stack());
    rig.Click(Small);

    Assert.Equal(Small, near.Belt.FarCell);
  }

  // Fails when the belt check stops reading the shaft's box: a shaft in the loop's middle is refused.
  [Fact]
  public void A_main_shaft_inside_the_loop_refuses_the_belt() {
    var rig = new Rig();
    var near = rig.Place(Big, 2);
    rig.Place(Small, 1);
    rig.PlaceShaft(new BlockPos(-1, -3, -8));

    rig.Click(Big, rig.Stack());
    rig.Click(Small);

    rig.AssertError(BeltPath.Blocked);
    Assert.Null(near.Belt.FarCell);
  }

  // Fails when the pulley is not registered as the path's owner: a block set in the strap's path leaves the belt strung.
  [Fact]
  public void Block_in_path_drops_the_belt_item() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);

    rig.PlaceInPath(InPath);

    Assert.Equal(1, rig.Dropped("iiex:belt"));
    Assert.Null(near.Belt.FarCell);
    Assert.Null(far.Belt.FarCell);
    Assert.Null(BeltPaths.Of(rig.World.Api)!.OwnerAt(InPath));
  }

  // Fails when the dropped belt's wear is reset: the stack the pulley drops carries the strung belt's wear.
  [Fact]
  public void Dropped_belt_keeps_its_wear() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack(wear: 0.4f));
    rig.Click(B);
    near.Belt.Wear = 0.55f;

    rig.PlaceInPath(InPath);

    ItemStack dropped = Assert.Single(rig.World.Drops);
    Assert.Equal(0.55f, ItemBelt.WearOf(dropped));
    Assert.Equal(
      A.ToVec3d().Add(0.5, 0.5, 0.5),
      Assert.Single(rig.World.Spawns).At
    );
  }

  // Fails when a snapped belt drops its item, or opens no link, or plays no sound.
  [Fact]
  public void Snapped_belt_leaves_nothing() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);

    near.Belt.Break();
    rig.World.FireBlockEntityTicks();

    Assert.Empty(rig.World.Drops);
    Assert.Null(near.Belt.FarCell);
    Assert.Null(far.Belt.FarCell);
    Assert.Null(near.Pulley.StrapMesh());
    Assert.Null(BeltPaths.Of(rig.World.Api)!.OwnerAt(InPath));
    string[] calls =
    [
      .. rig.World.World.ReceivedCalls().Select(c => c.GetMethodInfo().Name),
    ];
    Assert.Contains("PlaySoundAt", calls);
  }

  // Fails when the snap leaves the broken flag on the pulley: the next belt strung there then carries nothing.
  [Fact]
  public void A_pulley_takes_a_new_belt_after_a_snap() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack(count: 2));
    rig.Click(B);
    near.Belt.Break();
    rig.World.FireBlockEntityTicks();

    rig.Click(A);
    rig.Click(B);

    Assert.Equal(B, near.Belt.FarCell);
    Assert.True(near.Belt.Engaged);
    Assert.Equal(0f, near.Belt.Wear);
  }

  // Fails when taking a pulley back leaves the belt strung or drops it more than once, at either end of the pair.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Taking_a_pulley_drops_its_belt(bool holder) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack(wear: 0.3f));
    rig.Click(B);

    Assert.True((holder ? near : far).Pulley.TakeOff());

    Assert.Equal(1, rig.Dropped("iiex:belt"));
    Assert.Equal(0.3f, ItemBelt.WearOf(rig.World.Drops.First()));
    Assert.Null(near.Belt.FarCell);
    Assert.Null(far.Belt.FarCell);
    Assert.Null(BeltPaths.Of(rig.World.Api)!.OwnerAt(InPath));
  }

  // Fails when a sneaking empty-hand click on either pulley does not take the belt off, or takes the pulley with it.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Sneak_click_takes_the_belt_back(bool holder) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);

    Assert.True(rig.Player.Interact(holder ? A : B, null, sneak: true));

    Assert.Equal(1, rig.Dropped("iiex:belt"));
    Assert.Null(near.Belt.FarCell);
    Assert.Null(far.Belt.FarCell);
    Assert.True(near.Pulley.Fitted);
    Assert.True(far.Pulley.Fitted);
  }

  // Fails when a broken shaft leaves its belt strung or drops it more than once.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Breaking_the_shaft_drops_the_belt(bool holder) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);

    rig.World.Accessor.BreakBlock(holder ? A : B, rig.Player.Player);

    Assert.Equal(1, rig.Dropped("iiex:belt"));
    Assert.Null(near.Belt.FarCell);
    Assert.Null(far.Belt.FarCell);
  }

  // Fails when the holder's path claim is built from the far block entity: with the far cell unloaded Claim records nothing.
  [Fact]
  public void Claim_records_the_path_with_the_far_cell_unloaded() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.World.UnloadChunkAt(B).Unload(B);

    BeltPaths.Of(rig.World.Api)!.Claim(near.Pulley);

    Assert.Same(near.Pulley, BeltPaths.Of(rig.World.Api)!.OwnerAt(InPath));
  }

  // Fails when the strap needs the far block entity: the holder then builds no mesh while the far chunk has not arrived.
  [Fact]
  public void Strap_mesh_is_built_with_the_far_cell_unloaded() {
    var rig = new Rig();
    var near = rig.Place(A, 2);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.World.UnloadChunkAt(B).Unload(B);

    Assert.NotNull(near.Pulley.StrapMesh());
    Assert.Equal(1, near.Pulley.To!.Value.Size);
  }

  // Fails when PulleyAt reads the clicked cell only: a click on a rim filler of a size 2 pulley then strings nothing.
  [Fact]
  public void A_click_on_a_rim_filler_strings_as_the_hub_does() {
    var rig = new Rig();
    var near = rig.Place(A, 2);
    var far = rig.Place(B, 1);
    BlockPos rim = A.AddCopy(0, 1, 0);
    Assert.IsType<BlockEntityStructureFiller>(rig.World.GetBlockEntity(rim));

    Assert.Equal(EnumHandHandling.PreventDefault, rig.Click(rim, rig.Stack()));
    Assert.Equal(EnumHandHandling.PreventDefault, rig.Click(B));

    Assert.Equal(B, near.Belt.FarCell);
    Assert.Equal(A, far.Belt.FarCell);
  }

  // Fails when DropBelt goes on without its holder: the back end then makes a belt with no wear and the holder keeps its link.
  [Fact]
  public void A_back_end_broken_while_its_holder_is_unloaded_makes_no_belt() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack(wear: 0.4f));
    rig.Click(B);
    rig.World.UnloadChunkAt(A).Unload(A);

    rig.World.Accessor.BreakBlock(B, rig.Player.Player);

    Assert.Equal(0, rig.Dropped("iiex:belt"));
    rig.World.LoadChunkAt(A).Place(A, rig.World.GetBlock(A), near.Be);
    Assert.True(rig.Player.Interact(A, null, sneak: true));
    Assert.Equal(1, rig.Dropped("iiex:belt"));
    Assert.Equal(
      0.4f,
      ItemBelt.WearOf(
        rig.World.Drops.Single(d =>
          d.Collectible.Code.ToString() == "iiex:belt"
        )
      )
    );
  }

  // Fails when a slack back end hands out a belt: its holder, broken while it was unloaded, already gave the one.
  [Fact]
  public void A_holder_broken_while_its_back_end_is_unloaded_leaves_one_belt() {
    var rig = new Rig();
    BlockPos holder = new(30, 10, 10);
    BlockPos back = new(33, 10, 10);
    rig.Place(holder, 1);
    var far = rig.Place(back, 1);
    rig.Click(holder, rig.Stack(wear: 0.4f));
    rig.Click(back);
    Block block = rig.World.GetBlock(back);
    rig.World.UnloadChunkAt(back).Unload(back);

    rig.World.Accessor.BreakBlock(holder, rig.Player.Player);
    rig.World.LoadChunkAt(back).Place(back, block, far.Be);
    Assert.True(far.Belt.Slack);
    rig.Player.Hold(null);
    Assert.True(rig.Player.Interact(back, null, sneak: true));

    Assert.Equal(1, rig.Dropped("iiex:belt"));
    Assert.Null(far.Belt.FarCell);
  }

  // Fails when OnBlockRemoved spawns the belt or a pulley, or leaves the link on the pulley still standing.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_pair_removed_without_a_break_gives_nothing(bool holderFirst) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);

    rig.World.Accessor.SetBlock(0, holderFirst ? A : B);

    Assert.Null((holderFirst ? far : near).Belt.FarCell);

    rig.World.Accessor.SetBlock(0, holderFirst ? B : A);

    Assert.Equal(0, rig.Dropped("iiex:belt"));
    Assert.Equal(0, rig.Dropped("iiex:pulley-1-main"));
  }

  // Fails when an explosion, which removes the block and then breaks its entity, gives the belt or the pulley
  // other than once.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_blown_up_end_gives_its_belt_and_pulley_once(bool holder) {
    var rig = new Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    BlockPos cell = holder ? A : B;

    rig.World.GetBlock(cell)
      .OnBlockExploded(
        rig.World.World,
        cell,
        cell,
        EnumBlastType.OreBlast,
        null
      );
    rig.World.World.BulkBlockAccessor.Commit();

    Assert.Equal(1, rig.Dropped("iiex:belt"));
    Assert.Equal(1, rig.Dropped("iiex:pulley-1-main"));
  }

  // The pair's copy turned a quarter: each end stands where the turn puts it, with the offsets it was saved with.
  private static (BlockPos Holder, BlockPos Back) PasteTurned(Rig rig) {
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    BlockPos holder = A.AddCopy(0, 0, 20);
    BlockPos back = holder.AddCopy(A.Z - B.Z, B.Y - A.Y, B.X - A.X);
    var copies = new[] { (near, holder), (far, back) };
    foreach (var (_, at) in copies)
      rig.World.LoadChunkAt(at);
    foreach (var (end, at) in copies) {
      var tree = new TreeAttribute();
      end.Be.ToTreeAttributes(tree);
      tree.SetInt("posx", at.X);
      tree.SetInt("posy", at.Y);
      tree.SetInt("posz", at.Z);
      var copy = rig.Place(at, 1, "we");
      copy.Be.FromTreeAttributes(tree, rig.World.World);
    }
    return (holder, back);
  }

  // Fails when the end that does not hold the link gives a belt as well as the end that does.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_turned_copy_that_falls_apart_gives_one_belt(bool holderFirst) {
    var rig = new Rig();
    var (holder, back) = PasteTurned(rig);

    rig.World.Accessor.BreakBlock(holderFirst ? holder : back, null);
    rig.World.Accessor.BreakBlock(holderFirst ? back : holder, null);

    Assert.Equal(1, rig.Dropped("iiex:belt"));
  }

  // Fails when the back end draws a strap too, or the holder draws none: the first pulley alone requests the mesh.
  [Fact]
  public void Only_the_first_pulley_draws_the_strap() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 2);
    Assert.Null(near.Pulley.StrapMesh());

    rig.Click(A, rig.Stack());
    rig.Click(B);

    MeshData mesh = Assert.IsType<MeshData>(near.Pulley.StrapMesh());
    Assert.True(mesh.VerticesCount > 0);
    Assert.Null(far.Pulley.StrapMesh());
    Assert.Equal(
      "game:block/leather/plain",
      BEBehaviorPulley.StrapTexture.ToString()
    );
  }

  private static IEnumerable<JObject> Segments(JToken elements, string pattern) {
    foreach (JObject e in elements.OfType<JObject>()) {
      if (Regex.IsMatch((string?)e["name"] ?? "", pattern))
        yield return e;
      if (e["children"] is { } children)
        foreach (JObject child in Segments(children, pattern))
          yield return child;
    }
  }

  private static JToken PulleyElements(int size) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          $"shaft-pulley{size}.json"
        )
      )
    )["elements"]!;

  // The farthest corner of a rim or crown segment from the axis, in voxels; a segment turns about the axis only.
  private static double OuterCorner(JObject segment) {
    double x = Math.Max(
      Math.Abs((double)segment["from"]![0]!),
      Math.Abs((double)segment["to"]![0]!)
    );
    double y = Math.Max(
      Math.Abs((double)segment["from"]![1]!),
      Math.Abs((double)segment["to"]![1]!)
    );
    return Math.Sqrt(x * x + y * y);
  }

  private static double RimOuterRadius(int size) =>
    Segments(PulleyElements(size), "^(Rim|Crown)[0-9]+$").Max(OuterCorner);

  // Fails when size 1's figure of PulleyItemDefinitions.DrawnRimRadius departs from the rim's outer flat face in its
  // shape.
  [Fact]
  public void The_size_1_strap_lies_on_the_rims_face() {
    float face = Segments(PulleyElements(1), "^Rim[0-9]+$")
      .Max(e => (float)e["to"]![0]!);

    Assert.InRange(
      PulleyItemDefinitions.DrawnRimRadius(1) * 16f,
      face - 0.02f,
      face + 0.02f
    );
  }

  // Fails when a size's strap lies at another depth under its rim's outer corners than size 1's, so a corner stands
  // proud of the strap (mutant: size 2 at 15.5926, its rim's flat face).
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  public void The_rims_outer_corners_stand_flush_with_the_strap(int size) {
    double inner = PulleyItemDefinitions.DrawnRimRadius(size) * 16.0;
    double outer = inner + BeltMesh.StrapThickness * 16.0;
    double sizeOneDepth =
      RimOuterRadius(1) - PulleyItemDefinitions.DrawnRimRadius(1) * 16.0;

    Assert.InRange(
      RimOuterRadius(size) - inner,
      sizeOneDepth - 0.005,
      sizeOneDepth + 0.005
    );
    Assert.InRange(RimOuterRadius(size) - outer, -0.01, 0.01);
  }

  private static List<(float X, float Y)> InPlaneVertices(
    MeshData mesh,
    EnumAxis axis
  ) {
    List<(float, float)> points = [];
    for (int i = 0; i < mesh.VerticesCount; i++) {
      float x = mesh.xyz[i * 3],
        y = mesh.xyz[i * 3 + 1],
        z = mesh.xyz[i * 3 + 2];
      points.Add(axis == EnumAxis.X ? (y, z) : (x, y));
    }
    return points;
  }

  // Fails when a size 1 strap between floor shafts strays out of the cell row in y: lower strand under the floor or upper over the ceiling.
  [Theory]
  [InlineData("ns", 3, 0, 0)]
  [InlineData("we", 0, 0, 3)]
  [InlineData("ns", -4, 0, 0)]
  [InlineData("we", 0, 0, -5)]
  public void A_size_1_strap_between_floor_shafts_stays_in_the_cell_row(
    string orientation,
    int dx,
    int dy,
    int dz
  ) {
    var rig = new Rig();
    var near = rig.Place(A, 1, orientation);
    var farPos = new BlockPos(A.X + dx, A.Y + dy, A.Z + dz);
    rig.Place(farPos, 1, orientation);
    rig.Click(A, rig.Stack());
    rig.Click(farPos);

    MeshData mesh = Assert.IsType<MeshData>(near.Pulley.StrapMesh());

    List<float> ys =
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount)
        .Select(i => mesh.xyz[i * 3 + 1]),
    ];
    Assert.InRange(ys.Min(), 0f, 1f);
    Assert.InRange(ys.Max(), 0f, 1f);
  }

  // Fails when the strap's inner face lies off the drawn rim: the figure passed to BeltMesh.Build is a pulley size, a diameter or the crown height.
  [Theory]
  [InlineData(1, 1)]
  [InlineData(2, 2)]
  [InlineData(1, 2)]
  public void The_straps_inner_face_lies_on_the_drawn_rim(
    int nearSize,
    int farSize
  ) {
    var rig = new Rig();
    var near = rig.Place(A, nearSize);
    var farPos = new BlockPos(A.X + 4, A.Y, A.Z);
    rig.Place(farPos, farSize);
    rig.Click(A, rig.Stack());
    rig.Click(farPos);

    MeshData mesh = Assert.IsType<MeshData>(near.Pulley.StrapMesh());
    var points = InPlaneVertices(mesh, EnumAxis.Z);

    foreach (
      (float cx, int size) in new[] { (0.5f, nearSize), (4.5f, farSize) }
    ) {
      float rim = PulleyItemDefinitions.DrawnRimRadius(size);
      float closest = points.Min(p =>
        MathF.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - 0.5f) * (p.Y - 0.5f))
      );
      Assert.InRange(closest, rim - 0.05f / 16f, rim + 0.05f / 16f);
    }
  }

  // Fails when a refusal code of ItemBelt.Refusals has no ingameerror line in some locale.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Each_refusal_has_its_line(string locale) {
    var lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    );

    foreach (string code in ItemBelt.Refusals)
      Assert.False(
        string.IsNullOrWhiteSpace((string?)lang["game:ingameerror-" + code]),
        $"{locale}: no line for {code}"
      );
  }

  // Fails when the slipping word follows a rise in wear: a worn-out belt stays at 100% and reads holding for good.
  [Fact]
  public void A_worn_out_belt_that_keeps_slipping_reads_its_wear() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack(wear: 1f));
    rig.Click(B);
    rig.Turn(A, 4f, B, 1f);

    near.Pulley.WatchBelt();
    near.Pulley.WatchBelt();

    Assert.Equal(
      "100",
      BeltInfoArgs(rig, near.Pulley, "iiex:pulley-belt-catch")[1]
    );
  }

  // Fails when a belt slipping in its catch with no demand reads the bare slipping line or a load number (mutant:
  // GetBlockInfo drops the catch branch).
  [Fact]
  public void A_belt_slipping_in_its_catch_reads_the_catch_line_without_a_load() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack(wear: 0.25f));
    rig.Click(B);
    rig.Turn(A, 4f, B, 1f);

    near.Pulley.WatchBelt();

    object[] args = BeltInfoArgs(rig, near.Pulley, "iiex:pulley-belt-catch");
    Assert.Equal(MpBeltWear.CapNm(1, 1).ToString("0"), args[0]);
    Assert.Equal("25", args[1]);
    Assert.Equal(2, args.Length);
  }

  // Fails when the slipping line reads the torque the belt carries as it slips, 312 N*m, in place of the load the run
  // asked of it (mutant: WatchBelt keeps belt.SlipTorque as the load).
  [Fact]
  public void A_belt_slipping_over_its_grip_names_its_load() {
    var rig = new Rig();
    var near = rig.Place(A, 1, be: new DrivenShaft());
    rig.Place(B, 1, be: new LoadShaft());
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Tick(A, 20);

    near.Pulley.WatchBelt();

    float demand = MpRun.DemandNm(rig.World.Networks, A);
    object[] args = BeltInfoArgs(rig, near.Pulley, "iiex:pulley-belt-overload");
    Assert.True(demand > near.Belt.CapNm, $"demand {demand}");
    Assert.Equal(MathF.Round(demand).ToString("0"), args[0]);
    Assert.Equal(near.Belt.CapNm.ToString("0"), args[1]);
  }

  // Fails when the stalled bench cannot tell a belt over its grip from one that would carry a lighter load (mutants:
  // BeltSlips ignores the scale, answers false in the catch, or answers true at the end that holds no belt).
  [Fact]
  public void A_belt_over_its_grip_slips_for_the_load_asked_and_holds_a_lighter_one() {
    var rig = new Rig();
    var near = rig.Place(A, 1, be: new DrivenShaft());
    var far = rig.Place(B, 1, be: new LoadShaft());
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Tick(A, 20);
    near.Pulley.WatchBelt();
    float demand = MpRun.DemandNm(rig.World.Networks, A);
    Assert.True(demand > near.Belt.CapNm, $"demand {demand}");

    Assert.True(near.Pulley.BeltSlips(1f));
    Assert.False(near.Pulley.BeltSlips(near.Belt.CapNm / demand * 0.9f));
    Assert.False(far.Pulley.BeltSlips(1f));
  }

  // Fails when the network keeps its link list over a replaced store: a leaf removed from the driven run leaves the
  // drag reading past the new store's edges (mutant: OnTopologyChanged without its _links.Clear()).
  [Fact]
  public void Drag_reads_whole_after_a_leaf_leaves_the_driven_run() {
    var rig = new Rig();
    var near = rig.Place(A, 1, be: new SoftShaft());
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Tick(A, 20);
    BlockPos leaf = B.SouthCopy();
    rig.World.AddNode(leaf, "mpshaft");
    rig.Tick(A, 5);
    near.Pulley.WatchBelt();
    int nodes = ((MpShaftNetwork)rig.World.NetworkAt(B)!).Store.NodeCount;
    float drag = MpRun.DragNm(rig.World.Networks, A);
    Assert.InRange(drag, 1f, near.Belt.CapNm - 1f);

    rig.World.RemoveNode(leaf);

    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));
    Assert.True(
      ((MpShaftNetwork)rig.World.NetworkAt(B)!).Store.NodeCount < nodes
    );
    Assert.Equal(0f, MpRun.DragNm(rig.World.Networks, A));
    near.Pulley.WatchBelt();
  }

  // Fails when DragNm walks a slipping link whose far end left the run (mutant: the Store.Nodes guard of the _slipping
  // loops dropped, which throws KeyNotFoundException).
  [Fact]
  public void Drag_skips_a_slipping_belt_whose_far_pulley_left_the_run() {
    var rig = new Rig();
    var near = rig.Place(A, 1, be: new DrivenShaft());
    rig.Place(B, 1, be: new LoadShaft());
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Tick(A, 20);
    near.Pulley.WatchBelt();
    Assert.True(MpRun.DemandNm(rig.World.Networks, A) > near.Belt.CapNm);

    rig.World.RemoveNode(B);

    Assert.Equal(0f, MpRun.DragNm(rig.World.Networks, A));
    near.Pulley.WatchBelt();
  }

  // Fails when a belt slipping in its catch is not named (mutant: BeltSlips needs a load over the cap).
  [Fact]
  public void A_belt_slipping_in_its_catch_slips_at_any_load() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 4f, B, 1f);
    near.Pulley.WatchBelt();

    Assert.True(near.Pulley.BeltSlips(0.01f));
  }

  // Fails when a belt whose two ends turn at the ratio is shown as slipping.
  [Fact]
  public void A_belt_whose_ends_keep_the_ratio_reads_holding() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 2);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 4f, B, 4f / near.Belt.Ratio);

    near.Pulley.WatchBelt();

    Assert.Equal(
      "iiex:transmission-belt-holding",
      BeltInfoArgs(rig, near.Pulley)[1]
    );
  }

  // Fails when a belt that holds within the 1% tolerance still sends a slip speed or rims (mutants: WatchBelt's
  // holds branch keeps the slip speed; SlipRims without its slip-speed guard).
  [Fact]
  public void A_holding_belt_shows_no_slip() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 2);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 100f, B, 99.5f / near.Belt.Ratio);

    near.Pulley.WatchBelt();

    Assert.Equal(0f, near.Pulley.SlipMs);
    Assert.Empty(near.Pulley.SlipRims());
  }

  // Fails when the slip speed is not the belt's speed over the driving rim: 4 rad/s against a standing far end on a 2 m
  // pulley is 4 m/s (mutant: the diameter left out of WatchBelt).
  [Fact]
  public void A_slipping_belt_sends_its_speed_over_the_rim() {
    var rig = new Rig();
    var near = rig.Place(A, 2);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 4f, B, 0f);

    near.Pulley.WatchBelt();

    Assert.Equal(4f, near.Pulley.SlipMs);
  }

  // Fails when a belt from a small pulley to a large one slips at the large one, or its smoke faces the other pulley
  // (mutants: the tension comparison turned; the driver's wrap facing the heading without a half turn).
  [Fact]
  public void A_slipping_belt_slips_on_the_smaller_pulley() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 2);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 4f, B, 1f);

    near.Pulley.WatchBelt();

    var rim = Assert.Single(near.Pulley.SlipRims());
    Assert.Equal(new Vec3d(10.5, 10.5, 10.5), rim.Centre);
    Assert.Equal(MathF.PI, rim.Facing, 3);
    Assert.Equal(EnumAxis.Z, rim.Axis);
  }

  // Fails when the ring fillers of a size 2 pulley block its own belt (mutant: claimed emptied in Judge's whole: true branch).
  [Fact]
  public void A_second_click_strings_across_the_ring_of_a_size_2_pulley() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 2);
    rig.Click(A, rig.Stack());

    rig.Click(B);

    Assert.Equal(B, near.Belt.FarCell);
  }

  // Fails when the strap a crossed belt draws is the open one (mutant: crossed: false at BeltMesh.Build in StrapMesh).
  [Fact]
  public void A_crossed_belt_draws_the_crossed_strap() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 2);
    rig.Click(A, rig.Stack());
    rig.Click(B, sneak: true);

    float[] drawn = near.Pulley.StrapMesh()!.xyz;

    Assert.Equal(
      BeltMesh
        .Build(
          EnumAxis.Z,
          new Vec3i(3, 0, 0),
          PulleyItemDefinitions.DrawnRimRadius(1),
          PulleyItemDefinitions.DrawnRimRadius(2),
          true
        )
        .xyz,
      drawn
    );
  }

  // Fails when SlipRims lays the wrap of a crossed belt as an open one (mutant: crossed: false at BeltMesh.WrapAngles).
  [Fact]
  public void A_crossed_belt_slips_on_its_crossed_wrap() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B, sneak: true);
    rig.Turn(A, 4f, B, -1f);

    near.Pulley.WatchBelt();

    float rim = PulleyItemDefinitions.DrawnRimRadius(1);
    float wrap = MathF.Tau - 2f * MathF.Acos(2f * rim / 3f);
    Assert.Equal(
      [wrap, wrap],
      near.Pulley.SlipRims().Select(r => r.Wrap).ToArray(),
      (a, b) => MathF.Abs(a - b) < 1e-4f
    );
  }

  // Fails when a belt between two like pulleys slips at only one of them (mutant: a strict tension comparison).
  [Fact]
  public void A_slipping_belt_between_like_pulleys_slips_on_both() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 4f, B, 1f);

    near.Pulley.WatchBelt();

    Assert.Equal(
      [new Vec3d(10.5, 10.5, 10.5), new Vec3d(13.5, 10.5, 10.5)],
      near.Pulley.SlipRims().Select(r => r.Centre)
    );
  }

  // Fails when a client that reads the pulley's tree does not lay the slip on both rims (mutants: the slip speed left
  // out of ToTreeAttributes; SlipRims reading the shaft's orientation from no block).
  [Fact]
  public void A_client_reading_the_tree_of_a_slipping_belt_has_both_rims() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 4f, B, 1f);
    near.Pulley.WatchBelt();
    var tree = new TreeAttribute();
    near.Be.ToTreeAttributes(tree);
    var be = new BlockEntityCastIronShaft();
    var pulley = new BEBehaviorPulley(be);
    be.Behaviors.Add(pulley);
    be.Behaviors.Add(new BEBehaviorMpBelt(be));
    be.Pos = A.Copy();
    be.Api = rig.World.ClientApi;
    be.Block = near.Be.Block;
    rig.World.ClientApi.World.BlockAccessor.GetBlockEntity(B).Returns(far.Be);

    be.FromTreeAttributes(tree, rig.World.ClientApi.World);

    Assert.Equal(
      near.Pulley.SlipRims().Select(r => r.Centre),
      pulley.SlipRims().Select(r => r.Centre)
    );
    Assert.Equal(2, pulley.SlipRims().Count);
  }

  // Fails when a slipping belt keeps its slip after the line stops (mutant: WatchBelt keeps the old slip speed).
  [Fact]
  public void A_belt_slip_ends_when_the_line_stops() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 4f, B, 1f);
    near.Pulley.WatchBelt();
    Assert.NotEmpty(near.Pulley.SlipRims());

    rig.Turn(A, 0f, B, 0f);
    near.Pulley.WatchBelt();

    Assert.Empty(near.Pulley.SlipRims());
  }

  // Fails when stringing, taking off or a snap leaves the slipping state of the last belt: the next belt starts as slipping.
  [Fact]
  public void A_used_belt_just_strung_reads_holding() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Turn(A, 4f, B, 1f);
    near.Pulley.WatchBelt();
    Assert.True(rig.Player.Interact(A, null, sneak: true));

    rig.Click(A, rig.Stack(wear: 0.4f));
    rig.Click(B);

    Assert.Equal(
      "iiex:transmission-belt-holding",
      BeltInfoArgs(rig, near.Pulley)[1]
    );
  }

  // Fails when the back end's info reads the belt's wear from anything but the shared belt.
  [Fact]
  public void Block_info_at_the_back_end_shows_the_belts_wear() {
    var rig = new Rig();
    rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack(wear: 0.25f));
    rig.Click(B);

    object[] args = BeltInfoArgs(rig, far.Pulley);

    Assert.Equal("25", args[2]);
  }

  // Fails when a pulley's info prints the belt's cap at its driving shaft instead of the grip at its own: 390 on the
  // size 1 and 780 on the size 2, whichever was strung first (mutant: BEBehaviorPulley.GetBlockInfo prints belt.CapNm).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Block_info_prints_the_grip_at_each_pulleys_own_shaft(
    bool smallFirst
  ) {
    var rig = new Rig();
    var small = rig.Place(A, 1);
    var large = rig.Place(B, 2);
    rig.Click(smallFirst ? A : B, rig.Stack());
    rig.Click(smallFirst ? B : A);

    Assert.Equal("390", BeltInfoArgs(rig, small.Pulley)[0]);
    Assert.Equal("780", BeltInfoArgs(rig, large.Pulley)[0]);
  }

  // Fails when the belt shows no durability bar from its wear, or no per cent line in the hand.
  [Fact]
  public void A_worn_belt_shows_its_wear_in_the_hand() {
    var rig = new Rig();
    ItemStack worn = rig.Stack(wear: 0.25f);
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();

    rig.Item.GetHeldItemInfo(
      new DummySlot(worn),
      new StringBuilder(),
      rig.World.World,
      false
    );

    Assert.Equal(100, rig.Item.GetMaxDurability(worn));
    Assert.Equal(75, rig.Item.GetRemainingDurability(worn));
    Assert.Equal(100, rig.Item.GetRemainingDurability(rig.Stack()));
    Assert.Contains(
      TestLang.Service.ReceivedCalls().Select(c => c.GetArguments()),
      a =>
        a[0] is "iiex:belt-wear"
        && a[1] is object[] { Length: 1 } v
        && v[0] is "25"
    );
  }

  // Fails when stringing in creative spends the belt.
  [Fact]
  public void Stringing_in_creative_spends_no_belt() {
    var rig = new Rig();
    rig.Player.GameMode = EnumGameMode.Creative;
    var near = rig.Place(A, 1);
    rig.Place(B, 1);

    rig.Click(A, rig.Stack());
    rig.Click(B);

    Assert.Equal(B, near.Belt.FarCell);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
  }

  // Fails when a creative break drops the strung belt or the pulley as an item.
  [Fact]
  public void A_creative_break_drops_no_belt() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    rig.Player.GameMode = EnumGameMode.Creative;

    rig.World.Accessor.BreakBlock(A, rig.Player.Player);

    Assert.Equal(0, rig.Dropped("iiex:belt"));
    Assert.Equal(0, rig.Dropped("iiex:pulley-1-main"));
    Assert.Null(near.Belt.FarCell);
    Assert.Null(far.Belt.FarCell);
  }

  // Fails when the catch puts more through the belt than brings the lathe up with the main: past its 390 N*m grip the
  // belt then slips and wears, where the line's own inertia takes about 21 N*m through it.
  [Fact]
  public void Throwing_a_coupling_in_leaves_the_lathe_belt_unworn() {
    var rig = new Rig();
    rig.World.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    rig.World.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    rig.World.Log.Expect(
      EnumLogType.Warning,
      "names entity class 'iiex.CastIronShaft'"
    );
    Block coupling = null!;
    ExBlockDef def = BlockDisengagingCoupling.Definitions("iiex").Single();
    foreach (var variant in DefinitionCodes.Expand(def)) {
      Block defined = rig.World.DefineBlock(def, variant);
      if (variant.Code.EndsWith("-disengagingcoupling-n-drawn"))
        coupling = defined;
    }
    BlockPos at = new(10, 10, 20);
    BlockPos main = at.SouthCopy();
    BlockPos lathe = main.EastCopy(4);
    rig.World.Accessor.SetBlock(coupling.Id, at);
    var be = (BlockEntityDisengagingCoupling)rig.World.GetBlockEntity(at)!;
    rig.World.Place(
      at.NorthCopy(),
      rig.World.World.GetBlock(
        new AssetLocation("iiex:mpenergy-shaft-main-ns")
      ),
      new WheelShaft()
    );
    rig.World.AddNode(at.NorthCopy(), "mpshaft");
    var near = rig.Place(main, 1);
    var far = rig.Place(lathe, 2);
    rig.World.Initialize(be);
    rig.Player.Hold(null);
    Assert.True(rig.Player.UseControl(at, "lever"));
    Assert.True(be.Thrown);
    rig.Click(lathe, rig.Stack());
    rig.Click(main);
    Assert.Equal(main, far.Belt.FarCell);
    const float dt = 0.2f;
    double hours = dt * 60.0 * 0.5 / 3600.0;
    void Step(int steps) {
      for (int i = 0; i < steps; i++) {
        rig.World.AdvanceHours(hours);
        ((MpShaftNetwork)rig.World.NetworkAt(main)!).OnTick(
          rig.World.Accessor,
          dt,
          rig.World.Networks
        );
      }
    }
    Step(150);
    Assert.Equal(0f, rig.SpeedAt(main), 3);
    rig.Player.Hold(null);
    Assert.True(rig.Player.UseControl(at, "lever"));
    Step(50);
    Assert.True(rig.SpeedAt(main) > 4f);
    Assert.Equal(rig.SpeedAt(main) / 2f, rig.SpeedAt(lathe), 0.01f);
    Assert.Equal(0f, far.Belt.Wear);
  }

  // A cell holding what a paste of `from` alone holds: the far cell its tree names is not copied with it.
  private static Cell Copied(Rig rig, Cell from, BlockPos at) {
    Cell copy = rig.Place(at, 1);
    var tree = new TreeAttribute();
    from.Be.ToTreeAttributes(tree);
    tree.SetInt("posx", at.X);
    tree.SetInt("posy", at.InternalY);
    tree.SetInt("posz", at.Z);
    copy.Be.FromTreeAttributes(tree, rig.World.World);
    copy.Be.OnPlacementBySchematic(
      (ICoreServerAPI)rig.World.Api,
      rig.World.Accessor,
      at,
      null,
      0,
      null,
      true
    );
    return copy;
  }

  private static readonly BlockPos Aside = new(10, 10, 22);

  // Fails when a belt to an empty cell is drawn or claims a path, cannot be taken off, drops elsewhere or drops from
  // the end that does not hold the link.
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public void A_half_copied_belt_is_not_drawn_and_comes_off_by_hand(
    bool holder,
    int belts
  ) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack(wear: 0.4f));
    rig.Click(B);

    Cell copy = Copied(rig, holder ? near : far, Aside);

    Assert.True(copy.Belt.Slack);
    Assert.False(near.Belt.Slack);
    Assert.False(far.Belt.Slack);
    Assert.Null(copy.Pulley.StrapMesh());
    Assert.Empty(copy.Pulley.ClaimedCells);

    rig.Player.Hold(null);
    Assert.True(rig.Player.Interact(Aside, null, sneak: true));

    Assert.Equal(belts, rig.World.Drops.Count);
    Assert.All(rig.World.Drops, d => Assert.Equal(0.4f, ItemBelt.WearOf(d)));
    Assert.All(
      rig.World.Spawns,
      s => Assert.Equal(Aside.ToVec3d().Add(0.5, 0.5, 0.5), s.At)
    );
    Assert.Null(copy.Belt.FarCell);
    Assert.Equal(B, near.Belt.FarCell);
    Assert.Equal(A, far.Belt.FarCell);
  }

  // Fails when a belt takes the pulley that stands in its far cell for its partner.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_half_copy_leaves_a_stranger_in_its_far_cell_alone(bool holder) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    BlockPos at = holder ? A.AddCopy(0, 0, 12) : B.AddCopy(0, 0, 12);
    var stranger = rig.Place(
      holder ? B.AddCopy(0, 0, 12) : A.AddCopy(0, 0, 12),
      1
    );
    var partner = rig.Place(A.AddCopy(0, 0, 24), 1);
    stranger.Belt.Connect(
      NodeKey.Port(stranger.Be.Pos, 0),
      NodeKey.Port(partner.Be.Pos, 1),
      1,
      1
    );
    stranger.Belt.Wear = 0.7f;

    Cell copy = Copied(rig, holder ? near : far, at);
    rig.Turn(at, 4f, stranger.Be.Pos, 1f);
    copy.Pulley.WatchBelt();

    Assert.True(copy.Belt.Slack);
    Assert.Equal(0f, copy.Belt.Wear);
    Assert.Equal(0f, copy.Pulley.SlipMs);
    Assert.True(copy.Pulley.DropBelt());
    Assert.Equal(holder ? 1 : 0, rig.World.Drops.Count);
    Assert.All(rig.World.Drops, d => Assert.Equal(0f, ItemBelt.WearOf(d)));
    Assert.Equal(partner.Be.Pos, stranger.Belt.FarCell);
    Assert.Equal(0.7f, stranger.Belt.Wear);
  }

  // Fails when a slack holder's info reads as a belt that holds.
  [Fact]
  public void A_slack_holder_says_its_belt_is_slack() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    Cell copy = Copied(rig, near, Aside);
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();

    copy.Pulley.GetBlockInfo(rig.Player.Player, new StringBuilder());

    List<string> keys =
    [
      .. TestLang
        .Service.ReceivedCalls()
        .Select(c => c.GetArguments()[0])
        .OfType<string>()
        .Where(k => k.StartsWith("iiex:pulley-belt")),
    ];
    Assert.Equal(["iiex:pulley-belt-slack"], keys.Distinct());
  }

  // Fails when a pasted belt claims no path until its chunk is read again.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_pasted_belt_claims_its_path_at_once(bool holderFirst) {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    BlockPos a = A.AddCopy(0, 0, 12);
    BlockPos b = B.AddCopy(0, 0, 12);

    Cell first = Copied(rig, holderFirst ? near : far, holderFirst ? a : b);
    Cell second = Copied(rig, holderFirst ? far : near, holderFirst ? b : a);

    Assert.Same(
      (holderFirst ? first : second).Pulley,
      BeltPaths.Of(rig.World.Api)!.OwnerAt(InPath.AddCopy(0, 0, 12))
    );
  }

  // Fails when a client keeps the strap state it read before the far pulley arrived.
  [Fact]
  public void A_client_draws_the_strap_once_the_far_pulley_arrives() {
    var rig = new Rig();
    var near = rig.Place(A, 1);
    var far = rig.Place(B, 1);
    rig.Click(A, rig.Stack());
    rig.Click(B);
    var tree = new TreeAttribute();
    near.Be.ToTreeAttributes(tree);
    var be = new BlockEntityCastIronShaft();
    var pulley = new BEBehaviorPulley(be);
    be.Behaviors.Add(pulley);
    be.Behaviors.Add(new BEBehaviorMpBelt(be));
    be.Pos = A.Copy();
    be.Api = rig.World.ClientApi;
    be.Block = near.Be.Block;
    be.FromTreeAttributes(tree, rig.World.ClientApi.World);
    IClientEventAPI events = rig.World.ClientApi.Event;
    pulley.WatchPartner();
    events.ClearReceivedCalls();
    rig.World.ClientApi.World.BlockAccessor.GetBlockEntity(B).Returns(far.Be);

    pulley.WatchPartner();

    events.ReceivedWithAnyArgs(1).RegisterRenderer(default!, default, default);
  }
}
