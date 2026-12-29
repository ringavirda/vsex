using System;
using System.Collections.Generic;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;
using Scene = ExpandedLib.Tests.HandAssemblyFixTests.Scene;

namespace ExpandedLib.Tests;

/// <summary>The padlock and the reinforcement of the game on the acts of hand assembly.</summary>
public class HandAssemblyLockTests {
  private const string Locked = "exlib-handassembly-locked";
  private const string Reinforced = "exlib-handassembly-reinforced";
  private const string Owner = "owner";
  private const string Padlock = "test:padlock";

  private static readonly BlockPos Cell = new(64, 16, 64, 0);
  private static readonly BlockPos Ground = new(64, 15, 64, 0);
  private static readonly BlockPos North = Cell.AddCopy(BlockFacing.NORTH);
  private static readonly BlockPos East = Cell.AddCopy(BlockFacing.EAST);

  // The reinforcement records of one chunk, kept as the game writes them back.
  private sealed class Protection {
    private byte[] _data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement>()
    );

    public Dictionary<int, BlockReinforcement> Records =>
      SerializerUtil.Deserialize<Dictionary<int, BlockReinforcement>>(_data);

    public static Protection Of(
      TestWorld world,
      BlockPos pos,
      bool locked,
      int strength = 3,
      TestPlayer? holder = null,
      int group = 0
    ) {
      world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
      world.StartModSystem<ModSystemBlockReinforcement>();
      world.RegisterItem(Padlock);
      Block block = world.Accessor.GetBlock(pos);
      block.BlockBehaviors =
      [
        .. block.BlockBehaviors,
        new BlockBehaviorLockable(block),
        new BlockBehaviorReinforcable(block),
      ];
      block.CollectibleBehaviors = [.. block.BlockBehaviors];
      var protection = new Protection();
      var records = new Dictionary<int, BlockReinforcement> {
        [(pos.Y % 32 << 16) | (pos.Z % 32 << 8) | (pos.X % 32)] = new() {
          PlayerUID = (holder ?? world.Player(Owner)).Player.PlayerUID,
          GroupUid = group,
          Strength = strength,
          Locked = locked,
          LockedByItemCode = locked ? Padlock : null,
        },
      };
      protection._data = SerializerUtil.Serialize(records);
      IWorldChunk chunk = world.Accessor.GetChunkAtBlockPos(pos);
      chunk.GetModdata("reinforcements").Returns(_ => protection._data);
      // The game reads a record by block position and writes it by chunk coordinates.
      world
        .Accessor.GetChunk(pos.X / 32, pos.Y / 32, pos.Z / 32)
        .When(c => c.SetModdata("reinforcements", Arg.Any<byte[]>()))
        .Do(call => protection._data = call.ArgAt<byte[]>(1));
      return protection;
    }
  }

  private static TestPlayer Act(TestPlayer player, TestWorld world, string who) {
    TestPlayer acting = who == Owner ? world.Player(Owner) : player;
    // The substitute would otherwise answer a membership, and with it the owner's group.
    acting
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    return acting;
  }

  // A fixed pipe at Cell under the owner's record, the named player sneaking at it with the wrench in hand.
  private static (Scene, TestPlayer, Protection) PipeAt(string who, bool locked) {
    Scene scene = Scene.Standing(["ns"]);
    scene.FixedPipe(Cell, "ns");
    Protection protection = Protection.Of(scene.World, Cell, locked);
    TestPlayer player = Act(scene.Player, scene.World, who);
    player.StandAt(Cell, BlockFacing.SOUTH);
    player.GameMode = EnumGameMode.Survival;
    player.Hotbar[3].Itemstack = new ItemStack(scene.Wrench);
    player.Select(3);
    player.Sneaking = true;
    return (scene, player, protection);
  }

  private static AssemblyResult? TakeOff(Scene scene, TestPlayer player) =>
    HandAssemblyServer.TakeOff(
      scene.World.World,
      player.Player,
      new AssemblyTakeOff {
        X = Cell.X,
        Y = Cell.Y,
        Z = Cell.Z,
        HitX = 0.5,
        HitY = 0.5,
        HitZ = 0.5,
      }
    );

  private static int Carried(TestPlayer player, string code) =>
    ExpandedLib.Helpers.ExCarried.Count(player.Player, code);

  #region Taking off

  // Fails when the take-off asks the claim alone: a stranger unscrews a padlocked or reinforced pipe.
  [Theory]
  [InlineData(true, Locked)]
  [InlineData(false, Reinforced)]
  public void A_stranger_does_not_take_a_protected_pipe_off(
    bool locked,
    string refusal
  ) {
    var (scene, player, protection) = PipeAt("stranger", locked);

    AssemblyResult? result = TakeOff(scene, player);

    Assert.Equal(refusal, result?.Code);
    Assert.NotEqual(0, scene.World.GetBlock(Cell).Id);
    Assert.Single(protection.Records);
  }

  // Fails when the take-off leaves the record behind, keeps the padlock or hands one out for a bare
  // reinforcement, and when the owner is refused.
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public void The_owner_takes_the_pipe_off_with_its_record(
    bool locked,
    int padlocks
  ) {
    var (scene, player, protection) = PipeAt(Owner, locked);

    AssemblyResult? result = TakeOff(scene, player);

    Assert.Null(result);
    Assert.Equal(0, scene.World.GetBlock(Cell).Id);
    Assert.Empty(protection.Records);
    Assert.Equal(padlocks, Carried(player, Padlock));
  }

  // Fails when an unprotected piece is barred by the lock of the piece beside it.
  [Fact]
  public void A_stranger_takes_a_plain_pipe_off_beside_a_locked_one() {
    Scene scene = Scene.Standing(["ns"]);
    scene.FixedPipe(Cell, "ns");
    scene.FixedPipe(North, "ns");
    Protection.Of(scene.World, North, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    player.Hotbar[3].Itemstack = new ItemStack(scene.Wrench);
    player.Select(3);
    player.Sneaking = true;

    Assert.Null(TakeOff(scene, player));

    Assert.Equal(0, scene.World.GetBlock(Cell).Id);
  }

  // Fails when a reinforcement with no strength left still holds the piece.
  [Fact]
  public void A_stranger_takes_off_a_pipe_whose_reinforcement_is_spent() {
    var scene = Scene.Standing(["ns"]);
    scene.FixedPipe(Cell, "ns");
    Protection.Of(scene.World, Cell, locked: false, strength: 0);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    player.Hotbar[3].Itemstack = new ItemStack(scene.Wrench);
    player.Select(3);
    player.Sneaking = true;

    Assert.Null(TakeOff(scene, player));

    Assert.Equal(0, scene.World.GetBlock(Cell).Id);
  }

  // Fails when an act through a filler cell asks the filler and not the principal behind it.
  [Fact]
  public void A_lock_holds_through_a_filler_cell() {
    var scene = new HandFitTakeOffTests.TakeOffScene();
    Protection.Of(scene.World, Cell, locked: true);
    scene.World.PlaceFiller(East, null, Cell);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");

    AssemblyResult? result = HandAssemblyServer.Fit(
      scene.World.World,
      player.Player,
      new AssemblyFit {
        X = East.X,
        Y = East.Y,
        Z = East.Z,
        Slot = player.ActiveNumber,
        ItemCode = scene.Shaft.Code.ToString(),
      }
    );

    Assert.Equal(Locked, result?.Code);
  }

  // Fails when a fitted part comes off a locked piece for a stranger, or the owner's take-off of the part
  // strips the piece's record.
  [Theory]
  [InlineData("stranger", Locked)]
  [InlineData(Owner, null)]
  public void A_fitted_part_comes_off_a_locked_piece_for_the_owner_alone(
    string who,
    string? refusal
  ) {
    var scene = HandFitTakeOffTests.TakeOffScene.Fitted();
    Protection protection = Protection.Of(scene.World, Cell, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, who);
    player.StandAt(Cell, BlockFacing.SOUTH);
    player.GameMode = EnumGameMode.Survival;
    player.Hotbar[3].Itemstack = new ItemStack(scene.Wrench);
    player.Select(3);
    player.Sneaking = true;

    AssemblyResult? result = HandAssemblyServer.TakeOff(
      scene.World.World,
      player.Player,
      new AssemblyTakeOff {
        X = Cell.X,
        Y = Cell.Y,
        Z = Cell.Z,
        HitX = 0.5,
        HitY = 0.5,
        HitZ = 0.5,
      }
    );

    Assert.Equal(refusal, result?.Code);
    Assert.Equal(refusal != null, scene.Post.Fitted);
    Assert.Single(protection.Records);
    Assert.Equal(0, Carried(player, Padlock));
  }

  // Fails when a part is fitted onto a stranger's locked piece.
  [Fact]
  public void A_stranger_fits_nothing_onto_a_locked_piece() {
    var scene = new HandFitTakeOffTests.TakeOffScene();
    Protection.Of(scene.World, Cell, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");

    AssemblyResult? result = HandAssemblyServer.Fit(
      scene.World.World,
      player.Player,
      new AssemblyFit {
        X = Cell.X,
        Y = Cell.Y,
        Z = Cell.Z,
        Slot = player.ActiveNumber,
        ItemCode = scene.Shaft.Code.ToString(),
      }
    );

    Assert.Equal(Locked, result?.Code);
    Assert.False(scene.Post.Fitted);
  }

  #endregion

  #region Caps

  private static (Scene, TestPlayer, BEBehaviorAssembled) CappedAt(
    string who,
    bool locked
  ) {
    Scene scene = Scene.Standing(["ns"]);
    BEBehaviorAssembled record = scene.CappedPipe(
      Cell,
      "ns",
      BlockFacing.NORTH
    );
    scene.World.RegisterNetwork("test", sys => new StubNetwork(sys));
    Protection.Of(scene.World, Cell, locked);
    TestPlayer player = Act(scene.Player, scene.World, who);
    player.StandAt(Cell, BlockFacing.SOUTH);
    player.GameMode = EnumGameMode.Survival;
    player.Hotbar[3].Itemstack = new ItemStack(scene.Wrench);
    player.Select(3);
    return (scene, player, record);
  }

  // Fails when the wrench takes a cap off a stranger's protected piece, or refuses the owner.
  [Theory]
  [InlineData("stranger", true, Locked)]
  [InlineData("stranger", false, Reinforced)]
  [InlineData(Owner, true, null)]
  public void A_cap_comes_off_a_protected_piece_for_the_owner_alone(
    string who,
    bool locked,
    string? refusal
  ) {
    var (scene, player, record) = CappedAt(who, locked);

    AssemblyResult? result = HandAssemblyServer.Cap(
      scene.World.World,
      player.Player,
      Cell,
      new Vec3d(0.5, 0.5, 0.0)
    );

    Assert.Equal(refusal, result?.Code);
    Assert.Equal(refusal != null, record.CapAt(BlockFacing.NORTH) != null);
  }

  // Fails when a cap goes onto a locked piece, or a bare reinforcement, which only holds against removal,
  // bars the fit.
  [Theory]
  [InlineData(true, Locked)]
  [InlineData(false, null)]
  public void A_stranger_fits_a_cap_only_where_no_padlock_is(
    bool locked,
    string? refusal
  ) {
    Scene scene = Scene.Standing(["ns"]);
    BEBehaviorAssembled record = scene.FixedPipe(Cell, "ns");
    scene.World.RegisterNetwork("test", sys => new StubNetwork(sys));
    Protection.Of(scene.World, Cell, locked);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    player.Hold(new ItemStack(scene.CapItem));
    scene.Bolts(10);

    AssemblyResult? result = HandAssemblyServer.FitCap(
      scene.World.World,
      player.Player,
      new AssemblyCap {
        X = Cell.X,
        Y = Cell.Y,
        Z = Cell.Z,
        Face = BlockFacing.NORTH.Index,
        Slot = player.ActiveNumber,
        CapCode = scene.CapItem.Code.ToString(),
      }
    );

    Assert.Equal(refusal, result?.Code);
    Assert.Equal(refusal == null, record.CapAt(BlockFacing.NORTH) != null);
  }

  #endregion

  #region Keys and new parts

  // Fails when a key goes into a locked piece (the first row) or into the joint toward a locked one (the second).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void A_stranger_keys_no_joint_of_a_locked_piece(int locked) {
    Scene scene = Scene.Standing(["ns"]);
    BEBehaviorAssembled record = scene.FixedPipe(Cell, "ns");
    scene.FixedPipe(North, "ns");
    Protection.Of(scene.World, locked == 0 ? Cell : North, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    player.Hold(new ItemStack(scene.Bolt, 10));

    AssemblyResult? result = HandAssemblyServer.Key(
      scene.World.World,
      player.Player,
      Cell,
      BlockFacing.NORTH
    );

    Assert.Equal(Locked, result?.Code);
    Assert.Null(record.FastenerAt(BlockFacing.NORTH));
  }

  // Fails when a new part is joined to a stranger's locked piece.
  [Fact]
  public void A_stranger_joins_no_new_pipe_to_a_locked_one() {
    Scene scene = Scene.Standing(["ns"]);
    scene.FixedPipe(North, "ns");
    Protection.Of(scene.World, North, locked: true);
    Act(scene.Player, scene.World, "stranger");
    scene.Bolts(10);

    AssemblyResult? result = scene.Fix("ns", North, BlockFacing.SOUTH);

    Assert.Equal(Locked, result?.Code);
    scene.AssertNothingTaken(10);
  }

  // Fails when the gate asks a stranger for a tool to join a locked piece.
  [Fact]
  public void The_gate_says_nothing_to_a_stranger_joining_a_locked_pipe() {
    Scene scene = Scene.Standing(["ns"]);
    scene.FixedPipe(North, "ns");
    Protection.Of(scene.World, North, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    player.GameMode = EnumGameMode.Survival;
    player.HoldOffHand(null);
    string code = "";

    scene
      .Part("ns")
      .TryPlaceBlock(
        scene.World.World,
        player.Player,
        new ItemStack(scene.Part("ns")),
        Aim(North, BlockFacing.SOUTH),
        ref code
      );

    Assert.DoesNotContain(
      player.ServerPlayer!.ReceivedCalls(),
      call => call.GetMethodInfo().Name == "SendIngameError"
    );
  }

  // Fails when a locked piece the new part does not join bars the fix.
  [Fact]
  public void A_stranger_lays_a_pipe_beside_a_locked_one_it_does_not_join() {
    Scene scene = Scene.Standing(["ns"]);
    scene.FixedPipe(East, "ns");
    Protection.Of(scene.World, East, locked: true);
    Act(scene.Player, scene.World, "stranger");
    scene.Bolts(10);

    Assert.Null(scene.Fix("ns", Ground, BlockFacing.UP));
  }

  #endregion

  #region The wrench on a weeping joint

  // Fails when the wrench re-makes a joint before the padlock is asked, or the refused stranger is told nothing.
  [Theory]
  [InlineData("stranger", false)]
  [InlineData(Owner, true)]
  public void The_wrench_works_a_locked_joint_for_the_owner_alone(
    string who,
    bool remade
  ) {
    var (scene, player, _) = CappedAt(who, locked: true);
    player.Sneaking = false;
    var pipe = (HandAssemblyFixTests.AsmPipe)scene.World.GetBlock(Cell);

    pipe.Rotate(
      player.Entity,
      new BlockSelection {
        Position = Cell.Copy(),
        HitPosition = new Vec3d(0.5, 0.5, 0.0),
      },
      1
    );

    Assert.Equal(remade, pipe.Remade);
    ((IServerPlayer)player.Player)
      .Received(remade ? 0 : 1)
      .SendIngameError(Locked, Arg.Any<string>(), Arg.Any<object[]>());
  }

  // Fails when the wrench turns an unfixed node before the padlock is asked, or a refused stranger is not told once
  // (mutants: the padlock not asked; told on every click; the sneak term or the direction term dropped).
  [Theory]
  [InlineData("stranger", false, -1, false, 0)]
  [InlineData("stranger", true, -1, false, 1)]
  [InlineData("stranger", false, 1, false, 1)]
  [InlineData(Owner, false, -1, true, 0)]
  [InlineData("member", false, 1, true, 0)]
  public void The_wrench_turns_a_locked_node_for_its_owner_and_group_only(
    string who,
    bool sneak,
    int dir,
    bool turned,
    int told
  ) {
    var (world, player) = NodeAt(who, locked: true);
    player.Sneaking = sneak;

    Turn(world, player, dir);

    Assert.Equal(!turned, world.GetBlock(Cell).Code.Path == "node-ns");
    ((IServerPlayer)player.Player)
      .Received(told)
      .SendIngameError(Locked, Arg.Any<string>(), Arg.Any<object[]>());
  }

  // Fails when another player's reinforcement without a padlock holds the wrench (mutant: asked with takes).
  [Fact]
  public void The_wrench_turns_a_reinforced_node_for_a_stranger() {
    var (world, player) = NodeAt("stranger", locked: false);

    Turn(world, player, -1);

    Assert.NotEqual("node-ns", world.GetBlock(Cell).Code.Path);
  }

  // An unfixed node of three axes at Cell under the owner's record, shared with group 7.
  private static (TestWorld, TestPlayer) NodeAt(string who, bool locked) {
    string[] axes = ["ns", "we", "ud"];
    var world = new TestWorld();
    world.RegisterNetwork("test", sys => new StubNetwork(sys));
    TestNetworkBlock[] family = TestNetworkBlock.Family(
      "test",
      "test:node",
      "Axis",
      axes
    );
    foreach (TestNetworkBlock block in family)
      world.Register(block);
    var entity = new OrientableNode {
      Orientation = "ns",
      PossibleOrientations = axes,
    };
    world.Place(Cell, family[0], entity);
    world.Initialize(entity);
    Protection.Of(world, Cell, locked, group: 7);
    TestPlayer player = Act(world.Player(who), world, who);
    if (who == "member")
      player.Player.GetGroup(7).Returns(new PlayerGroupMembership());
    return (world, player);
  }

  private static void Turn(TestWorld world, TestPlayer player, int dir) =>
    ((TestNetworkBlock)world.GetBlock(Cell)).Rotate(
      player.Entity,
      new BlockSelection { Position = Cell.Copy(), Face = BlockFacing.UP },
      dir
    );

  // Fails when the locked code is worded from a line of its own and not the game's.
  [Fact]
  public void The_locked_line_is_the_games() {
    TestLang.Init();

    Assert.Equal(
      Lang.Get("game:ingameerror-locked"),
      HandAssemblyServer.Line(null, Locked)
    );
  }

  #endregion

  #region The client

  private static HandAssemblyControl Control(
    List<string> refusals,
    out HandAssemblyControlTests.SentPackets sent
  ) {
    sent = new HandAssemblyControlTests.SentPackets();
    return new HandAssemblyControl(sent, (code, _) => refusals.Add(code));
  }

  private static BlockSelection Aim(BlockPos pos, BlockFacing face) =>
    new() {
      Position = pos.Copy(),
      Face = face,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

  // Fails when a placement that would join a locked pipe is still previewed to a stranger, or withheld from the
  // owner.
  [Theory]
  [InlineData("stranger", false)]
  [InlineData(Owner, true)]
  public void A_placement_joining_a_locked_pipe_is_offered_to_the_owner_alone(
    string who,
    bool offered
  ) {
    Scene scene = Scene.Standing(["ns"]);
    scene.FixedPipe(North, "ns");
    Protection.Of(scene.World, North, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, who);
    player.StandAt(Cell, BlockFacing.SOUTH);
    player.GameMode = EnumGameMode.Survival;
    player.Hold(new ItemStack(scene.Part("ns")));
    HandAssemblyControl control = Control([], out _);

    control.Refresh(
      scene.World.World,
      player.Player,
      Aim(North, BlockFacing.SOUTH)
    );

    Assert.Equal(offered, control.Shown != null);
    Assert.Equal(offered ? null : Locked, control.Refusal);
    Assert.Equal(offered ? null : "lock", control.RefusalFilter);
  }

  // Fails when the client previews a take-off the server would refuse, or sends it, or shows no line.
  [Theory]
  [InlineData(true, Locked)]
  [InlineData(false, Reinforced)]
  public void A_barred_take_off_is_refused_on_the_client(
    bool locked,
    string refusal
  ) {
    var (scene, player, _) = PipeAt("stranger", locked);
    var refusals = new List<string>();
    HandAssemblyControl control = Control(refusals, out var sent);
    BlockSelection aim = Aim(Cell, BlockFacing.UP);
    control.Refresh(scene.World.World, player.Player, aim);

    Assert.Null(
      control.TakeOffLine(scene.World.World, player.Player, (key, _) => key)
    );
    Assert.True(
      control.Press(scene.World.World, player.Player, aim, sneak: true)
    );

    Assert.Equal([refusal], refusals);
    Assert.Empty(sent.Sent);
  }

  // Fails when the client offers a cap on a locked piece.
  [Fact]
  public void A_cap_on_a_locked_piece_is_refused_on_the_client() {
    Scene scene = Scene.Standing(["ns"]);
    scene.FixedPipe(Cell, "ns");
    Protection.Of(scene.World, Cell, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    player.Hold(new ItemStack(scene.CapItem));
    HandAssemblyControl control = Control([], out _);

    control.Refresh(
      scene.World.World,
      player.Player,
      Aim(Cell, BlockFacing.UP)
    );

    Assert.Equal(Locked, control.CapRefusal);
  }

  // Fails when the client offers a fit onto a locked piece.
  [Fact]
  public void A_fit_onto_a_locked_piece_is_refused_on_the_client() {
    var scene = new HandFitTakeOffTests.TakeOffScene();
    Protection.Of(scene.World, Cell, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    HandAssemblyControl control = Control([], out _);

    control.Refresh(
      scene.World.World,
      player.Player,
      Aim(Cell, BlockFacing.UP)
    );

    Assert.Equal(Locked, control.FitRefusal);
  }

  // Fails when the client sends the take-off of a fitted part on a locked piece, or shows the lock line to a
  // player without the tool the part comes off with.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_fitted_part_of_a_locked_piece_is_refused_on_the_client_with_its_tool(
    bool tool
  ) {
    var scene = HandFitTakeOffTests.TakeOffScene.Fitted();
    Protection.Of(scene.World, Cell, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    player.Hotbar[3].Itemstack = tool ? new ItemStack(scene.Wrench) : null;
    player.Select(3);
    var refusals = new List<string>();
    HandAssemblyControl control = Control(refusals, out var sent);
    BlockSelection aim = Aim(Cell, BlockFacing.UP);
    control.Refresh(scene.World.World, player.Player, aim);

    bool claimed = control.Press(
      scene.World.World,
      player.Player,
      aim,
      sneak: true
    );

    Assert.Equal(tool, claimed);
    Assert.Equal(tool ? [Locked] : [], refusals);
    Assert.Empty(sent.Sent);
  }

  // Fails when the client offers a key into a locked piece or toward one, or the press says nothing.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void A_key_at_a_locked_joint_is_refused_on_the_press(int locked) {
    Scene scene = Scene.Standing(["ns"]);
    scene.FixedPipe(Cell, "ns");
    scene.FixedPipe(North, "ns");
    Protection.Of(scene.World, locked == 0 ? Cell : North, locked: true);
    TestPlayer player = Act(scene.Player, scene.World, "stranger");
    player.Hold(new ItemStack(scene.Bolt, 10));
    var refusals = new List<string>();
    HandAssemblyControl control = Control(refusals, out var sent);
    BlockSelection aim = Aim(Cell, BlockFacing.NORTH);
    aim.HitPosition = new Vec3d(0.5, 0.5, 0.0);

    bool claimed = control.Press(
      scene.World.World,
      player.Player,
      aim,
      sneak: true
    );

    Assert.True(claimed);
    Assert.Null(control.KeyAt);
    Assert.Equal([Locked], refusals);
    Assert.Empty(sent.Sent);
  }

  // An act of hand assembly ready for the press, and the cell whose record is under test.
  private sealed record Ready(
    TestWorld World,
    TestPlayer Player,
    BlockSelection Aim,
    BlockPos Guarded
  );

  private static Ready Set(string act) {
    if (act is "takefit" or "fit") {
      HandFitTakeOffTests.TakeOffScene post =
        act == "fit" ? new() : HandFitTakeOffTests.TakeOffScene.Fitted();
      if (act == "takefit") {
        post.Player.Hotbar[3].Itemstack = new ItemStack(post.Wrench);
        post.Player.Select(3);
      }
      return new(post.World, post.Player, Aim(Cell, BlockFacing.UP), Cell);
    }
    if (act is "cellfit" or "cellacross") {
      var cell = HandFitCellTests.CellScene.Standing();
      if (act == "cellfit")
        return new(cell.World, cell.Player, cell.Aim, Cell);
      BlockPos beyond = Cell.DownCopy();
      cell.Post.Further = [beyond];
      return new(cell.World, cell.Player, cell.Aim, beyond);
    }

    Scene scene = Scene.Standing(["ns"]);
    scene.World.RegisterNetwork("test", sys => new StubNetwork(sys));
    scene.Bolts(10);
    TestPlayer player = scene.Player;
    BlockSelection aim = Aim(Cell, BlockFacing.NORTH);
    aim.HitPosition = new Vec3d(0.5, 0.5, 0.0);
    if (act == "fix") {
      scene.FixedPipe(North, "ns");
      player.Hold(new ItemStack(scene.Part("ns")));
      return new(scene.World, player, Aim(North, BlockFacing.SOUTH), North);
    }
    scene.FixedPipe(Cell, "ns");
    if (act == "takeoff") {
      player.Hotbar[3].Itemstack = new ItemStack(scene.Wrench);
      player.Select(3);
    } else if (act == "cap")
      player.Hold(new ItemStack(scene.CapItem));
    else {
      scene.FixedPipe(North, "ns");
      player.Hold(new ItemStack(scene.Bolt, 10));
    }
    return new(scene.World, player, aim, act == "keyacross" ? North : Cell);
  }

  private static (List<string> Refusals, List<object> Sent) Pressed(Ready ready) {
    var refusals = new List<string>();
    HandAssemblyControl control = Control(refusals, out var sent);
    ready.Player.Sneaking = true;
    for (int repeat = 0; repeat < 3; repeat++) {
      control.Press(
        ready.World.World,
        ready.Player.Player,
        ready.Aim,
        sneak: true
      );
      control.Frame(true);
    }
    return (refusals, sent.Sent);
  }

  private static AssemblyResult? Serve(Ready ready, object packet) {
    IWorldAccessor world = ready.World.World;
    IPlayer player = ready.Player.Player;
    return packet switch {
      AssemblyFix fix => HandAssemblyServer.Fix(world, player, fix),
      AssemblyTakeOff take => HandAssemblyServer.TakeOff(world, player, take),
      AssemblyCap cap => HandAssemblyServer.FitCap(world, player, cap),
      AssemblyFit fit => HandAssemblyServer.Fit(world, player, fit),
      AssemblyKey key => HandAssemblyServer.Key(
        world,
        player,
        new BlockPos(key.X, key.Y, key.Z, key.Dimension),
        BlockFacing.ALLFACES[key.Face]
      ),
      _ => throw new ArgumentException(packet.GetType().Name),
    };
  }

  public static TheoryData<string, string, bool, string?> Acts() {
    var rows = new TheoryData<string, string, bool, string?>();
    foreach (
      (string act, bool takes) in new[]
      {
        ("fix", false),
        ("takeoff", true),
        ("takefit", true),
        ("cap", false),
        ("fit", false),
        ("cellfit", false),
        ("cellacross", false),
        ("key", false),
        ("keyacross", false),
      }
    ) {
      rows.Add(act, "stranger", true, Locked);
      rows.Add(act, "stranger", false, takes ? Reinforced : null);
      rows.Add(act, Owner, true, null);
    }
    return rows;
  }

  // Fails when the client and the server answer an act apart: the client offers what the server refuses or
  // withholds what it serves, says its line more than once in a press, or sends what it refused.
  [Theory]
  [MemberData(nameof(Acts))]
  public void Client_and_server_answer_an_act_alike(
    string act,
    string who,
    bool locked,
    string? refusal
  ) {
    object packet = Assert.Single(Pressed(Set(act)).Sent);
    Ready ready = Set(act);
    TestPlayer acting = Act(ready.Player, ready.World, "stranger");
    Protection.Of(
      ready.World,
      ready.Guarded,
      locked,
      holder: who == Owner ? acting : null
    );

    var (refusals, sent) = Pressed(ready);

    Assert.Equal(refusal == null ? [] : [refusal], refusals);
    Assert.Equal(refusal == null ? 1 : 0, sent.Count);
    Assert.Equal(refusal, Serve(ready, packet)?.Code);
  }

  #endregion
}
