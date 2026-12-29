using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's own parts as the client draws them: the cam ring, the beam, the head and the post are moving
/// parts, turn with the phase, keep a pose of their own per position, and the prop's post swings through its clips without a jump.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelveDrawTests(IiexWorld shared, ITestOutputHelper output)
  : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private const float Dt = 1f / 60f;
  private const float Speed = 1.745f;
  private const float LiftingPhase = 0.5f;
  private const float DroppedPhase = 1.9f;
  private const float RestPhase = MathF.PI / 2f;

  private sealed class SeededHelve : BlockEntityBellyHelve {
    public float SpeedRadS;

    public double Angle;

    protected override MpRunReading Run =>
      new(SpeedRadS, 0f) {
        DrawnSpeedRadS = SpeedRadS,
        AngleRad = Angle,
        TurnedRad = Angle,
      };
  }

  private static void Complete(BlockEntityBellyHelve helve, TestWorld world) {
    var rcc = helve.GetBehavior<ExRightClickConstructable>()!;
    int last =
      ((ExRightClickConstruction)ReflectionHelpers.GetField(rcc, "rcc")!)
        .Stages
        .Length - 1;
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    tree.SetInt("currentStage", last);
    tree.RemoveAttribute("currentStageName");
    helve.FromTreeAttributes(tree, world.World);
    Assert.True(rcc.IsComplete);
  }

  private static void Turn(BlockEntityBellyHelve helve) =>
    (
      (BEBehaviorTurningParts)ReflectionHelpers.GetField(helve, "_turning")!
    ).SetRun(0, NodeKey.Centre(helve.Pos), 1f);

  private ClientTwin Twin(
    bool propped,
    float speed = Speed,
    string facing = "n"
  ) {
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:forming-bellyhelve-{facing}")
    );
    var helve = new SeededHelve();
    helve.CreateBehaviors(block, _world.World);
    _world.Place(shared.Cell(), block, helve);
    _world.Initialize(helve);
    Complete(helve, _world);
    if (!propped)
      helve.TogglePropped();
    ReflectionHelpers.SetField(helve, "_speed", speed);
    Turn(helve);
    BellyHelvePoses.Tesselates(_world);
    ClientTwin twin = ClientTwin.Stand(_world, helve)[0];
    Turn((BlockEntityBellyHelve)twin.Twin);
    Show(twin, (facing is "n" or "e" ? 1f : -1f) * LiftingPhase);
    Draw(twin, 120);
    return twin;
  }

  private static BEBehaviorMotion Motion(ClientTwin twin) =>
    BellyHelvePoses.Motion(twin);

  private void Draw(ClientTwin twin, int frames) {
    for (int i = 0; i < frames; i++)
      _world.StepTwinFrame(twin.Twin, Dt);
  }

  private void SetPhase(ClientTwin twin, float phase) {
    Show(twin, phase);
    Draw(twin, 3);
  }

  private static float DrawnPhase(ClientTwin twin) =>
    (float)ReflectionHelpers.GetField(twin.Twin, "_drawPhase")!;

  private static float[] Matrix(ClientTwin twin, string element) {
    System.Numerics.Matrix4x4 m = Motion(twin).PoseOf(element);
    return
    [
      m.M11,
      m.M12,
      m.M13,
      m.M14,
      m.M21,
      m.M22,
      m.M23,
      m.M24,
      m.M31,
      m.M32,
      m.M33,
      m.M34,
      m.M41,
      m.M42,
      m.M43,
      m.M44,
    ];
  }

  // Fails when the layout's moving section drops the ring, the beam or the head, or the post's clips key nothing: the
  // element stays in the still body.
  [Fact]
  public void The_ring_the_beam_the_head_and_the_post_are_parts() {
    ClientTwin twin = Twin(propped: false);
    BellyHelvePoses.Draw(twin);

    Assert.Equal(
      ["CamRing", "Faces/Hammer", "Helve", "Prop/Post"],
      Motion(twin)
        .Shown!.Parts.Select(p => p.Path)
        .Distinct()
        .Order(StringComparer.Ordinal)
    );
  }

  // Fails when the layout drops a moving part, or the drawn phase does not reach the poses: the matrices stay equal
  // between a phase in the lift and one in the drop.
  [Fact]
  public void A_frame_in_the_lift_moves_the_drawn_ring_beam_and_head() {
    ClientTwin twin = Twin(propped: false);
    Assert.NotEqual(RestPhase, DrawnPhase(twin), 3);
    Assert.Equal(LiftingPhase, DrawnPhase(twin), 3);
    var lifting = new Dictionary<string, float[]> {
      ["CamRing"] = Matrix(twin, "CamRing"),
      ["Helve"] = Matrix(twin, "Helve"),
      ["Hammer"] = Matrix(twin, "Hammer"),
    };

    SetPhase(twin, DroppedPhase);

    Assert.Equal(DroppedPhase, DrawnPhase(twin), 3);
    foreach ((string element, float[] before) in lifting)
      Assert.NotEqual(before, Matrix(twin, element));
  }

  private void Feed(ClientTwin twin, float angle, float speed) {
    BlockPos pos = twin.Server.Pos;
    MpRunAngles
      .For(_world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [pos.X],
          Y = [pos.Y],
          Z = [pos.Z],
          Slot = [NodeKey.Centre(pos).Slot],
          Angle = [angle],
          Speed = [speed],
        },
        0
      );
  }

  // Sets the run's shown angle outright, then its speed, so no catch-up toward the server's angle is left to run.
  private void Show(ClientTwin twin, float angle, float speed = 0f) {
    Feed(twin, angle, 0f);
    MpRunAngles.For(_world.ClientApi).Advance(10f, 0);
    if (speed != 0f)
      Feed(twin, angle, speed);
  }

  private void FedFrame(ClientTwin twin) {
    Draw(twin, 1);
  }

  private static float Wrap(float phase) =>
    (phase % MathF.Tau + MathF.Tau) % MathF.Tau;

  // Fails when the drawn phase takes only forward steps of the run's angle: a main turning against the working sense
  // leaves the ring, its shaft and its cams standing while the input shaft turns.
  [Fact]
  public void A_main_turned_backward_turns_the_drawn_ring() {
    ClientTwin twin = Twin(propped: true, speed: -Speed);
    Show(twin, 0f, -Speed);
    FedFrame(twin);
    float[] before = Matrix(twin, "CamRing");
    float phase = DrawnPhase(twin);
    for (int i = 0; i < 30; i++)
      FedFrame(twin);
    Assert.NotEqual(before, Matrix(twin, "CamRing"));
    Assert.Equal(Wrap(phase - 30 * Dt * Speed), DrawnPhase(twin), 2);
  }

  // Fails when the drawn phase drops the working sense or takes only forward steps of the run: the s and w facings
  // fail when it is dropped, the four backward rows when the clamp returns.
  [Theory]
  [InlineData("n", 1f)]
  [InlineData("e", 1f)]
  [InlineData("s", 1f)]
  [InlineData("w", 1f)]
  [InlineData("n", -1f)]
  [InlineData("e", -1f)]
  [InlineData("s", -1f)]
  [InlineData("w", -1f)]
  public void The_drawn_phase_follows_the_run_through_the_working_sense(
    string facing,
    float sign
  ) {
    float sense = facing is "n" or "e" ? 1f : -1f;
    ClientTwin twin = Twin(propped: true, sign * Speed, facing);
    Show(twin, 0f, sign * Speed);
    FedFrame(twin);
    float[] before = Matrix(twin, "CamRing");
    float phase = DrawnPhase(twin);
    for (int i = 0; i < 30; i++)
      FedFrame(twin);
    Assert.NotEqual(before, Matrix(twin, "CamRing"));
    Assert.Equal(
      Wrap(phase + sense * sign * 30 * Dt * Speed),
      DrawnPhase(twin),
      2
    );
  }

  private static float BeamDeg(ClientTwin twin) =>
    Motion(twin).MotionValue(BlockBellyHelve.BeamValue)!.Value;

  // Fails when the beam snaps to cycle 0 once the prop is set or jumps to its propped lift, or the ring stands under the
  // prop: the beam must move steadily toward its propped lift and the ring's matrix change every ten frames.
  [Fact]
  public void A_reversal_while_working_props_the_helve_and_turns_the_ring_back() {
    ClientTwin twin = Twin(propped: false);
    var server = (SeededHelve)twin.Server;
    Feed(twin, 0f, Speed);
    for (int i = 0; i < 20; i++)
      FedFrame(twin);
    double[] cap = CapCentre(twin);
    double[] proppedCap = CapCentre(Twin(propped: true));

    server.SpeedRadS = -Speed;
    server.AdvanceStroke(0.25f);
    twin.Twin.OnExchanged(twin.Twin.Block);
    var tree = new TreeAttribute();
    twin.Server.ToTreeAttributes(tree);
    var received = new TreeAttribute();
    received.FromBytes(tree.ToBytes());
    twin.Twin.FromTreeAttributes(received, twin.World.World);
    Assert.True(server.IsPropped);
    Feed(twin, 0f, -Speed);

    float start = BeamDeg(twin);
    float last = start;
    float[] ring = Matrix(twin, "CamRing");
    float direction = 0f;
    float step = 0f;
    for (int i = 1; i <= 60; i++) {
      FedFrame(twin);
      float deg = BeamDeg(twin);
      if (direction == 0f)
        direction = MathF.Sign(deg - start);
      Assert.True(
        (deg - last) * direction >= -1e-3f,
        $"frame {i}: the beam went {last} to {deg}"
      );
      step = MathF.Max(step, MathF.Abs(deg - last));
      last = deg;
      if (i % 10 == 0) {
        Assert.NotEqual(ring, Matrix(twin, "CamRing"));
        ring = Matrix(twin, "CamRing");
      }
    }

    Assert.NotEqual(0f, direction);
    Assert.NotEqual(start, last);
    Assert.True(
      step <= MathF.Abs(last - start) / 3f,
      $"a frame moves the beam {step} of {MathF.Abs(last - start)}"
    );
    double moved = Math.Sqrt(
      CapCentre(twin).Zip(cap, (a, b) => (a - b) * (a - b)).Sum()
    );
    double left = Math.Sqrt(
      CapCentre(twin).Zip(proppedCap, (a, b) => (a - b) * (a - b)).Sum()
    );
    Assert.True(moved * 16.0 > 1.0, $"the post moved {moved * 16.0:F2}");
    Assert.True(
      left * 16.0 < 0.1,
      $"the post ends {left * 16.0:F2} from its prop"
    );
  }

  private const float MidLift = 0.6f;
  private const float Falling = 1.1f;
  private const float FreeArc = 1.9f;

  // The greatest beam step of a frame: a third of its travel from the bare pad to the prop.
  private static readonly float StepLimit =
    MathF.Abs(
      BlockEntityBellyHelve.HelveDeg(
        BlockEntityBellyHelve.PropLift,
        BlockEntityBellyHelve.LandingDeg(0)
      ) - BlockEntityBellyHelve.LandingDeg(0)
    ) / 3f;

  private static float Sense(string facing) => facing is "n" or "e" ? 1f : -1f;

  private static void Shaft(ClientTwin twin, float speed) =>
    ReflectionHelpers.SetField(twin.Twin, "_speed", speed);

  private static float Deg(float lift, int layers = 0) =>
    BlockEntityBellyHelve.HelveDeg(
      lift,
      BlockEntityBellyHelve.LandingDeg(layers)
    );

  private static float Held(float phase) =>
    Deg(phase / BlockEntityBellyHelve.LiftArc);

  private static double CamToBeam(ClientTwin twin) {
    List<DrawnBox> cams = Boxes(twin, "Cam1", "Cam2", "Cam3");
    List<DrawnBox> beam = Boxes(twin, "Helve", "Hammer");
    Assert.NotEmpty(cams);
    Assert.NotEmpty(beam);
    return cams.Min(c => beam.Min(b => Clearance(c, b)));
  }

  private static int Blows(ClientTwin twin) =>
    ((ICoreClientAPI)twin.Twin.Api)
      .World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "PlaySoundAt");

  private static void Forget(ClientTwin twin) =>
    ((ICoreClientAPI)twin.Twin.Api).World.ClearReceivedCalls();

  // Turns the ring from one phase to another a frame at a time at Speed; returns the greatest beam step.
  private float TurnTo(ClientTwin twin, ref float phase, float to) {
    Shaft(twin, Speed);
    float most = 0f;
    while (phase < to) {
      float before = BeamDeg(twin);
      phase = MathF.Min(to, phase + Speed * Dt);
      Show(twin, phase);
      Draw(twin, 1);
      most = MathF.Max(most, MathF.Abs(BeamDeg(twin) - before));
    }
    return most;
  }

  // Stands the ring and draws; returns the greatest beam step.
  private float Stand(ClientTwin twin, int frames = 60) {
    Shaft(twin, 0f);
    float most = 0f;
    for (int i = 0; i < frames; i++) {
      float before = BeamDeg(twin);
      Draw(twin, 1);
      most = MathF.Max(most, MathF.Abs(BeamDeg(twin) - before));
    }
    return most;
  }

  // Fails when a stopped ring lets the beam down off its cam (mutant: CycleLift takes the ring's lift only while it
  // turns).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_stopped_ring_holds_the_beam_on_its_cam(string facing) {
    ClientTwin twin = Twin(propped: false, Speed, facing);
    Show(twin, Sense(facing) * MidLift);
    Draw(twin, 3);
    double working = CamToBeam(twin);

    Stand(twin);

    Assert.Equal(Held(MidLift), BeamDeg(twin), 3);
    double stopped = CamToBeam(twin);
    output.WriteLine($"{facing}: {working:F3} working, {stopped:F3} stopped");
    Assert.True(stopped >= working - 1e-3, $"{stopped} under {working}");
  }

  // Fails when a fall begun at the stop jumps or hangs (mutants: returns 0 at once; LiftAt at speed 0), sounds no
  // landing, or the restart lifts or sounds it again (mutants: the held lift not kept under; was > 0 dropped).
  [Fact]
  public void A_fall_begun_at_the_stop_runs_to_its_landing_once() {
    var loaded = SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    ClientTwin twin = Twin(propped: false);
    float phase = LiftingPhase;
    TurnTo(twin, ref phase, Falling);
    float falling = BeamDeg(twin);
    Assert.NotEqual(Deg(0f), falling, 1);
    Forget(twin);

    float most = Stand(twin, 6);
    Assert.InRange(BeamDeg(twin), falling + 0.1f, Deg(0f) - 0.1f);
    most = MathF.Max(most, Stand(twin, 20));

    Assert.Equal(Deg(0f), BeamDeg(twin), 3);
    Assert.InRange(most, 0f, StepLimit);
    Assert.Equal(1, Blows(twin));

    most = TurnTo(twin, ref phase, 2f);
    Assert.Equal(0f, most, 3);
    Assert.Equal(1, Blows(twin));
  }

  // Fails when a ring stopped between cams holds the beam up, or a stopped helve sounds a blow or a lift (mutant: the
  // stopped landing test drops was > 0).
  [Fact]
  public void A_ring_stopped_between_cams_leaves_the_head_on_the_pad() {
    var loaded = SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    ClientTwin twin = Twin(propped: false);
    float phase = LiftingPhase;
    TurnTo(twin, ref phase, FreeArc);
    Forget(twin);
    loaded.Clear();

    Stand(twin);

    Assert.Equal(Deg(0f), BeamDeg(twin), 3);
    Assert.Equal(0, Blows(twin));
    Assert.Equal(0, Lifts(loaded));
  }

  // Fails when a restart moves the held beam from where it stood (mutant: CycleLift takes the ring's lift only while it
  // turns).
  [Fact]
  public void A_held_helve_goes_on_from_where_it_stood() {
    ClientTwin twin = Twin(propped: false);
    float phase = LiftingPhase;
    TurnTo(twin, ref phase, MidLift);
    Stand(twin);
    float held = BeamDeg(twin);

    Shaft(twin, Speed);
    Draw(twin, 1);

    Assert.Equal(held, BeamDeg(twin), 3);
    Assert.InRange(TurnTo(twin, ref phase, FreeArc), 0.01f, StepLimit);
  }

  // Fails when a stopped helve met first is off its ring's phase (mutant: the lift taken only while the ring turns) or
  // sounds a blow between cams (mutant: the was > 0 test dropped).
  [Theory]
  [InlineData(MidLift)]
  [InlineData(FreeArc)]
  public void A_stopped_helve_met_first_is_drawn_by_its_ring(float at) {
    var loaded = SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    ClientTwin twin = Twin(propped: false, 0f);
    // A ring no packet has named is drawn at 0.
    SetPhase(twin, 0f);
    Forget(twin);

    Show(twin, at);
    Draw(twin, 30);

    Assert.Equal(at, DrawnPhase(twin), 3);
    Assert.Equal(at == MidLift ? Held(at) : Deg(0f), BeamDeg(twin), 3);
    Assert.Equal(0, Blows(twin));
  }

  // Fails when the prop in and out of a stopped helve keeps the cycle of the phase before the prop (mutant: the
  // assignment under the prop dropped).
  [Theory]
  [InlineData(MidLift)]
  [InlineData(FreeArc)]
  public void The_prop_out_sets_a_stopped_helve_on_what_its_ring_holds(float to) {
    var loaded = SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    ClientTwin twin = Twin(propped: false);
    float phase = LiftingPhase;
    TurnTo(twin, ref phase, 0.9f);
    Stand(twin);
    Toggle(twin);
    Stand(twin, 90);
    Assert.Equal(Deg(BlockEntityBellyHelve.PropLift), BeamDeg(twin), 3);
    Show(twin, to);
    Draw(twin, 3);
    Assert.Equal(Deg(BlockEntityBellyHelve.PropLift), BeamDeg(twin), 3);
    Forget(twin);

    Toggle(twin);
    float most = Stand(twin, 120);

    Assert.Equal(to == MidLift ? Held(to) : Deg(0f), BeamDeg(twin), 3);
    Assert.InRange(most, 0f, StepLimit);
    Assert.Equal(0, Blows(twin));
  }

  private void Stage(ClientTwin twin, int stage) {
    var tree = new TreeAttribute();
    twin.Twin.ToTreeAttributes(tree);
    tree.SetInt("currentStage", stage);
    tree.RemoveAttribute("currentStageName");
    twin.Twin.FromTreeAttributes(tree, twin.World.World);
  }

  // Fails when the beam hangs where no ring is (mutant: CamUnder drops RingFitted), or a helve short of its last
  // stage with the ring in lets the beam through the cam (mutant: CamUnder asks IsWorking).
  [Fact]
  public void The_cam_holds_only_while_the_ring_is_in() {
    var loaded = SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    ClientTwin twin = Twin(propped: false);
    var helve = (BlockEntityBellyHelve)twin.Twin;
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        helve.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    float phase = LiftingPhase;
    TurnTo(twin, ref phase, MidLift);
    Stand(twin);

    Stage(twin, rcc.Stages.Length - 2);
    Stand(twin);
    Assert.False(helve.IsConstructed);
    Assert.True(helve.RingFitted);
    Assert.Equal(Held(MidLift), BeamDeg(twin), 3);

    Stage(twin, 0);
    Forget(twin);
    float most = Stand(twin);
    Assert.False(helve.RingFitted);
    Assert.Equal(Deg(0f), BeamDeg(twin), 3);
    Assert.InRange(most, 0f, StepLimit);
    Assert.Equal(0, Blows(twin));
  }

  private static void Lay(ClientTwin twin, int layers) {
    var helve = (BlockEntityBellyHelve)twin.Twin;
    for (int y = 0; y < layers; y++)
      helve.Pad.Voxels[7, y, 7] = 1;
    ReflectionHelpers.SetField(helve, "_padStale", true);
  }

  // Fails when work laid under a held head moves the beam (mutant: the landing is latched at every frame), or the head
  // on the pad does not come to rest on work laid under it (mutant: the landing read from a bare pad).
  [Theory]
  [InlineData(MidLift, true)]
  [InlineData(FreeArc, false)]
  public void Work_laid_under_a_held_head_leaves_it_where_it_is(
    float at,
    bool raised
  ) {
    ClientTwin twin = Twin(propped: false);
    float phase = LiftingPhase;
    TurnTo(twin, ref phase, at);
    Stand(twin);
    float held = BeamDeg(twin);

    Lay(twin, 2);
    Draw(twin, 5);

    Assert.Equal(raised ? held : Deg(0f, 2), BeamDeg(twin), 3);
    TurnTo(twin, ref phase, MathF.Tau / 3f + FreeArc);
    Assert.Equal(Deg(0f, 2), BeamDeg(twin), 3);
  }

  // Fails when the layout names the ring's shaft or a cam in place of the ring: the others stand while it turns.
  [Fact]
  public void The_shaft_and_the_cams_turn_with_the_ring() {
    ClientTwin twin = Twin(propped: false);
    float[] shaft = Matrix(twin, "CamRing/Shaft");

    foreach (
      string child in new[] { "Shaft", "Cam1", "Cam2", "Cam3", "MainLaps" }
    )
      Assert.Equal(Matrix(twin, "CamRing"), Matrix(twin, $"CamRing/{child}"));

    SetPhase(twin, DroppedPhase);

    Assert.NotEqual(shaft, Matrix(twin, "CamRing/Shaft"));
    Assert.Equal(Matrix(twin, "CamRing"), Matrix(twin, "CamRing/Shaft"));
  }

  // Fails when the beam's angle is held by the class and not by the helve: the one drawn last poses both.
  [Fact]
  public void A_second_helve_keeps_its_own_pose() {
    ClientTwin first = Twin(propped: false);
    ClientTwin second = Twin(propped: false);
    Assert.NotEqual(first.Server.Pos, second.Server.Pos);
    float[] before = Matrix(second, "Helve");
    float[] ringBefore = Matrix(second, "CamRing");

    SetPhase(first, DroppedPhase);
    Draw(second, 3);

    Assert.Equal(DroppedPhase, DrawnPhase(first), 3);
    Assert.Equal(LiftingPhase, DrawnPhase(second), 3);
    Assert.NotEqual(Matrix(first, "Helve"), Matrix(second, "Helve"));
    Assert.Equal(before, Matrix(second, "Helve"), Near);
    Assert.Equal(ringBefore, Matrix(second, "CamRing"), Near);
  }

  private static readonly double[] LipAngles = [0.7, -2.3, 9.9, -40.2];

  // Fails when the ring, carrying both port lips, is posed off the run's absolute angle in the working sense and so off its
  // neighbour shafts' drawn angle (mutants: the delta stepping back, the sense dropped for the s and w facings).
  [Theory]
  [InlineData("n", 1)]
  [InlineData("e", 1)]
  [InlineData("s", -1)]
  [InlineData("w", -1)]
  public void Each_port_lip_is_drawn_at_its_neighbour_shafts_angle(
    string facing,
    int sense
  ) {
    ClientTwin twin = Twin(propped: true, Speed, facing);
    foreach (double angle in LipAngles) {
      Show(twin, (float)angle);
      Draw(twin, 1);
      System.Numerics.Matrix4x4 ring = Motion(twin).PoseOf("CamRing");
      double lip = sense * Math.Atan2(ring.M23, ring.M22);
      double gap = Math.IEEERemainder(lip - angle, Math.Tau);
      Assert.True(Math.Abs(gap) < 1e-3, $"{facing} at {angle}: off by {gap}");
    }
  }

  // The step of 0.01 rad of cam phase, from the start phase, in which the helve's tick lands its blow; 0 when none.
  private static int BlowStep(SeededHelve server, int sense, float startPhase) {
    server.SpeedRadS = sense * Speed;
    server.Angle = sense * (double)startPhase;
    server.AdvanceStroke(0.1f);
    for (int step = 1; step <= 200; step++) {
      server.Angle = sense * (startPhase + 0.01 * step);
      if (server.AdvanceStroke(0.1f) > 0)
        return step;
    }
    return 0;
  }

  // Fails when the blow lands, before or after a save and load, in any step but the one where the drawn cam's lift ends (mutants:
  // the server's phase accumulated from its own rest, the sense dropped for one facing, the phase offset from the drawn one).
  [Theory]
  [InlineData("n", 1)]
  [InlineData("e", 1)]
  [InlineData("s", -1)]
  [InlineData("w", -1)]
  public void A_blow_lands_when_the_drawn_cam_reaches_the_tup(
    string facing,
    int sense
  ) {
    const float start = 0.2f;
    ClientTwin twin = Twin(propped: false, Speed, facing);
    var server = (SeededHelve)twin.Server;
    var saved = new TreeAttribute();
    server.ToTreeAttributes(saved);

    int step = BlowStep(server, sense, start);

    ClientTwin loaded = Twin(propped: false, Speed, facing);
    loaded.Server.FromTreeAttributes(saved, _world.World);
    Assert.Equal(step, BlowStep((SeededHelve)loaded.Server, sense, start));
    Assert.InRange(step, 1, 200);
    Show(twin, (float)(sense * (start + 0.01 * step)));
    Draw(twin, 1);
    float past =
      DrawnPhase(twin) % (MathF.Tau / BlockEntityBellyHelve.Cams)
      - BlockEntityBellyHelve.LiftArc;
    Assert.InRange(past, 0f, 0.0101f);
  }

  private static readonly IEqualityComparer<float> Near =
    EqualityComparer<float>.Create((a, b) => MathF.Abs(a - b) < 1e-4f);

  private sealed record DrawnBox(
    double[] Centre,
    double[][] Axes,
    double[] Half
  );

  private static void Collect(ShapeElement element, List<ShapeElement> into) {
    into.Add(element);
    foreach (ShapeElement child in element.Children ?? [])
      Collect(child, into);
  }

  private static List<DrawnBox> Boxes(ClientTwin twin, params string[] roots) {
    var elements = new List<ShapeElement>();
    foreach (string root in roots)
      Collect(BellyHelvePoses.Element(root), elements);
    var boxes = new List<DrawnBox>();
    foreach (ShapeElement element in elements.Distinct()) {
      if (element.From == null || element.To == null)
        continue;
      double[] size =
      [
        .. element.To.Zip(element.From, (to, from) => to - from),
      ];
      if (size.All(d => d == 0))
        continue;
      float[] m = BellyHelvePoses.Placed(twin, element);
      var axes = new double[3][];
      var half = new double[3];
      for (int i = 0; i < 3; i++) {
        double[] column = [m[4 * i], m[4 * i + 1], m[4 * i + 2]];
        double norm = Math.Sqrt(column.Sum(c => c * c));
        axes[i] = [.. column.Select(c => c / norm)];
        half[i] = size[i] / 16.0 * norm / 2.0;
      }
      double[] centre = new double[3];
      for (int r = 0; r < 3; r++)
        centre[r] =
          m[12 + r]
          + (m[r] * size[0] + m[4 + r] * size[1] + m[8 + r] * size[2]) / 32.0;
      boxes.Add(new DrawnBox(centre, axes, half));
    }
    return boxes;
  }

  private static double Dot(double[] a, double[] b) =>
    a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

  private static double[] Cross(double[] a, double[] b) =>
    [
      a[1] * b[2] - a[2] * b[1],
      a[2] * b[0] - a[0] * b[2],
      a[0] * b[1] - a[1] * b[0],
    ];

  // The greatest gap, in voxels, over the separating axes of two oriented boxes: positive when they are apart, minus
  // the least overlap when they meet.
  private static double Clearance(DrawnBox a, DrawnBox b) {
    double[] d = [.. a.Centre.Zip(b.Centre, (x, y) => y - x)];
    var axes = new List<double[]>(a.Axes.Concat(b.Axes));
    foreach (double[] u in a.Axes)
      foreach (double[] v in b.Axes) {
        double[] c = Cross(u, v);
        double norm = Math.Sqrt(Dot(c, c));
        if (norm > 1e-6)
          axes.Add([.. c.Select(x => x / norm)]);
      }
    double best = double.NegativeInfinity;
    foreach (double[] axis in axes) {
      double reach = 0;
      for (int i = 0; i < 3; i++)
        reach +=
          a.Half[i] * Math.Abs(Dot(a.Axes[i], axis))
          + b.Half[i] * Math.Abs(Dot(b.Axes[i], axis));
      best = Math.Max(best, Math.Abs(Dot(d, axis)) - reach);
    }
    return best * 16.0;
  }

  // The least clearance, in voxels, between a box of the post and a box of the beam as drawn this frame.
  private static double PostToBeam(ClientTwin twin) {
    List<DrawnBox> post = Boxes(twin, "Post");
    List<DrawnBox> beam = Boxes(twin, "Helve", "Hammer");
    Assert.NotEmpty(post);
    Assert.NotEmpty(beam);
    return post.Min(p => beam.Min(b => Clearance(p, b)));
  }

  private static double[] CapCentre(ClientTwin twin) =>
    Boxes(twin, "Cap").Single().Centre;

  // Replays the same-block exchange that MarkDirty(true) sends ahead of the block entity's tree.
  private static void Toggle(ClientTwin twin) {
    ((BlockEntityBellyHelve)twin.Server).TogglePropped();
    twin.Twin.OnExchanged(twin.Twin.Block);
    var tree = new TreeAttribute();
    twin.Server.ToTreeAttributes(tree);
    var received = new TreeAttribute();
    received.FromBytes(tree.ToBytes());
    twin.Twin.FromTreeAttributes(received, twin.World.World);
  }

  private double Worst(ClientTwin twin, string label, int frames) {
    double worst = double.PositiveInfinity;
    int at = 0;
    for (int i = 0; i < frames; i++) {
      Draw(twin, 1);
      double clearance = PostToBeam(twin);
      if (clearance < worst) {
        worst = clearance;
        at = i + 1;
      }
    }
    output.WriteLine(
      $"{label}: worst clearance {worst:F3} voxels at frame {at}"
    );
    return worst;
  }

  // Fails when PlayProp swaps the prop and unprop clips (the propped post lies
  // back 11.7 clear of the beam) or when the post's shank and cap return to their first length (0.21 deep in the flange).
  [Fact]
  public void The_post_holds_the_propped_beam_and_lies_clear_knocked_out() {
    double propped = PostToBeam(Twin(propped: true));
    double knockedOut = PostToBeam(Twin(propped: false));
    output.WriteLine($"propped {propped:F3}, knocked out {knockedOut:F3}");

    Assert.True(
      propped is >= -0.02 and <= 0.15,
      $"the propped post is {propped:F3} clear of the beam"
    );
    Assert.True(
      knockedOut >= 3.0,
      $"the knocked-out post is {knockedOut:F3} clear"
    );
  }

  // Fails when PropRiseS is 1.2: the beam is still low while the post swings up, and it sits in the beam.
  [Fact]
  public void No_frame_of_the_prop_sets_the_post_in_the_beam() {
    ClientTwin twin = Twin(propped: false);
    Toggle(twin);

    double worst = Worst(twin, "prop", 90);

    Assert.True(worst >= -0.02, $"the post is {-worst:F3} deep in the beam");
  }

  // Fails when PropHoldS is 0: the beam drops while the post is still upright under it.
  [Fact]
  public void No_frame_of_the_knock_out_sets_the_post_in_the_beam() {
    ClientTwin twin = Twin(propped: true);
    Toggle(twin);

    double worst = Worst(twin, "knock out", 72);

    Assert.True(worst >= -0.02, $"the post is {-worst:F3} deep in the beam");
  }

  // Fails when a toggle shows the clip's end at once (PlayProp given 0 seconds), so one frame carries the whole travel
  // of the post.
  [Fact]
  public void The_prop_swings_through_its_frames_on_the_toggling_client() {
    ClientTwin twin = Twin(propped: false);
    double[] knockedOut = CapCentre(twin);
    double[] propped = CapCentre(Twin(propped: true));
    double travel =
      Math.Sqrt(knockedOut.Zip(propped, (a, b) => (a - b) * (a - b)).Sum())
      * 16.0;
    Assert.True(travel > 1.0, $"the cap travels {travel:F2}");

    foreach (
      (int frames, double[] to, string label) in new[]
      {
        (60, propped, "prop"),
        (40, knockedOut, "unprop"),
      }
    ) {
      Toggle(twin);
      double[] last = CapCentre(twin);
      int moving = 0;
      double step = 0;
      for (int i = 0; i < frames; i++) {
        Draw(twin, 1);
        double[] now = CapCentre(twin);
        double moved =
          Math.Sqrt(now.Zip(last, (a, b) => (a - b) * (a - b)).Sum()) * 16.0;
        if (moved > 1e-4)
          moving++;
        step = Math.Max(step, moved);
        last = now;
      }
      double miss =
        Math.Sqrt(last.Zip(to, (a, b) => (a - b) * (a - b)).Sum()) * 16.0;
      output.WriteLine(
        $"{label}: moving {moving} of {frames}, biggest step {step:F3} of {travel:F3}, ends {miss:F3} from rest"
      );

      Assert.True(
        moving >= frames * 3 / 4,
        $"{label}: the post moves on {moving} of {frames} frames"
      );
      Assert.True(
        step <= travel / 3.0,
        $"{label}: a frame moves the cap {step:F3} of {travel:F3}"
      );
      Assert.True(
        miss < 0.1,
        $"{label}: the post ends {miss:F3} from its rest"
      );
    }
  }

  // Fails when OnExchanged keeps the parts of the old facing after the block changes.
  [Fact]
  public void An_exchange_to_another_facing_rebuilds_the_parts() {
    ClientTwin twin = Twin(propped: true);
    BellyHelvePoses.Draw(twin);
    MotionPart[] before = [.. Motion(twin).Parts];
    Block east = twin.World.World.GetBlock(
      new AssetLocation("iiex:forming-bellyhelve-e")
    );
    twin.Twin.OnExchanged(east);
    BellyHelvePoses.Draw(twin);
    Assert.NotEmpty(before);
    Assert.NotEmpty(Motion(twin).Parts);
    Assert.Empty(Motion(twin).Parts.Intersect(before));
  }

  private static int Lifts(
    List<(SoundParams Made, ILoadedSound Sound)> loaded
  ) => loaded.Count(l => l.Made.Location.Equals(IiexSounds.HelveLift));

  // Fails when a cam coming under the lifter plays no lift, plays one for a step inside a lift, or plays one with the
  // prop in (mutant: the contact test drops IsWorking, or OnRenderFrame skips the call).
  [Theory]
  [InlineData(1.0f, 2.5f, false, 1)]
  [InlineData(0.3f, 1.8f, false, 0)]
  [InlineData(1.0f, 2.5f, true, 0)]
  public void A_cam_contact_plays_one_lift(
    float from,
    float to,
    bool propped,
    int lifts
  ) {
    var loaded = SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    ClientTwin twin = Twin(propped);
    SetPhase(twin, from);
    loaded.Clear();

    SetPhase(twin, to);

    Assert.Equal(lifts, Lifts(loaded));
  }

  // Fails when the lift repeats or is never freed (mutants: PlayLift without SetLooping; without DisposeOnFinish).
  [Fact]
  public void A_lift_plays_once_and_is_freed() {
    var loaded = SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    ClientTwin twin = Twin(propped: false);
    SetPhase(twin, 1.0f);
    loaded.Clear();
    SetPhase(twin, 2.5f);

    var (made, sound) = loaded.Single(l =>
      l.Made.Location.Equals(IiexSounds.HelveLift)
    );
    sound.Received(1).SetLooping(false);
    Assert.True(made.DisposeOnFinish);
  }

  // Fails when the lift's pitch does not follow the shaft's speed (mutant: PlayLift plays at a fixed pitch).
  [Fact]
  public void A_lift_is_played_at_the_shafts_rate() {
    var loaded = SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    var pitches = new List<float>();
    foreach (float speed in new[] { 2f, 3.5f }) {
      ClientTwin twin = Twin(propped: false, speed);
      SetPhase(twin, 1.0f);
      loaded.Clear();
      SetPhase(twin, 2.5f);
      pitches.Add(
        loaded
          .Single(l => l.Made.Location.Equals(IiexSounds.HelveLift))
          .Made.Pitch
      );
    }

    Assert.Equal(0.663f, pitches[0], 2);
    Assert.Equal(1.16f, pitches[1], 2);
  }

  // Fails when the prop plays the same door for set and knocked out, or none, or at a refused toggle (mutant:
  // SoundProp plays the close for both).
  [Fact]
  public void The_prop_closes_when_set_and_opens_when_knocked_out() {
    ClientTwin twin = Twin(propped: true);
    var helve = (BlockEntityBellyHelve)twin.Server;
    _world.World.ClearReceivedCalls();

    helve.TogglePropped();
    helve.TogglePropped();

    Assert.Equal(
      [ExSounds.CokeOvenDoorOpen, ExSounds.CokeOvenDoorClose],
      _world
        .World.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "PlaySoundAt")
        .Select(c => c.GetArguments()[0])
        .OfType<AssetLocation>()
        .ToArray()
    );
  }

  // Fails when Contacted counts a backward step, a standing one, or a step that crosses no multiple of the cam spacing.
  [Theory]
  [InlineData(2.0f, 2.2f, true)]
  [InlineData(2.2f, 2.0f, false)]
  [InlineData(2.2f, 2.2f, false)]
  [InlineData(0.1f, 2.0f, false)]
  [InlineData(6.2f, 0.1f, true)]
  [InlineData(3.0f, 3.5f, false)]
  public void Contact_is_a_forward_step_across_a_cam(
    float prev,
    float phase,
    bool contact
  ) => Assert.Equal(contact, BlockEntityBellyHelve.Contacted(prev, phase));
}
