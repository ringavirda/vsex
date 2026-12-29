using System;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A right button held on a machine does its act once, on the server and on the client, and a press after the
/// release acts again.</summary>
[Collection(IiexWorldCollection.Name)]
public class HeldActTests(
  IiexWorld shared,
  WorkbenchSequenceTests.BenchWorld benches
) : IClassFixture<IiexWorld>, IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const float TickSeconds = 0.05f;
  private const float HoldSeconds = 3f;
  private const EnumAppSide Server = EnumAppSide.Server;
  private const EnumAppSide Client = EnumAppSide.Client;

  /// <summary>Holds the right button on a control as the game does: the start again
  /// <see cref="TestPlayer.RestartSeconds"/> after a step has declined, then the release, which on the server runs the
  /// stop alone.</summary>
  /// <param name="side">The side the world answers while the button is down; the server's again after it.</param>
  /// <param name="tick">Run after each step with the seconds held, or null.</param>
  /// <returns>How many times the block was started.</returns>
  internal static int Hold(
    TestWorld world,
    TestPlayer player,
    BlockSelection aim,
    EnumAppSide side = Server,
    bool sneak = false,
    float seconds = HoldSeconds,
    Action<float>? tick = null
  ) {
    IWorldAccessor accessor = world.World;
    Block At() => world.Accessor.GetBlock(aim.Position);
    EntityControls controls = player.Entity.Controls;
    bool Down() => controls.HandUse == EnumHandInteract.BlockInteract;
    void Stop(float used) {
      controls.HandUse = EnumHandInteract.None;
      At().OnBlockInteractStop(used, accessor, player.Player, aim);
    }
    player.Player.CurrentBlockSelection.Returns(aim);
    player.Sneaking = sneak;
    accessor.Side.Returns(side);
    world.Api.Side.Returns(side);
    int starts = 0;
    float begun = 0f;
    try {
      for (int i = 0; i * TickSeconds <= seconds + 1e-4f; i++) {
        float now = i * TickSeconds;
        if (Down()) {
          if (
            !At().OnBlockInteractStep(now - begun, accessor, player.Player, aim)
          )
            Stop(now - begun);
        } else if (
            starts == 0
            || now - begun >= TestPlayer.RestartSeconds - 1e-4f
          ) {
          starts++;
          begun = now;
          if (At().OnBlockInteractStart(accessor, player.Player, aim))
            controls.HandUse = EnumHandInteract.BlockInteract;
        }
        tick?.Invoke(now);
      }
      if (
        Down()
        && (
          side == Server
          || At()
            .OnBlockInteractCancel(
              seconds - begun,
              accessor,
              player.Player,
              aim,
              EnumItemUseCancelReason.ReleasedMouse
            )
        )
      )
        Stop(seconds - begun);
      return starts;
    } finally {
      accessor.Side.Returns(Server);
      world.Api.Side.Returns(Server);
      controls.HandUse = EnumHandInteract.None;
      player.Sneaking = false;
    }
  }

  private static BlockSelection On(BlockPos pos, string? control = null) =>
    new() { Position = pos.Copy(), SelectionBoxId = control };

  private static bool Spent(TestPlayer player, BlockPos principal) =>
    ControlPress.Holds(player.Player, principal);

  #region Lathe and drilling press

  // Fails when a stop without a cancel leaves the press spent (mutant: ControlPress.End dropped from
  // BlockLathe.OnFillerInteractStop).
  [Fact]
  public void A_turret_held_after_a_mount_on_the_lathes_own_cell_feeds() {
    var rig = new LatheStationTests(shared);
    LatheStationTests.Stand s = rig.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    ItemStack blank = rig.Stack("test:blank");
    s.Lathe.SetFor = s.Lathe.PoseKey("test:blank");
    TestPlayer player = rig.Player(blank);

    Assert.Equal(
      1,
      Hold(rig.World, player, LatheStationTests.Aim(s, BlockLathe.ChuckControl))
    );
    Assert.Equal("test:blank", LatheStationTests.Piece(s));
    Assert.False(Spent(player, s.Pos));
    rig.Turn(s);
    rig.WindIn(s);

    bool fed = false;
    Hold(
      rig.World,
      player,
      LatheStationTests.Aim(s, BlockLathe.TurretControl),
      tick: _ => {
        rig.World.FireBlockEntityTicks(TickSeconds);
        fed = s.Lathe.IsRunning;
      }
    );

    Assert.True(fed);
    Assert.True(s.Lathe.Progress > 0d);
    Assert.False(s.Lathe.IsRunning);
  }

  // Fails when a stop without a cancel leaves the press spent (mutant: ControlPress.End dropped from
  // BlockDrillingPress.OnFillerInteractStop).
  [Fact]
  public void A_lever_held_after_a_mount_on_the_drilling_presses_own_cell_feeds() {
    var rig = new DrillPressStationTests(shared);
    DrillPressStationTests.Stand s = rig.Stood();
    TestPlayer player = rig.Player(rig.Stack(DrillPressStationTests.Blank));

    Assert.Equal(
      1,
      Hold(
        rig.World,
        player,
        DrillPressStationTests.Aim(s, BlockDrillingPress.BedControl)
      )
    );
    Assert.Equal(DrillPressStationTests.Blank, DrillPressStationTests.Piece(s));
    Assert.False(Spent(player, s.Pos));
    rig.Turn(s);

    bool fed = false;
    Hold(
      rig.World,
      player,
      DrillPressStationTests.Aim(s, BlockDrillingPress.HoldControl),
      tick: _ => {
        rig.World.FireBlockEntityTicks(TickSeconds);
        fed = s.Press.IsRunning;
      }
    );

    Assert.True(fed);
    Assert.True(s.Press.Progress > 0d);
    Assert.False(s.Press.IsRunning);
  }

  // Fails when a set or a mount at the tailstock leaves the press unspent (mutant: ControlPress.Take dropped from
  // UseTailstock): the held button sets, mounts and feeds in one press.
  [Fact]
  public void A_held_tailstock_sets_then_mounts_a_press_each_and_does_not_cut() {
    var rig = new LatheStationTests(shared);
    LatheStationTests.Stand s = rig.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    rig.Turn(s);
    TestPlayer player = rig.Player(rig.Stack("test:blank"));
    BlockSelection aim = LatheStationTests.Aim(s, BlockLathe.TailstockControl);
    bool cut = false;
    int Press(EnumAppSide side = Server) =>
      Hold(
        rig.World,
        player,
        aim,
        side,
        tick: _ => {
          rig.World.FireBlockEntityTicks(TickSeconds);
          cut |= s.Lathe.IsRunning;
        }
      );

    Assert.Equal(1, Press(Client));
    Assert.Equal(1, Press());
    Assert.NotNull(s.Lathe.SetFor);
    Assert.Null(LatheStationTests.Piece(s));

    aim = LatheStationTests.Aim(s, BlockLathe.TailstockControl);
    Assert.Equal(1, Press());
    Assert.Equal("test:blank", LatheStationTests.Piece(s));
    Assert.True(player.ActiveSlot.Empty);
    Assert.False(cut);
    Assert.Equal(0d, s.Lathe.Progress);
  }

  #endregion

  #region Sand

  private static int Pressed(CastingCellScenes scenes) =>
    (int)ReflectionHelpers.GetField(scenes.Cell, "_pressed")!;

  // Fails when a flask leaves its press unspent or lets the hold go (mutants: ControlPress.Take dropped from
  // BlockEntitySandStation.Imprint or Press; the small flask's Holds, and its End).
  [Theory]
  [InlineData("smallflask")]
  [InlineData("floorflask")]
  [InlineData("longflask")]
  public void A_held_pattern_is_pressed_once_into_a_flask(string flask) {
    CastingCellScenes scenes = flask switch {
      "floorflask" => CastingCellScenes.RammedFullFloorFlask(),
      "longflask" => CastingCellScenes.RammedFullLongFlask(),
      _ => CastingCellScenes.RammedFull(),
    };
    TestPlayer player = scenes.World.Player();
    player.Hold(scenes.PatternStack("x", flask, outputQuantity: 3));
    BlockSelection aim = On(scenes.Cell.Pos);

    Assert.Equal(1, Hold(scenes.World, player, aim, Client));
    for (int press = 1; press <= 3; press++) {
      Assert.Equal(1, Hold(scenes.World, player, aim));
      Assert.Equal(press, Pressed(scenes));
      Assert.False(Spent(player, scenes.Cell.Pos));
    }
  }

  // Fails when ramming or the shake-out leaves the press unspent (mutant: ControlPress.Take dropped from
  // BlockEntitySandStation.RamSand or Harvest).
  [Theory]
  [InlineData(Server)]
  [InlineData(Client)]
  public void Sand_held_at_a_flask_and_an_empty_hand_at_a_casting_act_once(
    EnumAppSide side
  ) {
    CastingCellScenes empty = CastingCellScenes.Empty();
    TestPlayer player = empty.World.Player();
    player.Hold(empty.SandStack());
    Assert.Equal(1, Hold(empty.World, player, On(empty.Cell.Pos), side));

    CastingCellScenes cast = CastingCellScenes.RammedFull();
    Assert.True(cast.Interact(cast.PatternStack("x")));
    cast.PourUntilFull(1450f).CoolToHardened();
    player = cast.World.Player();
    Assert.Equal(1, Hold(cast.World, player, On(cast.Cell.Pos), side));
  }

  // Fails when the bed leaves its press unspent (mutant: ControlPress.Take dropped from BlockSandCastingBed.Slot): a
  // carved row is refused under the held button, and a harvested one is carved.
  [Fact]
  public void A_held_row_of_the_casting_bed_is_carved_or_harvested_once() {
    SandBedControlTests.Rig rig = SandBedControlTests.Stand();
    BlockPos principal = SandBedBoxesTests.Origin;
    BlockSelection aim = On(principal, "row1");
    var row = new BedSlot(1);

    Assert.Equal(1, Hold(rig.World, rig.Player, aim, Client));
    Assert.Equal(1, Hold(rig.World, rig.Player, aim));
    Assert.Equal(BedSlotState.Mold, rig.Bed.StateOf(row));
    rig.Player.ServerPlayer!.DidNotReceive()
      .SendIngameError(
        "iiex-castingbed-alreadycarved",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );

    rig.World.GetBlockEntity(rig.Bed.HomeOf(row)!)!
      .GetBehavior<BEBehaviorMoltenCell>()!
      .PushMetalRaw(
        100,
        BlockEntitySandCastingBed.PigIronCode,
        20f,
        rig.World.World
      );
    Assert.Equal(1, Hold(rig.World, rig.Player, aim));
    Assert.Equal(BedSlotState.Sand, rig.Bed.StateOf(row));

    Assert.Equal(1, Hold(rig.World, rig.Player, aim));
    Assert.Equal(BedSlotState.Mold, rig.Bed.StateOf(row));
  }

  #endregion

  #region Benches and helve

  // Fails when the bench's die click leaves the press unspent (mutants: ControlPress.Take dropped from FitDie, and from
  // TakeDie).
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s")]
  [InlineData(BlockFastenerBench.BoltCutter, "s")]
  [InlineData(BlockFastenerBench.Riveter, "w")]
  public void A_held_die_is_fitted_taken_or_swapped_once(
    string type,
    string orientation
  ) {
    ItemStack Die(TestWorld world) =>
      FastenerBenchTests.Die(
        world,
        type,
        "iiex:nailplate",
        "game:metalnailsandstrips-iron",
        1
      );
    FastenerBenchTests.Rig rig = FastenerBenchTests.Idle(
      type,
      orientation,
      Die
    );
    ItemStack? Fitted() =>
      rig.Bench.Inventory[BlockEntityFastenerBench.DieSlot].Itemstack;
    AssetLocation first = Fitted()!.Collectible.Code;
    int Press(bool sneak, EnumAppSide side = Server) =>
      Hold(rig.World, rig.Player, rig.Sel, side, sneak);

    Assert.Equal(1, Press(true, Client));
    Assert.Equal(1, Press(true));
    Assert.Null(Fitted());
    Assert.Equal(first, rig.Player.ActiveSlot.Itemstack?.Collectible.Code);

    Assert.Equal(1, Press(false, Client));
    Assert.Equal(1, Press(false));
    Assert.Equal(first, Fitted()?.Collectible.Code);
    Assert.True(rig.Player.ActiveSlot.Empty);

    ItemStack other = Die(rig.World);
    AssetLocation second = other.Collectible.Code;
    rig.Player.Hold(other);
    Assert.Equal(1, Press(false));
    Assert.Equal(second, Fitted()?.Collectible.Code);
    Assert.Equal(first, rig.Player.ActiveSlot.Itemstack?.Collectible.Code);
  }

  // Fails when a pull leaves the press unspent (mutants: ControlPress.Take dropped before a Pull of the byproducts, the
  // vice, and the bench top): the held button opens the bench or seats the piece again.
  [Theory]
  [InlineData("iiex:gearblankspur-drilled", BlockWorkbench.ViceControl)]
  [InlineData("iiex:cast-bellyhelve-standard", null)]
  public void A_piece_pulled_from_the_workbench_stays_in_the_hand(
    string piece,
    string? control
  ) {
    var vice = new WorkbenchViceTests(benches);
    WorkbenchViceTests.Placed p = vice.Bench();
    p.Bench.SetViceOpen(true);
    bool On_() => control == null ? p.Bench.TopLaid : p.Bench.ViceLoaded;
    BlockSelection aim = On(p.Bench.Pos, control);
    ItemSlot bits = p.Bench.Inventory[BlockEntityWorkbench.BitsSlot];
    bits.Itemstack = vice.Stack(piece);
    Assert.Equal(1, Hold(benches.World, p.Player, On(p.Bench.Pos)));
    Assert.True(bits.Empty);
    p.Player.Hold(vice.Stack(piece));

    Assert.Equal(1, Hold(benches.World, p.Player, aim));
    Assert.True(On_());
    Assert.True(p.Player.ActiveSlot.Empty);

    Assert.Equal(1, Hold(benches.World, p.Player, aim, Client));
    Assert.Equal(1, Hold(benches.World, p.Player, aim));
    Assert.False(On_());
    Assert.Equal(
      piece,
      p.Player.ActiveSlot.Itemstack?.Collectible.Code.ToString()
    );

    Assert.Equal(1, Hold(benches.World, p.Player, aim));
    Assert.True(On_());
  }

  // Fails when the empty hand leaves the press unspent (mutant: ControlPress.Take dropped from BlockBellyHelve): the
  // held button lays the pig back.
  [Fact]
  public void A_pig_taken_off_the_helve_pad_stays_in_the_hand() {
    var (world, helve) = BellyHelveBlockTests.Scene(6);
    using (world) {
      TestPlayer player = world.Player();
      Item pig = world.RegisterItem($"iiex:{ItemPig.Code}", 1500f);
      world.RegisterItem(PigBreaking.WorkItemCode);
      player.Hold(new ItemStack(pig));
      BlockSelection aim = On(
        BellyHelveBlockTests.Principal,
        BlockBellyHelve.AnvilControl
      );

      Assert.Equal(1, Hold(world, player, aim));
      Assert.Equal(PadWork.Break, helve.Pad.Kind);

      Assert.Equal(1, Hold(world, player, aim, Client));
      Assert.Equal(1, Hold(world, player, aim));
      Assert.Equal(PadWork.None, helve.Pad.Kind);
      Assert.Equal(pig.Code, player.ActiveSlot.Itemstack?.Collectible.Code);

      Assert.Equal(1, Hold(world, player, aim));
      Assert.Equal(PadWork.Break, helve.Pad.Kind);
    }
  }

  #endregion

  #region Hollow fire

  private static ItemStack Stock(HollowFireBlockTests.Rig rig, float tempC) =>
    HollowFireFireTests.Stock(
      rig,
      "iiex:stock-a",
      HollowFireFireTests.Bloom,
      tempC
    );

  // Fails when the take does not begin a hold, or the hold goes on with a piece in the hand (mutants: TakingHold.Begin
  // dropped from the mouth; the ActiveHotbarSlot test of StepTaking).
  [Fact]
  public void A_cold_piece_taken_from_the_hollow_fire_stays_in_the_hand() {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand();
    using (rig.World) {
      rig.Fire.ToggleWest();
      BlockSelection aim = HeldClickTests.AtMouth();
      int Lying() => rig.Fire.LayersIn(HollowFireLayout.Place.WestBack).Count;
      for (int i = 0; i < 2; i++) {
        rig.Player.Hold(Stock(rig, 20f));
        Assert.Equal(1, Hold(rig.World, rig.Player, aim));
      }
      Assert.Equal(2, Lying());

      Assert.Equal(1, Hold(rig.World, rig.Player, aim, Client));
      Assert.Equal(1, Hold(rig.World, rig.Player, aim));
      Assert.Equal(1, Lying());
      Assert.False(rig.Player.ActiveSlot.Empty);

      Assert.Equal(1, Hold(rig.World, rig.Player, aim));
      Assert.Equal(2, Lying());
      Assert.True(rig.Player.ActiveSlot.Empty);
    }
  }

  // Fails when the hold takes the first piece alone (mutant: StepTaking takes nothing).
  [Fact]
  public void Pieces_too_hot_to_hold_come_out_one_after_another() {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand();
    using (rig.World) {
      rig.Fire.ToggleWest();
      BlockSelection aim = HeldClickTests.AtMouth();
      for (int i = 0; i < 2; i++) {
        rig.Player.Hold(Stock(rig, 900f));
        Assert.Equal(1, Hold(rig.World, rig.Player, aim));
        Assert.True(rig.Player.ActiveSlot.Empty);
      }
      Assert.Equal(2, rig.Fire.LayersIn(HollowFireLayout.Place.WestBack).Count);

      Assert.Equal(1, Hold(rig.World, rig.Player, aim, seconds: 0.2f));
      Assert.Single(rig.Fire.LayersIn(HollowFireLayout.Place.WestBack));

      Assert.Equal(1, Hold(rig.World, rig.Player, aim));
      Assert.False(rig.Fire.HasStock);
    }
  }

  #endregion

  #region Puddling hearth

  private static void Told(TestPlayer player, string code, int times) =>
    player
      .ServerPlayer!.Received(times)
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  // Fails when the fettle's click does not begin a hold (mutant: the fettle clause of Bed's TakingHold.Begin): the
  // start again comes with an empty hand, or with the fifth fettle.
  [Theory]
  [InlineData(4, 0)]
  [InlineData(5, 1)]
  public void Fettle_held_at_the_puddling_bed_is_laid_once(int held, int left) {
    var (world, furnace, player, _) = HeldClickTests.PigBed(false);
    using (world) {
      Item fettle = world.RegisterItem($"iiex:{FettleItemDefinitions.Code}");
      player.Hold(new ItemStack(fettle, held));
      BlockSelection aim = HeldClickTests.AtBed(furnace);

      Assert.Equal(1, Hold(world, player, aim, Client));
      Assert.Equal(1, Hold(world, player, aim));

      Assert.True(furnace.Hearth.IsFettled);
      Assert.Equal(left, player.ActiveSlot.Itemstack?.StackSize ?? 0);
      Told(player, "iiex-hearth-fettled", left);
      Assert.True(furnace.MainDoorOpen);
    }
  }

  // Fails when the hold is not begun at the door's box (mutant: Bed's TakingHold.Begin asks bed for the pig): the start
  // after the last pig shuts the door.
  [Fact]
  public void Pigs_held_at_the_open_door_are_charged_and_leave_it_open() {
    var (world, furnace, player, pig) = HeldClickTests.PigBed();
    using (world) {
      player.Hold(new ItemStack(pig, 3));
      BlockSelection aim = On(
        furnace.Pos.UpCopy(1),
        BlockPuddlingHearth.MainDoorControl
      );

      Assert.Equal(1, Hold(world, player, aim, Client));
      Assert.Equal(1, Hold(world, player, aim));

      Assert.Equal(3, furnace.Hearth.PigCount);
      Assert.True(player.ActiveSlot.Empty);
      Assert.True(furnace.MainDoorOpen);
    }
  }

  // Fails when the empty hand does not begin a hold (mutant: the CanTakeBack clause of Bed's TakingHold.Begin): the
  // start again lays the pig back.
  [Theory]
  [InlineData(0.9f)]
  [InlineData(1.15f)]
  public void A_pig_taken_from_the_puddling_bed_stays_in_the_hand(float seconds) {
    var (world, furnace, player, pig) = HeldClickTests.PigBed();
    using (world) {
      Assert.True(furnace.Hearth.TryChargePig(0, 20f));
      Assert.True(furnace.Hearth.TryChargePig(0, 20f));
      BlockSelection aim = HeldClickTests.AtBed(furnace);

      Assert.Equal(1, Hold(world, player, aim, Client, seconds: seconds));
      Assert.Equal(1, Hold(world, player, aim, seconds: seconds));
      Assert.Equal(1, furnace.Hearth.PigCount);
      Assert.Equal(pig.Code, player.ActiveSlot.Itemstack?.Collectible.Code);

      Assert.Equal(1, Hold(world, player, aim, seconds: seconds));
      Assert.Equal(2, furnace.Hearth.PigCount);
    }
  }

  // Fails when a hold outlives the slot it began in (mutant: the Slot test of TakingHold.Runs).
  [Fact]
  public void Another_slot_picked_while_charging_is_a_new_click() {
    var (world, furnace, player, pig) = HeldClickTests.PigBed();
    using (world) {
      player.Hold(new ItemStack(pig, 3));

      int starts = Hold(
        world,
        player,
        HeldClickTests.AtBed(furnace),
        tick: now => {
          if (now is > 0.09f and < 0.11f)
            player.Select(1);
        }
      );

      Assert.Equal(2, starts);
      Assert.Equal(0, furnace.Hearth.PigCount);
      Assert.Equal(3, player.StackInSlot(0)?.StackSize);
    }
  }

  // Fails when the unbuilt refusal leaves the press unspent (mutant: TakingHold.Refuse dropped from Unbuilt).
  [Theory]
  [InlineData(Server, 1)]
  [InlineData(Client, 0)]
  public void An_unbuilt_hearth_is_told_once_a_press(EnumAppSide side, int told) {
    const string code = "iiex-hearth-unbuilt";
    var (world, furnace, player, pig) = HeldClickTests.PigBed(false);
    using (world) {
      using IDisposable built = BuiltClickRig.Stand(furnace, furnace.Block, 3);
      var construction = furnace.GetBehavior<ExRightClickConstructable>()!;
      ReflectionHelpers.SetField(
        (ExRightClickConstruction)
          ReflectionHelpers.GetField(construction, "rcc")!,
        "CurrentCompletedStage",
        0
      );
      construction.Api = furnace.Api;
      Assert.False(furnace.IsConstructed);
      player.Hold(new ItemStack(pig, 3));
      BlockSelection aim = HeldClickTests.AtBed(furnace);

      Assert.Equal(1, Hold(world, player, aim, side));
      Told(player, code, told);

      Assert.Equal(1, Hold(world, player, aim, side));
      Told(player, code, 2 * told);
    }
  }

  // Fails when a refusal leaves the press unspent (mutant: TakingHold.Refuse dropped from WorkBed): the held button says it
  // every quarter second.
  [Theory]
  [InlineData(1)]
  [InlineData(3)]
  public void A_refused_pig_is_told_once_a_press(int pigs) {
    const string code = "iiex-hearth-needsfettle";
    var (world, furnace, player, pig) = HeldClickTests.PigBed(false);
    using (world) {
      player.Hold(new ItemStack(pig, pigs));
      BlockSelection aim = HeldClickTests.AtBed(furnace);

      Assert.Equal(1, Hold(world, player, aim));
      Told(player, code, 1);
      Assert.Equal(pigs, player.ActiveSlot.StackSize);

      Assert.Equal(1, Hold(world, player, aim));
      Told(player, code, 2);
    }
  }

  // Fails when a refusal in the middle of a hold goes on (mutant: TakingHold.Refuse dropped from WorkBed).
  [Fact]
  public void The_pig_a_full_bed_refuses_is_told_once_a_press() {
    var (world, furnace, player, pig) = HeldClickTests.PigBed();
    using (world) {
      player.Hold(new ItemStack(pig, FettleItemDefinitions.PerBed + 1));

      Assert.Equal(1, Hold(world, player, HeldClickTests.AtBed(furnace)));

      Assert.Equal(FettleItemDefinitions.PerBed, furnace.Hearth.PigCount);
      Assert.Equal(1, player.ActiveSlot.StackSize);
      Told(player, "iiex-hearth-cannotcharge", 1);
    }
  }

  #endregion
}
