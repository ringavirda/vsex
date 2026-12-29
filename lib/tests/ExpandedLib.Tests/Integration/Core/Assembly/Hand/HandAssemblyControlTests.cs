using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Assembling;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;
using Scene = ExpandedLib.Tests.HandAssemblyFixTests.Scene;

namespace ExpandedLib.Tests;

/// <summary>The client's press of the right button driven at the game's cadence: a press at once, its repeats every 0.25 s while the button stays down, the offer recomputed every 0.1 s and a frame every 1/60 s.</summary>
public class HandAssemblyControlTests {
  private const int RepeatMs = 250;
  private const int RefreshMs = 100;
  private const int FramesPerSecond = 60;

  private static readonly BlockPos Cell = new(64, 16, 64, 0);
  private static readonly BlockPos Ground = new(64, 15, 64, 0);
  private static readonly BlockPos North = Cell.AddCopy(BlockFacing.NORTH);
  private static readonly BlockPos East = Cell.AddCopy(BlockFacing.EAST);

  internal sealed class SentPackets : IClientNetworkChannel {
    public List<object> Sent { get; } = [];

    public string ChannelName => HandAssemblyModSystem.ChannelName;

    public bool Connected => true;

    public IClientNetworkChannel RegisterMessageType(Type type) => this;

    public IClientNetworkChannel RegisterMessageType<T>() => this;

    public IClientNetworkChannel SetMessageHandler<T>(
      NetworkServerMessageHandler<T> handler
    ) => this;

    public void SendPacket<T>(T message) => Sent.Add(message!);

    INetworkChannel INetworkChannel.RegisterMessageType(Type type) => this;

    INetworkChannel INetworkChannel.RegisterMessageType<T>() => this;
  }

  internal sealed class Driver(Scene scene, BlockSelection aim) {
    public Scene Scene { get; } = scene;
    public SentPackets Channel { get; } = new();
    public List<string> Refusals { get; } = [];
    public HandAssemblyControl Control { get; private set; } = null!;
    public List<int> Shown { get; } = [];
    private int _frame;

    public Driver Start() {
      Control = new HandAssemblyControl(
        Channel,
        (code, _) => Refusals.Add(code)
      );
      Control.Refresh(scene.World.World, scene.Player.Player, aim);
      return this;
    }

    public void Hold(double seconds, bool sneak) {
      int frames = (int)Math.Round(seconds * FramesPerSecond);
      double start = Ms(_frame);
      double nextPress = start;
      double nextRefresh = start + RefreshMs;
      for (int i = 0; i < frames; i++, _frame++) {
        double now = Ms(_frame);
        for (; nextRefresh <= now; nextRefresh += RefreshMs)
          Control.Refresh(scene.World.World, scene.Player.Player, aim);
        for (; nextPress <= now; nextPress += RepeatMs)
          Control.Press(scene.World.World, scene.Player.Player, aim, sneak);
        Control.Frame(true);
        Shown.Add(Control.Index);
      }
    }

    public void Up(double seconds) {
      int frames = (int)Math.Round(seconds * FramesPerSecond);
      for (int i = 0; i < frames; i++, _frame++)
        Control.Frame(false);
    }

    public void Click(bool sneak) {
      Hold(1.0 / FramesPerSecond, sneak);
      Up(1.0 / FramesPerSecond);
    }

    private static double Ms(int frame) => frame * 1000.0 / FramesPerSecond;
  }

  private static Scene Joined() {
    var scene = Scene.Standing(["nw", "nes"]);
    scene.Pipe(North, "ns");
    scene.Pipe(East, "we");
    scene.Bolts(10);
    return scene;
  }

  private const string CapIsBoltSpec =
    """{"handAssembly":{"tool":"test:wrench-*","fastener":"test:bolt","perJoint":2,"cap":"test:bolt"}}""";

  private static Scene KeyAimed(string spec) {
    var scene = Scene.Standing(["we"]);
    scene.FixedPipe(Cell, "we", spec);
    scene.Pipe(East, "we");
    scene.Bolts(10);
    scene.Player.Hold(new ItemStack(scene.Bolt, 10));
    return scene;
  }

  // Fails when the fastener in the main hand aimed at an open joint offers no key, or offers one on another end than the nearest arm.
  [Fact]
  public void Refresh_OffersTheKeyForAnOpenJointWithTheFastenerInHand() {
    Scene scene = KeyAimed(
      """{"handAssembly":{"tool":"test:wrench-*","fastener":"test:bolt","perJoint":2,"cap":"test:cap-cast"}}"""
    );
    BlockSelection aim = Scene.Select(Cell, BlockFacing.UP);
    aim.HitPosition = new Vec3d(1, 0.5, 0.5);

    HandAssemblyControl control = new Driver(scene, aim).Start().Control;

    Assert.Equal(Cell, control.KeyAt);
    Assert.Equal(BlockFacing.EAST, control.KeyFace);
    Assert.Null(control.CapAt);
  }

  // Fails when a joint that already holds a record is offered the key again.
  [Fact]
  public void Refresh_OffersNoKeyForAKeyedJoint() {
    Scene scene = KeyAimed(
      """{"handAssembly":{"tool":"test:wrench-*","fastener":"test:bolt","perJoint":2,"cap":"test:cap-cast"}}"""
    );
    scene
      .RecordAt(Cell)
      .SetFastener(BlockFacing.EAST, new ItemStack(scene.Bolt, 2));
    BlockSelection aim = Scene.Select(Cell, BlockFacing.UP);
    aim.HitPosition = new Vec3d(1, 0.5, 0.5);

    HandAssemblyControl control = new Driver(scene, aim).Start().Control;

    Assert.Null(control.KeyAt);
  }

  // Fails when an end with no mating neighbour is offered the key.
  [Fact]
  public void Refresh_OffersNoKeyWhereNothingMates() {
    Scene scene = KeyAimed(
      """{"handAssembly":{"tool":"test:wrench-*","fastener":"test:bolt","perJoint":2,"cap":"test:cap-cast"}}"""
    );
    BlockSelection aim = Scene.Select(Cell, BlockFacing.UP);
    aim.HitPosition = new Vec3d(0, 0.5, 0.5);

    HandAssemblyControl control = new Driver(scene, aim).Start().Control;

    Assert.Null(control.KeyAt);
  }

  // Fails when an item other than the fastener in the main hand is offered the key.
  [Fact]
  public void Refresh_OffersNoKeyForAnItemThatIsNotTheFastener() {
    Scene scene = KeyAimed(
      """{"handAssembly":{"tool":"test:wrench-*","fastener":"test:bolt","perJoint":2,"cap":"test:cap-cast"}}"""
    );
    scene.Player.Hold(new ItemStack(scene.Wrench));
    BlockSelection aim = Scene.Select(Cell, BlockFacing.UP);
    aim.HitPosition = new Vec3d(1, 0.5, 0.5);

    HandAssemblyControl control = new Driver(scene, aim).Start().Control;

    Assert.Null(control.KeyAt);
  }

  // Fails when the key is offered ahead of the cap, so a held item the spec names as both cap and fastener keys instead of capping.
  [Fact]
  public void Refresh_OffersTheCapAheadOfTheKey() {
    Scene scene = KeyAimed(CapIsBoltSpec);
    BlockSelection aim = Scene.Select(Cell, BlockFacing.UP);
    aim.HitPosition = new Vec3d(1, 0.5, 0.5);

    HandAssemblyControl control = new Driver(scene, aim).Start().Control;

    Assert.Equal(Cell, control.CapAt);
    Assert.Null(control.KeyAt);
  }

  // Fails when the HUD does not read the part's own reason for an aim where it filtered every placement.
  [Fact]
  public void Refresh_ReadsThePartsReasonWhenItFilteredEveryPlacement() {
    var scene = Scene.Standing(["we"], refusing: "we", refusalCode: "wall");

    var driver = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    ).Start();

    Assert.Null(driver.Control.Shown);
    Assert.Equal("wall", driver.Control.Refusal);
  }

  // Fails when the part's reason is read for a placement that arms or crossings had already ruled out.
  [Fact]
  public void Refresh_GivesTheArmsReasonWhenArmsRuledEveryPlacementOut() {
    var scene = Scene.Standing(["we"], refusing: "we", refusalCode: "wall");
    scene.Pipe(North, "ns");

    var driver = new Driver(
      scene,
      Scene.Select(North, BlockFacing.SOUTH)
    ).Start();

    Assert.Null(driver.Control.Shown);
    Assert.StartsWith("exlib-handassembly-noanchor|", driver.Control.Refusal);
  }

  // Fails when the offered placement is not read, or an aim with none offered reads as nothing or as fitting.
  [Fact]
  public void Drawn_ReadsTheOfferedPlacementAndTheRefusalShownInItsPlace() {
    Scene scene = Joined();
    HandAssemblyControl control = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    )
      .Start()
      .Control;

    JObject offered = HandAssemblyClient.Drawn(
      control,
      scene.World.World,
      false,
      null,
      null
    )!;

    Assert.Equal("assembly", (string?)offered["projection"]);
    Assert.Equal(
      control.Shown!.Block.Code.ToString(),
      (string?)offered["code"]
    );
    Assert.Equal("fits", (string?)offered["state"]);
    Assert.Equal(
      control.Shown.Arms.Select(arm => arm.Code),
      offered["arms"]!.Select(v => (string)v!)
    );

    scene = Scene.Standing(["we"], refusing: "we", refusalCode: "wall");
    scene.Pipe(North, "ns");
    control = new Driver(scene, Scene.Select(North, BlockFacing.SOUTH))
      .Start()
      .Control;
    JObject none = HandAssemblyClient.Drawn(
      control,
      scene.World.World,
      false,
      null,
      null
    )!;

    Assert.StartsWith("exlib-handassembly-noanchor|", control.Refusal);
    Assert.Equal("arms", control.RefusalFilter);
    Assert.Equal("arms", (string?)none["filter"]);
    Assert.Equal("refused", (string?)none["state"]);
    Assert.False((bool?)none["ghost"]);
    Assert.NotNull(none["line"]);

    scene = Scene.Standing(["we"], refusing: "we", refusalCode: "wall");
    control = new Driver(scene, Scene.Select(Ground, BlockFacing.UP))
      .Start()
      .Control;
    JObject refused = HandAssemblyClient.Drawn(
      control,
      scene.World.World,
      false,
      null,
      null
    )!;

    Assert.Equal("refused", (string?)refused["state"]);
    Assert.False((bool?)refused["ghost"]);
    Assert.NotNull(refused["line"]);
  }

  // Fails when BeginFix no longer sends on the click, so a sneak press with a fix shown sends nothing.
  [Fact]
  public void Press_FixSendsOnTheClick() {
    Scene scene = Joined();
    var driver = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    ).Start();
    AssemblyCandidate shown = driver.Control.Shown!;
    Assert.True(shown.Joints > 0);

    Assert.True(
      driver.Control.Press(
        scene.World.World,
        scene.Player.Player,
        Scene.Select(Ground, BlockFacing.UP),
        sneak: true
      )
    );

    AssemblyFix sent = Assert.IsType<AssemblyFix>(
      Assert.Single(driver.Channel.Sent)
    );
    AssemblyFix arrived = SerializerUtil.Deserialize<AssemblyFix>(
      SerializerUtil.Serialize(sent)
    );
    Assert.Null(
      HandAssemblyServer.Fix(scene.World.World, scene.Player.Player, arrived)
    );
    Assert.Equal(shown.Block, scene.World.World.BlockAccessor.GetBlock(Cell));
    Assert.True(scene.RecordAt(Cell).Fixed);
    Assert.Equal(10 - (shown.Joints * 2), scene.Carried);
    Assert.Empty(driver.Refusals);
  }

  // The press as the client sends it: the click modifier, whatever the body does.
  private static object Sent(Scene scene, BlockSelection aim) {
    var driver = new Driver(scene, aim).Start();
    driver.Control.Press(
      scene.World.World,
      scene.Player.Player,
      aim,
      scene.Player.Entity.Controls.ShiftKey
    );
    return Assert.Single(driver.Channel.Sent);
  }

  private static Scene FixedByShiftKey() {
    Scene scene = Joined();
    scene.Player.Entity.Controls.ShiftKey = true;
    scene.Player.Entity.Controls.Sneak = false;
    var fix = Assert.IsType<AssemblyFix>(
      Sent(scene, Scene.Select(Ground, BlockFacing.UP))
    );
    Assert.Null(
      HandAssemblyServer.Fix(scene.World.World, scene.Player.Player, fix)
    );
    Assert.True(scene.RecordAt(Cell).Fixed);
    scene.Player.Hold(new ItemStack(scene.Wrench));
    return scene;
  }

  // Fails when the fix or the take-off asks for the body's sneak.
  [Fact]
  public void A_pipe_is_fixed_and_taken_off_with_the_click_modifier_alone() {
    Scene scene = FixedByShiftKey();
    var take = Assert.IsType<AssemblyTakeOff>(
      Sent(scene, Scene.Select(Cell, BlockFacing.UP))
    );

    Assert.Null(
      HandAssemblyServer.TakeOff(scene.World.World, scene.Player.Player, take)
    );

    Assert.Equal(0, scene.World.World.BlockAccessor.GetBlock(Cell).Id);
  }

  // Fails when the body's sneak takes a fixed pipe off without the click modifier.
  [Fact]
  public void A_ducking_player_without_the_click_modifier_takes_nothing_off() {
    Scene scene = FixedByShiftKey();
    scene.Player.Entity.Controls.ShiftKey = false;
    scene.Player.Entity.Controls.Sneak = true;

    AssemblyResult? refusal = HandAssemblyServer.TakeOff(
      scene.World.World,
      scene.Player.Player,
      new AssemblyTakeOff {
        X = Cell.X,
        Y = Cell.Y,
        Z = Cell.Z,
      }
    );

    Assert.Equal(HandAssemblyServer.Fixed, refusal?.Code);
    Assert.NotEqual(0, scene.World.World.BlockAccessor.GetBlock(Cell).Id);
  }

  private static readonly BlockPos PrincipalPos = new(70, 16, 64, 0);

  private sealed class TakingPrincipal(bool takes, bool uses = false)
    : Block,
      IFillerInteractionTarget {
    public bool UsesPlainClick(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) => uses;

    public bool TakesHeldBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockPos clickedCell
    ) => takes;

    public bool OnFillerInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) => false;

    public bool OnFillerInteractStep(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) => false;

    public void OnFillerInteractStop(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) { }

    public WorldInteraction[] GetFillerInteractionHelp(
      IWorldAccessor world,
      BlockSelection principalSel,
      IPlayer forPlayer,
      BlockPos clickedCell
    ) => [];
  }

  private static Driver AimingAtAFillerOf(
    Scene scene,
    bool takes,
    bool uses = false
  ) {
    scene.World.Place(
      PrincipalPos,
      TestBlocks.Configure(new TakingPrincipal(takes, uses), "test:taking", 60)
    );
    scene.World.PlaceFiller(East, null, PrincipalPos);
    return new Driver(scene, Scene.Select(East, BlockFacing.UP)).Start();
  }

  // Fails when Refresh offers the held part on a cell whose principal takes the held block: the press is claimed and steps.
  [Fact]
  public void Press_GivesAnUnsneakedClickToAPrincipalThatTakesTheHeldBlock() {
    var scene = Scene.Standing(["ns", "we", "ud"]);
    scene.Bolts(10);
    Driver driver = AimingAtAFillerOf(scene, takes: true);
    int index = driver.Control.Index;

    bool first = driver.Control.Press(
      scene.World.World,
      scene.Player.Player,
      Scene.Select(East, BlockFacing.UP),
      sneak: false
    );
    driver.Up(0.1);
    bool second = driver.Control.Press(
      scene.World.World,
      scene.Player.Player,
      Scene.Select(East, BlockFacing.UP),
      sneak: false
    );

    Assert.False(first);
    Assert.False(second);
    Assert.Empty(driver.Channel.Sent);
    Assert.Null(driver.Control.Part);
    Assert.Null(driver.Control.Shown);
    Assert.Equal(index, driver.Control.Index);
  }

  // Fails when the sneak flag stops guarding the principal's claim: a sneak press on a taking principal sends no fix.
  [Fact]
  public void Press_KeepsTheSneakFixOnATakingPrincipal() {
    var scene = Scene.Standing(["ns", "we", "ud"]);
    scene.Bolts(10);
    scene.Player.Sneaking = true;
    Driver driver = AimingAtAFillerOf(scene, takes: true);

    bool pressed = driver.Control.Press(
      scene.World.World,
      scene.Player.Player,
      Scene.Select(East, BlockFacing.UP),
      sneak: true
    );

    Assert.True(pressed);
    Assert.IsType<AssemblyFix>(Assert.Single(driver.Channel.Sent));
  }

  // Fails when the principal's answer is ignored: a refused held block is still handed to the principal and the press does not step.
  [Fact]
  public void Press_StepsWhenThePrincipalRefusesTheHeldBlock() {
    var scene = Scene.Standing(["ns", "we", "ud"]);
    scene.Bolts(10);
    Driver driver = AimingAtAFillerOf(scene, takes: false);
    int index = driver.Control.Index;

    bool pressed = driver.Control.Press(
      scene.World.World,
      scene.Player.Player,
      Scene.Select(East, BlockFacing.UP),
      sneak: false
    );

    Assert.False(pressed);
    Assert.NotNull(driver.Control.Part);
    Assert.NotEqual(index, driver.Control.Index);
  }

  private static bool PlainPress(Scene scene, Driver driver, BlockPos at) =>
    driver.Control.Press(
      scene.World.World,
      scene.Player.Player,
      Scene.Select(at, BlockFacing.UP),
      sneak: false
    );

  // Fails when LeavesClick is dropped: the part that joins nothing takes the click the principal has a use for.
  [Fact]
  public void Press_LeavesAUsedClickToThePrincipalWherePartJoinsNothing() {
    var scene = Scene.Standing(["ns", "we", "ud"]);
    scene.Bolts(10);
    Driver driver = AimingAtAFillerOf(scene, takes: false, uses: true);

    Assert.False(PlainPress(scene, driver, East));
    Assert.Null(driver.Control.Part);
  }

  // Fails when a use of the block releases the click from a part that joins a neighbour there.
  [Fact]
  public void Press_KeepsAUsedClickWherePartJoins() {
    var scene = Scene.Standing(["ns", "we", "ud"]);
    scene.Bolts(10);
    scene.Pipe(East.UpCopy().NorthCopy(), "ns");
    Driver driver = AimingAtAFillerOf(scene, takes: false, uses: true);

    Assert.True(PlainPress(scene, driver, East));
    Assert.NotNull(driver.Control.Part);
  }

  // A behaviour without its constructor, which reads a loaded blocktype; only its type is asked for here.
  private static BlockBehavior Bare(Type type) =>
    (BlockBehavior)RuntimeHelpers.GetUninitializedObject(type);

  // Fails when a press that joins nothing is swallowed, one that joins is left to the game, or the door, the
  // trapdoor or the container clause is dropped from LeavesClick (the placement is stepped there).
  [Theory]
  [InlineData("door", false, false)]
  [InlineData("door", true, true)]
  [InlineData("trapdoor", false, false)]
  [InlineData("trapdoor", true, true)]
  [InlineData("chest", false, false)]
  [InlineData("chest", true, true)]
  [InlineData("fence", false, true)]
  [InlineData("fence", true, true)]
  [InlineData("rock", false, true)]
  [InlineData("rock", true, true)]
  public void Press_SwallowsAPlainPressOnlyWherePartJoins(
    string kind,
    bool joins,
    bool stepped
  ) {
    var scene = Scene.Standing(["ns", "we", "ud"]);
    scene.Bolts(10);
    if (joins)
      scene.Pipe(East.UpCopy().NorthCopy(), "ns");
    Block block = TestBlocks.Configure(new Block(), "test:" + kind, 61);
    if (kind is "door" or "trapdoor") {
      Type behavior =
        kind == "door"
          ? typeof(BlockBehaviorDoor)
          : typeof(BlockBehaviorTrapDoor);
      block.BlockBehaviors = [Bare(behavior)];
      block.CollectibleBehaviors = [.. block.BlockBehaviors];
    }
    scene.World.Place(
      East,
      block,
      kind == "chest" ? new BlockEntityGenericTypedContainer() : null
    );
    var driver = new Driver(scene, Scene.Select(East, BlockFacing.UP)).Start();
    int index = driver.Control.Index;

    Assert.Equal(joins, PlainPress(scene, driver, East));
    Assert.Equal(stepped, driver.Control.Index != index);
    Assert.Empty(driver.Channel.Sent);
  }

  // Fails when a repeat of a press left to the game is swallowed, or steps again.
  [Fact]
  public void A_held_press_left_to_the_game_stays_the_games_and_steps_once() {
    var scene = Scene.Standing(["ns", "we", "ne"]);
    scene.Bolts(10);
    var driver = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    ).Start();

    Assert.False(PlainPress(scene, driver, Ground));
    Assert.False(PlainPress(scene, driver, Ground));
    Assert.Equal(1, driver.Control.Index);
  }

  // Fails when a client's vanilla placing of a creative player's part places it, or the server's stops doing so.
  [Fact]
  public void A_creative_part_is_placed_by_vanilla_on_the_server_alone() {
    var scene = Scene.Standing(["we"]);
    scene.Player.GameMode = EnumGameMode.Creative;
    var client = Substitute.For<IWorldAccessor>();
    client.Side.Returns(EnumAppSide.Client);
    ItemStack held = scene.Player.ActiveSlot.Itemstack!;

    string refused = "";
    Assert.True(
      HandAssemblyGate.PlacesFirst(
        client,
        scene.Player.Player,
        held,
        Scene.Select(Ground, BlockFacing.UP),
        ref refused,
        out bool onClient
      )
    );
    Assert.False(onClient);
    Assert.Equal("__ignore__", refused);

    string failure = "";
    Assert.True(
      HandAssemblyGate.PlacesFirst(
        scene.World.World,
        scene.Player.Player,
        held,
        Scene.Select(Ground, BlockFacing.UP),
        ref failure,
        out bool onServer
      )
    );
    Assert.True(onServer);
  }

  // Fails when BeginTakeOff no longer sends on the click, so a sneak press with the tool in hand on a fixed piece sends nothing.
  [Fact]
  public void Press_TakeOffSendsOnTheClick() {
    var scene = Scene.Standing(["ns"]);
    scene.Bolts(10);
    Assert.Null(scene.Fix("ns", Ground, BlockFacing.UP));
    scene.Player.Hold(new ItemStack(scene.Wrench));
    scene.Player.Sneaking = true;
    var driver = new Driver(scene, Scene.Select(Cell, BlockFacing.UP)).Start();

    Assert.True(
      driver.Control.Press(
        scene.World.World,
        scene.Player.Player,
        Scene.Select(Cell, BlockFacing.UP),
        sneak: true
      )
    );

    AssemblyTakeOff sent = Assert.IsType<AssemblyTakeOff>(
      Assert.Single(driver.Channel.Sent)
    );
    Assert.Equal((Cell.X, Cell.Y, Cell.Z), (sent.X, sent.Y, sent.Z));
  }

  // Fails when the _pressed check is removed from Press, so each repeat of a held press sends the fix again.
  [Fact]
  public void Press_RepeatOfAHeldPressSendsOnce() {
    Scene scene = Joined();
    var driver = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    ).Start();

    driver.Hold(1.6, sneak: true);

    Assert.IsType<AssemblyFix>(Assert.Single(driver.Channel.Sent));
  }

  // Fails when Frame with the button up does not end the press, so a second click after release sends nothing.
  [Fact]
  public void Press_AfterTheButtonCameUpSendsAgain() {
    Scene scene = Joined();
    var driver = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    ).Start();

    driver.Click(sneak: true);
    driver.Click(sneak: true);

    Assert.Equal(2, driver.Channel.Sent.Count);
  }

  // Fails when a repeat of the held press steps again, or a press after the button came up does not.
  [Fact]
  public void A_held_plain_press_steps_once_and_the_next_press_steps_again() {
    var scene = Scene.Standing(["ns", "we", "ne"]);
    scene.Bolts(10);
    var driver = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    ).Start();
    Assert.Equal(3, driver.Control.Count);
    Assert.Equal(0, driver.Control.Index);

    driver.Hold(1.6, sneak: false);
    Assert.Equal([1], driver.Shown.Distinct());
    driver.Up(0.1);
    driver.Shown.Clear();
    driver.Hold(0.6, sneak: false);

    Assert.Equal([2], driver.Shown.Distinct());
    Assert.Empty(driver.Channel.Sent);
  }

  // Fails when an aim that slips to a joint facing the other way starts at the first placement instead of the
  // shown one turned with the anchor.
  [Fact]
  public void A_slipped_aim_keeps_the_shown_placement_turned_with_the_anchor() {
    var scene = Scene.Standing(["nw", "sw", "ne", "se"]);
    BlockPos west = Cell.AddCopy(BlockFacing.WEST);
    BlockPos farEast = East.AddCopy(BlockFacing.EAST);
    scene.Pipe(west, "we");
    scene.Pipe(farEast, "we");
    scene.Bolts(10);
    BlockSelection onWest = Scene.Select(west, BlockFacing.EAST);
    BlockSelection onFarEast = Scene.Select(farEast, BlockFacing.WEST);
    var control = new HandAssemblyControl(new SentPackets(), (_, _) => { });
    control.Refresh(scene.World.World, scene.Player.Player, onWest);
    Assert.Equal("pipe-nw", control.Shown!.Block.Code.Path);

    control.Refresh(scene.World.World, scene.Player.Player, onFarEast);

    Assert.Equal("pipe-se", control.Shown!.Block.Code.Path);
    Assert.Equal(1, control.Index);
  }

  // Fails when an aim over nothing drops the shown placement, so the return to the cell starts at the first.
  [Fact]
  public void An_aim_over_nothing_keeps_the_shown_placement_for_the_return() {
    var scene = Scene.Standing(["ns", "we", "ne"]);
    scene.Bolts(10);
    BlockSelection aim = Scene.Select(Ground, BlockFacing.UP);
    var control = new HandAssemblyControl(new SentPackets(), (_, _) => { });
    control.Refresh(scene.World.World, scene.Player.Player, aim);
    control.Press(scene.World.World, scene.Player.Player, aim, false);
    control.Release();
    control.Press(scene.World.World, scene.Player.Player, aim, false);
    Assert.Equal(2, control.Index);

    control.Refresh(scene.World.World, scene.Player.Player, null);
    control.Refresh(scene.World.World, scene.Player.Player, null);
    Assert.Null(control.Shown);
    control.Refresh(scene.World.World, scene.Player.Player, aim);

    Assert.Equal(2, control.Index);
  }

  // Fails when the placement kept across an aim over nothing is not turned with the anchor of the joint aimed next.
  [Fact]
  public void An_aim_over_nothing_keeps_the_placement_to_turn_at_the_next_joint() {
    var scene = Scene.Standing(["nw", "sw", "ne", "se"]);
    BlockPos west = Cell.AddCopy(BlockFacing.WEST);
    BlockPos farEast = East.AddCopy(BlockFacing.EAST);
    scene.Pipe(west, "we");
    scene.Pipe(farEast, "we");
    scene.Bolts(10);
    var control = new HandAssemblyControl(new SentPackets(), (_, _) => { });
    control.Refresh(
      scene.World.World,
      scene.Player.Player,
      Scene.Select(west, BlockFacing.EAST)
    );
    Assert.Equal("pipe-nw", control.Shown!.Block.Code.Path);

    control.Refresh(scene.World.World, scene.Player.Player, null);
    control.Refresh(
      scene.World.World,
      scene.Player.Player,
      Scene.Select(farEast, BlockFacing.WEST)
    );

    Assert.Equal("pipe-se", control.Shown!.Block.Code.Path);
  }

  // Fails when a held refused press shows its refusal again on each repeat.
  [Fact]
  public void A_held_refused_press_shows_its_refusal_once() {
    Scene scene = Joined();
    scene.Bolts(1);
    var driver = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    ).Start();
    Assert.True(driver.Control.Short);

    driver.Hold(1.6, sneak: true);

    Assert.Equal([HandAssemblyServer.NeedsFasteners], driver.Refusals);
    Assert.Empty(driver.Channel.Sent);
  }

  // Fails when a press the game keeps is latched, so a repeat that finds a placement is not taken, or a release does not end the press.
  [Fact]
  public void A_press_on_nothing_is_not_latched_and_a_release_ends_a_latched_one() {
    var scene = Scene.Standing(["ns", "we", "ne"]);
    HandAssemblyControl control = new Driver(
      scene,
      Scene.Select(Ground, BlockFacing.UP)
    )
      .Start()
      .Control;
    IWorldAccessor world = scene.World.World;
    BlockSelection aim = Scene.Select(Ground, BlockFacing.UP);

    Assert.False(control.Press(world, scene.Player.Player, null, false));
    Assert.False(control.Press(world, scene.Player.Player, aim, false));
    Assert.Equal(1, control.Index);
    control.Release();
    Assert.False(control.Press(world, scene.Player.Player, aim, false));
    Assert.Equal(2, control.Index);
  }
}
