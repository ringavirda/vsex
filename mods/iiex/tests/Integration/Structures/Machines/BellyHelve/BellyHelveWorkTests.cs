using System;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The working belly helve: its stroke clock and the blows it lands, its load on the run, the prop, the pad
/// the player lays work on and takes it from, and what the entity keeps across a save.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelveWorkTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;
  private readonly BlockPos _pos = shared.Cell();

  #region Harness

  private const float OneRpm = MathF.Tau / 60f;

  // The speed at which one network step turns the ring through one cam spacing.
  private const float OneSpacingAStep =
    MathF.Tau / BlockEntityBellyHelve.Cams / BlockEntityBellyHelve.NetworkStepS;

  // Reads its run's speed from a field, so no network has to turn.
  private sealed class TurningHelve : BlockEntityBellyHelve {
    public float SpeedRadS;

    public double Angle;

    public bool Noted;

    // Torque the rest of the run offers at standstill (N*m).
    public float AvailableNm;

    // Torque the run's drive gives before any load (N*m); null for a run with no load but the helve's.
    public float? DriveNm;

    // The run reaches the ring past a junction that reverses its drawn sense.
    public bool Reversed;

    protected override MpRunReading Run =>
      new(SpeedRadS, AvailableNm) {
        DrawnSpeedRadS = Reversed ? -SpeedRadS : SpeedRadS,
        DrawnSense = Reversed ? -1 : 1,
        AngleRad = Angle,
        TurnedRad = Angle,
        DriveNm = DriveNm ?? AvailableNm,
      };
  }

  // Turns the seeded run's angle by the node's speed over the tick, as the run's own angle advances whatever the
  // drawn sense, then ticks; the first call notes the angle.
  private static int Step(TurningHelve helve, float dt) {
    if (!helve.Noted)
      helve.AdvanceStroke(0f);
    helve.Noted = true;
    helve.Angle += helve.SpeedRadS * dt;
    return helve.AdvanceStroke(dt);
  }

  private TurningHelve Stood(int completed = 6, bool propped = false) {
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-bellyhelve-n")
    );
    var helve = new TurningHelve();
    _world.Place(_pos, block, helve);
    _world.Initialize(helve);
    RccFake.Plant(helve, completed, 7);
    if (!propped)
      helve.TogglePropped();
    return helve;
  }

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private ItemStack Hot(string code, float temperature = 1400f) {
    var stack = new ItemStack(Ready(code));
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  private ItemStack Ball() => Hot($"iiex:{WroughtBallItemDefinitions.Code}");

  private ItemStack BloomPile(int blooms) =>
    Hot(Shingling.BloomPileCode(blooms));

  private ItemStack Pig() => Hot($"iiex:{ItemPig.Code}", 20f);

  private void ReadyWorkItems() {
    Ready(Shingling.WorkItemCode);
    Ready(PigBreaking.WorkItemCode);
    Ready(Shingling.IngotCode);
    Ready(Shingling.PlateCode);
  }

  private static ItemStack HammerStack() =>
    new(
      new ItemHammer {
        Code = new AssetLocation("game:hammer-iron"),
        ItemId = 9100,
        Tool = EnumTool.Hammer,
        Durability = 100,
      }
    );

  private static int Slag(BellyHelvePad pad) =>
    pad.Voxels.Cast<byte>().Count(v => v == (byte)EnumVoxelMaterial.Slag);

  // One turn of the shaft at the speed, in 25 ticks.
  private static int Turn(TurningHelve helve, float speed) {
    helve.SpeedRadS = speed;
    float dt = MathF.Tau / (speed * 25);
    int blows = 0;
    for (int tick = 0; tick < 25; tick++)
      blows += Step(helve, dt);
    return blows;
  }

  private bool Click(TestPlayer player, string control, ItemStack? held = null) {
    player.Hold(held);
    return (
      (BlockBellyHelve)_world.World.BlockAccessor.GetBlock(_pos)
    ).OnBlockInteractStart(
      _world.World,
      player.Player,
      new BlockSelection { Position = _pos, SelectionBoxId = control }
    );
  }

  // A stack the pad hands over is offered to the player's inventory, which drops a stack too hot to hold.
  private bool Received(TestPlayer player, string code) =>
    player
      .Player.InventoryManager.ReceivedCalls()
      .Any(call =>
        call.GetMethodInfo().Name == "TryGiveItemstack"
        && ((ItemStack)call.GetArguments()[0]!).Collectible.Code.ToString()
          == code
      ) || _world.Drops.Any(d => d.Collectible.Code.ToString() == code);

  #endregion

  #region The stroke clock

  private static string PadOf(BlockEntityBellyHelve helve) {
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    return tree.GetTreeAttribute("helvePad").ToJsonToken();
  }

  // Fails when the clock is off the production tick (mutants: tick emptied; Loaded mode dropped) or when the first
  // tick after a load strikes for the run's turn meanwhile (mutant: a null _stepPhase read as 0).
  [Fact]
  public void A_helve_in_an_unloaded_chunk_does_nothing_when_it_loads_again() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    helve.SpeedRadS = 20f * OneRpm;
    string laid = PadOf(helve);
    for (int i = 0; i < 8; i++) {
      helve.Angle += helve.SpeedRadS * 0.25f;
      _world.FireBlockEntityTicks(0.25f);
    }
    var saved = new TreeAttribute();
    helve.ToTreeAttributes(saved);
    string worked = PadOf(helve);
    Assert.NotEqual(laid, worked);

    _world.Unload(_pos);
    // Short enough that the work is still hot when it comes back.
    _world.AdvanceHours(0.02);
    var back = new TurningHelve {
      SpeedRadS = helve.SpeedRadS,
      Angle = helve.Angle + MathF.PI,
    };
    _world.Place(_pos, helve.Block, back);
    back.FromTreeAttributes(saved, _world.World);
    _world.Initialize(back);
    RccFake.Plant(back, 6, 7);
    _world.FireBlockEntityTicks(0.25f);

    Assert.True(back.IsWorking);
    Assert.Equal(worked, PadOf(back));
    Assert.Equal(
      -1,
      back.GetBehavior<BEBehaviorProductionMachine>().LastTickHours
    );
  }

  // Fails when the ring has other than three cams, so a turn lands other than three blows.
  [Fact]
  public void Three_blows_a_turn() {
    TurningHelve helve = Stood();

    Assert.Equal(3, Turn(helve, 2f));
  }

  // Fails when a lift's drop lands one step instead of two: a ball's 10 slag voxels then clear in one blow's worth
  // of one voxel.
  [Fact]
  public void Two_steps_a_blow() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    Assert.Equal(Shingling.CrustVoxels, Slag(helve.Pad));
    helve.SpeedRadS = 1f;

    Assert.Equal(1, Step(helve, 1.7f));

    Assert.Equal(Shingling.CrustVoxels - 2, Slag(helve.Pad));
  }

  // Fails when the phase follows the run's angle and not the drawn one: a main reaching the ring past a junction
  // that reverses its sense works the helve and loads the run while its cams turn backward and land no blow.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_ball_at_1000_C_shingles_to_a_bloom_at_54_blows_a_minute(
    bool reversed
  ) {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(
      helve.Pad.TryLay(Hot($"iiex:{WroughtBallItemDefinitions.Code}", 1000f))
    );
    helve.Reversed = reversed;
    helve.SpeedRadS = (reversed ? -18f : 18f) * OneRpm;
    int before = _world.Drops.Count;
    int blows = 0;

    for (int tick = 0; tick < 120 && _world.Drops.Count == before; tick++)
      blows += Step(helve, 0.25f);

    ItemStack bloom = Assert.Single(_world.Drops.Skip(before));
    Assert.Equal(Shingling.BloomCode, bloom.Collectible.Code.ToString());
    Assert.InRange(
      blows,
      1,
      (Shingling.CrustVoxels + Shingling.BallVoxels) / Shingling.StepsPerBlow
    );
  }

  // Fails when a change of drawn sense is not only noted: the phase noted at rest is read in the other sense once the
  // run turns past a reversing junction, and the jump across the cam drop at pi lands a blow the ring never turned.
  [Fact]
  public void A_run_starting_past_a_reversing_junction_lands_no_blow_from_the_jump() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    helve.Angle = 2.0;
    Step(helve, 0.25f);
    helve.Reversed = true;
    helve.SpeedRadS = -0.01f;

    Assert.Equal(0, Step(helve, 0.25f));
    Assert.Equal(Shingling.CrustVoxels, Slag(helve.Pad));
  }

  // Fails when a run at rest is read as turning in the run's own sense: the ring of a reversed run that stops jumps to
  // the mirrored phase.
  [Fact]
  public void A_reversed_run_that_stops_keeps_its_phase() {
    TurningHelve helve = Stood();
    helve.Reversed = true;
    helve.SpeedRadS = -1f;
    Step(helve, 0.5f);
    float turning = helve.Phase;

    helve.SpeedRadS = 0f;
    Step(helve, 0.25f);

    Assert.Equal(turning, helve.Phase, 3);
  }

  // Fails when the speed limit is dropped, so a helve riding its cams still lands blows; the 39 rpm turn
  // fails when the limit is set below it.
  [Fact]
  public void Riding_above_40_rpm_lands_no_blow() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));

    Assert.Equal(0, Turn(helve, 41 * OneRpm));
    Assert.Equal(Shingling.CrustVoxels, Slag(helve.Pad));
    Assert.Equal(3, Turn(helve, 39 * OneRpm));
    Assert.True(Slag(helve.Pad) < Shingling.CrustVoxels);
  }

  // Fails when the prop is ignored by the stroke (blows land propped) or by the load (the run is loaded propped).
  [Fact]
  public void Propped_helve_strikes_nothing_and_loads_nothing() {
    ReadyWorkItems();
    TurningHelve helve = Stood(propped: true);
    Assert.True(helve.Pad.TryLay(Ball()));

    Assert.Equal(0, Turn(helve, 2f));
    Assert.Equal(Shingling.CrustVoxels, Slag(helve.Pad));
    Assert.Equal(0f, helve.LoadTorque(OneSpacingAStep));

    helve.TogglePropped();

    Assert.Equal(3, Turn(helve, 2f));
    Assert.True(helve.LoadTorque(OneSpacingAStep) > 0f);
  }

  // Fails when the stage check is skipped, so an unfinished helve strikes and loads the run.
  [Fact]
  public void Helve_below_stage_7_strikes_nothing() {
    ReadyWorkItems();
    TurningHelve helve = Stood(completed: 5);
    Assert.True(helve.Pad.TryLay(Ball()));

    Assert.Equal(0, Turn(helve, 2f));
    Assert.Equal(Shingling.CrustVoxels, Slag(helve.Pad));
    Assert.Equal(0f, helve.LoadTorque(OneSpacingAStep));
  }

  // Fails when HoldProp is removed (the backward row stays knocked out) or the stroke clock stops turning on a
  // backward run (the phase stands).
  [Theory]
  [InlineData(2f)]
  [InlineData(-2f)]
  public void The_stroke_clock_turns_both_ways_and_a_backward_run_props_the_helve(
    float speed
  ) {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    float before = helve.Phase;
    helve.SpeedRadS = speed;

    int blows = Step(helve, 0.25f);

    float expected = (before + speed * 0.25f + MathF.Tau) % MathF.Tau;
    Assert.Equal(expected, helve.Phase, 3);
    Assert.Equal(speed < 0f, helve.IsPropped);
    if (speed < 0f)
      Assert.Equal(0, blows);
  }

  // Fails when a backward main does not refuse the click on the prop, or the refusal sends no line, or the propped
  // line is read ahead of the backward one; a forward main is knocked out with no line sent.
  [Fact]
  public void A_click_on_the_prop_is_refused_while_the_main_turns_backward() {
    TurningHelve helve = Stood(propped: true);
    TestPlayer player = _world.Player();
    helve.SpeedRadS = -2f;
    Step(helve, 0.25f);

    Assert.True(Click(player, "propped"));

    Assert.True(helve.IsPropped);
    player
      .ServerPlayer!.Received(1)
      .SendIngameError("iiex-bellyhelve-backward");
    Assert.Contains("bellyhelve-info-backward", Info(helve));
    Assert.DoesNotContain("bellyhelve-info-propped", Info(helve));

    helve.SpeedRadS = 2f;
    Assert.True(Click(player, "propped"));

    Assert.False(helve.IsPropped);
    player
      .ServerPlayer!.Received(1)
      .SendIngameError("iiex-bellyhelve-backward");
  }

  // Fails when a helve reloaded on a backward main reads the refusal from a field only the stroke tick sets: the
  // fresh helve has never ticked.
  [Fact]
  public void A_helve_reloaded_on_a_backward_main_refuses_at_once() {
    TurningHelve helve = Stood();
    helve.SpeedRadS = -2f;
    Step(helve, 0.25f);
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    TurningHelve fresh = Stood();
    fresh.SpeedRadS = -2f;

    fresh.FromTreeAttributes(tree, _world.World);

    Assert.True(fresh.IsPropped);
    Assert.False(fresh.TogglePropped());
    Assert.Contains("bellyhelve-info-backward", Info(fresh));
  }

  // Fails when the phase stops advancing while the helve is propped.
  [Fact]
  public void The_ring_turns_under_a_prop() {
    TurningHelve helve = Stood(propped: true);
    float before = helve.Phase;
    helve.SpeedRadS = 1f;

    Step(helve, 0.5f);

    Assert.Equal(before + 0.5f, helve.Phase, 3);
  }

  // Fails when the clock turns on the speed's size alone, so a main turning the cams backward lands their blows.
  [Fact]
  public void A_main_turned_backward_lands_no_blow() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    helve.SpeedRadS = -2f;
    int blows = 0;

    for (int tick = 0; tick < 25; tick++)
      blows += Step(helve, MathF.Tau / (2f * 25));

    Assert.Equal(0, blows);
    Assert.Equal(Shingling.CrustVoxels, Slag(helve.Pad));
  }

  // Fails when the working speed reads the run's speed and not the drawn one: a main reaching the ring past a junction
  // that reverses its sense turns the cams backward though its node speed is positive.
  [Fact]
  public void A_main_reversed_past_a_junction_turns_the_cams_backward() {
    TurningHelve helve = Stood();
    helve.SpeedRadS = 2f;
    helve.Reversed = true;

    Step(helve, 0.25f);

    Assert.True(helve.WorkingSpeedRadS < 0f);
    Assert.True(helve.IsPropped);
    Assert.False(helve.TogglePropped());
  }

  #endregion

  #region The load

  // Fails when LoadTorque returns the cam's peak, not the profile averaged over the step: a step of one cam
  // spacing at the ring costs the energy of a blow spread over it, 3.21 kJ x 3 / 2 pi.
  [Fact]
  public void Load_is_the_mean_while_working() {
    TurningHelve helve = Stood();

    Assert.Equal(1533f, helve.LoadTorque(OneSpacingAStep), 10f);
  }

  // Fails when a backward main loads the cam's peak again, the jam the helve no longer has: the ring turns free.
  [Fact]
  public void A_main_turned_backward_draws_no_load() {
    TurningHelve helve = Stood();
    TurningHelve propped = Stood(propped: true);
    helve.LoadTorque(0.75f * OneSpacingAStep);

    Assert.Equal(0f, helve.LoadTorque(-OneSpacingAStep));
    Assert.Equal(0f, propped.LoadTorque(-OneSpacingAStep));
  }

  // Fails when the load reads the node's speed without the drawn sense: a working helve on a positive node speed
  // reversed past a junction draws the cam's load.
  [Fact]
  public void A_main_reversed_past_a_junction_draws_no_load() {
    TurningHelve helve = Stood();
    helve.SpeedRadS = OneSpacingAStep;
    helve.Reversed = true;

    Assert.Equal(0f, helve.LoadTorque(OneSpacingAStep));
  }

  // Fails when HoldProp releases the prop once the speed is forward again: the helve would go back to work by itself
  // and draw the mean at once.
  [Fact]
  public void Forward_again_leaves_the_prop_for_the_player_to_knock_out() {
    TurningHelve helve = Stood();
    helve.SpeedRadS = -2f;
    Step(helve, 0.25f);
    helve.SpeedRadS = 2f;
    for (int step = 0; step < 4; step++)
      Step(helve, 0.25f);

    Assert.True(helve.IsPropped);
    Assert.Equal(0f, helve.LoadTorque(OneSpacingAStep));
    Assert.True(helve.TogglePropped());
    Assert.Equal(1533f, helve.LoadTorque(OneSpacingAStep), 10f);
  }

  // Fails when the load reads its phase from the stroke tick, which does not move between network steps, so a cam
  // period's lift is paid more or less than once.
  [Theory]
  [InlineData(5)]
  [InlineData(3)]
  public void A_cam_period_of_network_steps_costs_one_lift(int steps) {
    TurningHelve helve = Stood();
    float speed =
      MathF.Tau
      / BlockEntityBellyHelve.Cams
      / (steps * BlockEntityBellyHelve.NetworkStepS);
    float energy = 0f;

    for (int step = 0; step < steps; step++)
      energy +=
        helve.LoadTorque(speed) * speed * BlockEntityBellyHelve.NetworkStepS;

    Assert.Equal(BlockEntityBellyHelve.BlowEnergyJ, energy, 10f);
  }

  // Fails when the standing torque is claimed with the ring unfitted, so a half-built helve loads a main it is
  // not on.
  [Fact]
  public void Standing_torque_is_the_rings_once_fitted() {
    Assert.Equal(BlockEntityBellyHelve.StandingTorqueNm, Stood().StandingNm);
    Assert.Equal(0f, Stood(completed: 1).StandingNm);
  }

  #endregion

  #region The prop

  // Fails when the prop's controls are shown in the wrong state, so the stowed stand is clickable propped.
  [Fact]
  public void One_prop_box_is_shown_a_state() {
    TurningHelve helve = Stood(propped: true);

    Assert.Equal(ControlState.Hidden, helve.StateOf("propout"));
    Assert.Null(helve.StateOf("propped"));
    helve.TogglePropped();
    Assert.Null(helve.StateOf("propout"));
    Assert.Equal(ControlState.Hidden, helve.StateOf("propped"));
    Assert.Null(helve.StateOf("anvil"));
  }

  // Fails when a click on the prop's box does not toggle it, or the hidden box answers.
  [Fact]
  public void A_click_on_the_prop_knocks_it_out_and_sets_it_again() {
    TurningHelve helve = Stood(propped: true);
    TestPlayer player = _world.Player();

    Assert.False(Click(player, "propout"));
    Assert.True(helve.IsPropped);
    Assert.True(Click(player, "propped"));
    Assert.False(helve.IsPropped);
    Assert.True(Click(player, "propout"));
    Assert.True(helve.IsPropped);
  }

  #endregion

  #region The pad

  // Fails when a hammer in the hand is answered like an empty hand (the pad gives its work up) or like a
  // laid stack (the click is taken and refused).
  [Fact]
  public void Hand_hammer_does_nothing_on_the_pad() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    TestPlayer player = _world.Player();
    ItemStack hammer = HammerStack();

    Assert.True(Click(player, "anvil", hammer));

    Assert.Equal(1, helve.Pad.Balls);
    Assert.Equal(PadWork.Pile, helve.Pad.Kind);
    Assert.Equal(Shingling.CrustVoxels, Slag(helve.Pad));
    Assert.Same(hammer, player.ActiveSlot.Itemstack);
    Assert.Equal(1, hammer.StackSize);
    Assert.Empty(_world.Drops);
  }

  // Fails when a laid stack is not taken from the hand, or the pad's answer is ignored for a cold ball.
  [Fact]
  public void A_ball_is_laid_from_the_hand_and_a_cold_one_refused() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    TestPlayer player = _world.Player();
    ItemStack cold = Hot($"iiex:{WroughtBallItemDefinitions.Code}", 20f);

    Assert.True(Click(player, "anvil", cold));
    Assert.Equal(PadWork.None, helve.Pad.Kind);
    Assert.Equal(1, player.ActiveSlot.StackSize);

    ItemStack hot = Ball();
    hot.StackSize = 1;
    Assert.True(Click(player, "anvil", hot));
    Assert.Equal(1, helve.Pad.Balls);
    Assert.Null(player.ActiveSlot.Itemstack);
  }

  // Fails when the click goes to the pad before the helve is built, so the construction stage's item is laid.
  [Fact]
  public void A_click_on_the_pad_of_an_unfinished_helve_is_not_the_pads() {
    ReadyWorkItems();
    TurningHelve helve = Stood(completed: 5);
    TestPlayer player = _world.Player();

    Click(player, "anvil", Ball());

    Assert.Equal(PadWork.None, helve.Pad.Kind);
  }

  // Fails when a finished pile stays on the pad: no plate is dropped and the pad keeps the work.
  [Fact]
  public void A_finished_plate_leaves_the_pad_as_a_dropped_stack_at_its_heat() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(BloomPile(Shingling.BloomsPerPlate)));
    helve.SpeedRadS = 2f;
    int before = _world.Drops.Count;
    for (int tick = 0; tick < 4000 && _world.Drops.Count == before; tick++)
      Step(helve, 0.25f);

    ItemStack plate = Assert.Single(_world.Drops.Skip(before));
    Assert.Equal(Shingling.PlateCode, plate.Collectible.Code.ToString());
    Assert.True(plate.Collectible.GetTemperature(_world.World, plate) > 1000f);
    Assert.Equal(PadWork.None, helve.Pad.Kind);
    Assert.False(helve.Pad.Finished);
  }

  // Fails when an empty hand takes a ball back as anything but the ball.
  [Fact]
  public void A_laid_ball_is_taken_back_as_a_ball() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    TestPlayer player = _world.Player();

    Assert.True(Click(player, "anvil"));

    Assert.True(Received(player, $"iiex:{WroughtBallItemDefinitions.Code}"));
    Assert.Equal(PadWork.None, helve.Pad.Kind);
  }

  // Fails when a pig the helve has begun to break stays on the pad of a stopped helve, or is handed back whole, or short
  // of the metal it still holds or has shed and not paid.
  [Fact]
  public void A_stalled_helve_gives_back_a_struck_pig() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Pig()));
    Turn(helve, 2f);
    helve.SpeedRadS = 0f;
    Step(helve, 0.25f);
    Assert.Equal(PadWork.Break, helve.Pad.Kind);
    TestPlayer player = _world.Player();

    Assert.True(Click(player, "anvil"));

    int units = 0;
    foreach (
      ItemStack stack in player
        .Hotbar.Select(slot => slot.Itemstack)
        .Concat(_world.Drops)
    )
      units += stack?.Collectible.Code.Path switch {
        "metalchunk-pigiron" => stack.StackSize * ItemPig.ChunkUnits,
        "metalbit-pigiron" => stack.StackSize * ItemPig.BitUnits,
        _ => 0,
      };
    Assert.Equal(ItemPig.PigUnits, units);
    Assert.False(Received(player, $"iiex:{ItemPig.Code}"));
    Assert.Equal(PadWork.None, helve.Pad.Kind);
  }

  // Fails when the shed chunks are not spilled on the pad's top, or the broken pig is left on the pad.
  [Fact]
  public void A_pig_broken_by_the_clock_drops_its_chunks_and_clears_the_pad() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Pig()));
    helve.SpeedRadS = 2f;

    for (int tick = 0; tick < 2000 && helve.Pad.Kind != PadWork.None; tick++)
      Step(helve, 0.25f);

    Assert.Equal(PadWork.None, helve.Pad.Kind);
    Assert.Contains(
      _world.Drops,
      d => d.Collectible.Code.Path == "metalchunk-pigiron"
    );
  }

  // Fails when a broken helve keeps what lies on its pad.
  [Fact]
  public void A_broken_helve_spills_what_lies_on_its_pad() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));

    helve.OnBlockBroken();

    Assert.Contains(
      _world.Drops,
      d =>
        d.Collectible.Code.ToString()
        == $"iiex:{WroughtBallItemDefinitions.Code}"
    );
  }

  // Fails when breaking the helve destroys the pad's unshed metal: a struck pig hands nothing back, so the rest of it
  // must be spilled as chunks.
  [Fact]
  public void A_broken_helve_spills_the_rest_of_a_struck_pig() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Pig()));
    Turn(helve, 2f);
    Assert.Equal(PadWork.Break, helve.Pad.Kind);
    int Units() =>
      _world.Drops.Sum(d =>
        d.Collectible.Code.Path switch {
          "metalchunk-pigiron" => ItemPig.ChunkUnits * d.StackSize,
          "metalbit-pigiron" => ItemPig.BitUnits * d.StackSize,
          _ => 0,
        }
      );
    int shed = Units();

    helve.OnBlockBroken();

    Assert.True(Units() > shed);
    Assert.Equal(ItemPig.PigUnits, Units());
  }

  #endregion

  #region What the player reads and sees

  private static string Info(TurningHelve helve) {
    var info = new StringBuilder();
    helve.GetBlockInfo(null!, info);
    return info.ToString();
  }

  // Fails when the temperature line is missing for work on the pad, prints a degree for work under 25 C, or prints
  // Cold for hot work.
  [Fact]
  public void The_info_gives_the_work_temperature_as_the_anvil_does() {
    TurningHelve helve = Stood();
    Assert.DoesNotContain("bellyhelve-info-pad-temp", Info(helve));
    Assert.True(helve.Pad.TryLay(Ball()));

    string hot = Info(helve);
    Assert.Contains("bellyhelve-info-pad-temp", hot);
    Assert.DoesNotContain("bellyhelve-info-pad-tempcold", hot);

    helve.Pad.Work!.Collectible.SetTemperature(
      _world.World,
      helve.Pad.Work,
      20f
    );

    string cold = Info(helve);
    Assert.Contains("bellyhelve-info-pad-tempcold", cold);
  }

  // Fails when the progress line shows before the first blow, is missing after one, or follows the blows no further.
  [Fact]
  public void The_info_gives_the_progress_once_the_blows_begin() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Pig()));
    Assert.DoesNotContain("bellyhelve-info-pad-progress", Info(helve));

    helve.Pad.Strike(Shingling.StepsPerBlow);
    int first = helve.Pad.Progress;
    helve.Pad.Strike(Shingling.StepsPerBlow);

    Assert.InRange(first, 1, 99);
    Assert.True(helve.Pad.Progress > first);
    Assert.Contains("bellyhelve-info-pad-progress", Info(helve));
  }

  // Fails when the helve's info omits the cold line for a pad ball under 750 C, or shows it for a workable one.
  [Fact]
  public void The_info_says_too_cold_only_for_a_ball_under_working_heat() {
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    Assert.DoesNotContain("bellyhelve-info-pad-cold", Info(helve));

    helve.Pad.Work!.Collectible.SetTemperature(
      _world.World,
      helve.Pad.Work,
      700f
    );

    Assert.Contains("bellyhelve-info-pad-cold", Info(helve));
  }

  // Fails when the ramp is not over the lift arc, the fall not over the fall time at the speed, or the next cam's lift not from rest,
  // so the drawn helve is not on the cam the clock strikes with.
  [Fact]
  public void The_helve_rises_over_the_lift_arc_and_falls_free() {
    float spacing = MathF.Tau / BlockEntityBellyHelve.Cams;
    float arc = BlockEntityBellyHelve.LiftArc;
    float speed = 2f;
    float fall = speed * BlockEntityBellyHelve.FallS;

    Assert.Equal(0f, BlockEntityBellyHelve.LiftAt(0f, speed), 4);
    Assert.Equal(0.5f, BlockEntityBellyHelve.LiftAt(arc / 2f, speed), 4);
    Assert.Equal(1f, BlockEntityBellyHelve.LiftAt(arc, speed), 4);
    Assert.Equal(
      0.75f,
      BlockEntityBellyHelve.LiftAt(arc + fall / 2f, speed),
      4
    );
    Assert.Equal(0f, BlockEntityBellyHelve.LiftAt(arc + fall, speed), 4);
    Assert.Equal(0f, BlockEntityBellyHelve.LiftAt(spacing - 0.01f, speed), 4);
    Assert.Equal(
      BlockEntityBellyHelve.LiftAt(arc / 2f, speed),
      BlockEntityBellyHelve.LiftAt(spacing * 2f + arc / 2f, speed),
      3
    );
    Assert.Equal(0.75f, BlockEntityBellyHelve.LiftAt(arc + 0.125f, 1f), 4);
  }

  // Fails when the info names the wrong state: a propped helve, one riding its cams, and one working.
  [Fact]
  public void Block_info_names_propped_working_and_riding() {
    TurningHelve helve = Stood(propped: true);

    Assert.Contains("bellyhelve-info-propped", Info(helve));

    helve.TogglePropped();
    helve.SpeedRadS = 2f;
    Step(helve, 0.25f);
    Assert.Contains("bellyhelve-info-working", Info(helve));

    helve.SpeedRadS = 41 * OneRpm;
    Step(helve, 0.25f);
    Assert.Contains("bellyhelve-info-riding", Info(helve));
    Assert.DoesNotContain("bellyhelve-info-working", Info(helve));
  }

  // Fails when a main that slows to a standstill leaves the clients the last speed above 0, so a stopped helve reads as
  // working.
  [Theory]
  [InlineData(1_000f, "bellyhelve-info-stalled")]
  [InlineData(0f, "bellyhelve-info-still")]
  public void A_stall_syncs_a_standing_main(float availableNm, string line) {
    TurningHelve helve = Stood();
    helve.AvailableNm = availableNm;
    for (float speed = 0.30f; speed > 0.004f; speed -= 0.004f) {
      helve.SpeedRadS = speed;
      Step(helve, 0.25f);
    }
    Assert.True(Saved(helve).GetFloat("helveSpeed") > 0f);

    helve.SpeedRadS = 0f;
    Step(helve, 0.25f);

    Assert.Equal(0f, Saved(helve).GetFloat("helveSpeed"));
    Assert.Contains(line, Info(helve));
  }

  // Fails when the info reads a still main with no drive as stalled, or leaves a drive short of the mean load unnamed.
  [Fact]
  public void Block_info_names_a_stalled_helve() {
    TurningHelve lifting = Stood();
    lifting.AvailableNm = 1_000f;
    Step(lifting, 0.25f);
    TurningHelve free = Stood();
    Step(free, 0.25f);

    Assert.Contains("bellyhelve-info-stalled", Info(lifting));
    Assert.DoesNotContain("bellyhelve-info-still", Info(lifting));
    Assert.Contains("bellyhelve-info-still", Info(free));
    Assert.DoesNotContain("bellyhelve-info-stalled", Info(free));

    lifting.TogglePropped();
    Assert.Contains("bellyhelve-info-propped", Info(lifting));
    Assert.DoesNotContain("bellyhelve-info-stalled", Info(lifting));

    TurningHelve running = Stood();
    running.AvailableNm = 1_000f;
    running.SpeedRadS = 2f;
    Step(running, 0.25f);
    Assert.Contains("bellyhelve-info-working", Info(running));
    Assert.DoesNotContain("bellyhelve-info-stalled", Info(running));
  }

  // Fails when a drive the other machines' loads take whole is told as a still shaft (mutant: SyncRun asks for
  // AvailableTorqueNm above 0).
  [Fact]
  public void A_drive_taken_by_other_loads_is_told_as_too_weak() {
    TurningHelve helve = Stood();
    helve.AvailableNm = 0f;
    helve.DriveNm = 5_000f;
    Step(helve, 0.25f);

    Assert.Contains("bellyhelve-info-stalled", Info(helve));
    Assert.DoesNotContain("bellyhelve-info-still", Info(helve));
  }

  // Fails when a working helve held at speed 0 inside a lift keeps its phase there or asks the lift's peak: the phase
  // rolls back to the start of its cam cycle and the ask is the cam mean.
  [Fact]
  public void A_helve_at_rest_settles_head_down_and_asks_the_mean() {
    TurningHelve helve = Stood();
    ReflectionHelpers.SetField(helve, "_loadPhase", 0.5f);

    float asked = helve.LoadTorque(0f);

    Assert.Equal(1532.7f, asked, 0.1f);
    Assert.Equal(0f, (float)ReflectionHelpers.GetField(helve, "_loadPhase")!);

    ReflectionHelpers.SetField(helve, "_loadPhase", 3.0f);
    helve.LoadTorque(0f);
    Assert.Equal(
      MathF.Tau / 3f,
      (float)ReflectionHelpers.GetField(helve, "_loadPhase")!,
      4
    );
  }

  // Fails when the prop cannot be set on a helve that stands, so a stalled main cannot be freed of its load.
  [Fact]
  public void A_stalled_helve_takes_the_prop() {
    TurningHelve helve = Stood();
    helve.AvailableNm = 1_000f;
    Step(helve, 0.25f);
    Assert.True(helve.LoadTorque(0f) > 0f);

    helve.TogglePropped();

    Step(helve, 0.25f);
    Assert.Equal(0f, helve.LoadTorque(0f));
    Assert.Contains("bellyhelve-info-propped", Info(helve));
    Assert.False(Saved(helve).GetBool("helveStalled"));
  }

  // Fails when a helve short of its last stage reads as working.
  [Fact]
  public void An_unfinished_helve_adds_no_info() {
    TurningHelve helve = Stood(completed: 5);
    helve.SpeedRadS = 2f;
    Step(helve, 0.25f);

    Assert.DoesNotContain("bellyhelve-info", Info(helve));
  }

  // Fails when the pad's line is dropped, or names the wrong work.
  [Fact]
  public void Block_info_names_what_lies_on_the_pad() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.DoesNotContain("bellyhelve-info-pad", Info(helve));

    Assert.True(helve.Pad.TryLay(Ball()));
    Assert.Contains("bellyhelve-info-pad-pile", Info(helve));

    helve.Pad.Clear();
    Assert.True(helve.Pad.TryLay(Pig()));
    Assert.Contains("bellyhelve-info-pad-pig", Info(helve));
  }

  // Fails when the speed is not kept in the tree, so a client's block info reads a standing main.
  [Fact]
  public void The_run_speed_is_saved_for_the_clients() {
    TurningHelve helve = Stood();
    helve.SpeedRadS = 2f;

    Step(helve, 0.25f);

    Assert.Equal(2f, Saved(helve).GetFloat("helveSpeed"), 3);
  }

  // Fails when a stopped main keeps the last speed in the tree.
  [Fact]
  public void A_stopped_run_is_saved_as_still() {
    TurningHelve helve = Stood();
    helve.SpeedRadS = 2f;
    Step(helve, 0.25f);

    helve.SpeedRadS = 0f;
    Step(helve, 0.25f);

    Assert.Equal(0f, Saved(helve).GetFloat("helveSpeed"));
  }

  private static string[] HelpFor(
    BlockBellyHelve block,
    TurningHelve helve,
    string box
  ) =>
    [
      .. block
        .GetPlacedBlockInteractionHelp(
          helve.Api.World,
          new BlockSelection { Position = helve.Pos, SelectionBoxId = box },
          null!
        )
        .Select(w => w.ActionLangCode),
    ];

  // Fails when a control's help is on another box or a finished helve shows none.
  [Fact]
  public void Each_control_of_a_finished_helve_shows_its_help() {
    TurningHelve helve = Stood(propped: true);
    var block = (BlockBellyHelve)_world.World.BlockAccessor.GetBlock(_pos);

    Assert.Equal(
      ["iiex:bellyhelve-help-knockprop"],
      HelpFor(block, helve, "propped")
    );
    Assert.Empty(HelpFor(block, helve, "propout"));
    Assert.Equal(["iiex:bellyhelve-help-lay"], HelpFor(block, helve, "anvil"));

    helve.TogglePropped();

    Assert.Equal(
      ["iiex:bellyhelve-help-setprop"],
      HelpFor(block, helve, "propout")
    );
    Assert.Empty(HelpFor(block, helve, "propped"));
  }

  // Fails when the take line shows on an empty pad, or the lay line stays on a pad that has no room for more.
  [Fact]
  public void The_pad_help_follows_what_lies_on_it() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    var block = (BlockBellyHelve)_world.World.BlockAccessor.GetBlock(_pos);

    Assert.Equal(["iiex:bellyhelve-help-lay"], HelpFor(block, helve, "anvil"));

    Assert.True(helve.Pad.TryLay(Ball()));

    Assert.Equal(["iiex:bellyhelve-help-take"], HelpFor(block, helve, "anvil"));
  }

  private static object[] SentError(TestPlayer player, out string code) {
    object?[] call = player
      .ServerPlayer!.ReceivedCalls()
      .Single(c =>
        c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
      )
      .GetArguments();
    code = (string)call[0]!;
    return (object[])call[2]!;
  }

  // Fails when the pad refuses a held item in silence, or leaves out the item's own name.
  [Fact]
  public void A_refused_item_is_named() {
    ReadyWorkItems();
    Stood();
    TestPlayer player = _world.Player();
    ItemStack wrong = Hot("game:ingot-iron", 20f);

    Assert.True(Click(player, "anvil", wrong));

    object[] args = SentError(player, out string code);
    Assert.Equal("iiex-bellyhelve-padrefuse", code);
    Assert.Equal(wrong.GetName(), Assert.Single(args));
  }

  // Fails when a cold ball on an empty pad gets the wrong-piece line, or the line leaves out the ball's heat or the
  // heat it needs.
  [Fact]
  public void A_cold_ball_is_refused_with_its_heat_and_the_heat_it_needs() {
    ReadyWorkItems();
    Stood();
    TestPlayer player = _world.Player();
    ItemStack cold = Hot($"iiex:{WroughtBallItemDefinitions.Code}", 701f);

    Assert.True(Click(player, "anvil", cold));

    object[] args = SentError(player, out string code);
    Assert.Equal(Shingling.ColdCode, code);
    Assert.Equal(701, args[0]);
    Assert.Equal(
      (int)Math.Ceiling(Shingling.HeatNeeded(_world.World, cold)),
      args[1]
    );
    Assert.True((int)args[1] > 701);
  }

  // Fails when a hot ball offered to a used pad gets the wrong-piece line, which names no cause.
  [Fact]
  public void A_second_ball_on_a_used_pad_is_refused_as_full() {
    ReadyWorkItems();
    Stood();
    TestPlayer player = _world.Player();
    Assert.True(Click(player, "anvil", Ball()));

    Assert.True(Click(player, "anvil", Ball()));

    SentError(player, out string code);
    Assert.Equal(Shingling.PadFullCode, code);
  }

  #endregion

  #region Saving

  private void Reload(TurningHelve helve, TreeAttribute tree) =>
    helve.FromTreeAttributes(tree, _world.World);

  private static TreeAttribute Saved(TurningHelve helve) {
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    return tree;
  }

  // Fails when the prop's bit is not saved, or a phase of the ring is: the ring's phase is the run's angle, so the tree
  // holds none.
  [Fact]
  public void The_prop_is_saved_and_no_ring_phase_is() {
    TurningHelve helve = Stood();
    helve.SpeedRadS = 1f;
    Step(helve, 1f);
    TreeAttribute tree = Saved(helve);
    helve.TogglePropped();
    Step(helve, 1f);

    Reload(helve, tree);

    Assert.False(helve.IsPropped);
    Assert.False(tree.HasAttribute("helvePhase"));
  }

  // Fails when the blooms are not saved beside the balls and the form, so a reloaded ingot's pile is read as a
  // pile of nothing.
  [Fact]
  public void Two_blooms_and_the_form_they_were_read_as_are_saved() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(BloomPile(Shingling.BloomsPerIngot)));
    helve.Pad.Strike(Shingling.StepsPerBlow);
    Assert.Equal(PadForm.Ingot, helve.Pad.Form);
    byte[] voxels = [.. helve.Pad.Voxels.Cast<byte>()];

    Reload(helve, Saved(helve));

    BellyHelvePad loaded = helve.Pad;
    Assert.Equal(PadWork.Pile, loaded.Kind);
    Assert.Equal(2, loaded.Blooms);
    Assert.Equal(0, loaded.Balls);
    Assert.Equal(PadForm.Ingot, loaded.Form);
    Assert.Equal(voxels, loaded.Voxels.Cast<byte>());
    Assert.Equal(
      Shingling.WorkItemCode,
      loaded.Work!.Collectible.Code.ToString()
    );
  }

  // Fails when a pig's struck bit is not saved, so a reloaded half-broken pig is handed back whole.
  [Fact]
  public void A_pig_under_the_blows_is_still_struck_after_a_save() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Pig()));
    helve.Pad.Strike(Shingling.StepsPerBlow);

    Reload(helve, Saved(helve));

    Assert.Equal(PadWork.Break, helve.Pad.Kind);
    Assert.False(helve.Pad.HasTakeable);
  }

  // Fails when a pad emptied since the last save keeps its old work in the reloaded entity.
  [Fact]
  public void A_pad_emptied_since_the_save_loads_empty() {
    ReadyWorkItems();
    TurningHelve helve = Stood();
    Assert.True(helve.Pad.TryLay(Ball()));
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    helve.Pad.Clear();
    var emptied = new TreeAttribute();
    helve.ToTreeAttributes(emptied);

    helve.FromTreeAttributes(tree, _world.World);
    Assert.Equal(1, helve.Pad.Balls);
    helve.FromTreeAttributes(emptied, _world.World);

    Assert.Equal(PadWork.None, helve.Pad.Kind);
  }

  #endregion
}
