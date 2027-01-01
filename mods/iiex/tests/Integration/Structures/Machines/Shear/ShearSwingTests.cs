using System;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's stop motion: the tooth a piece laid waits for, the one turn of the eccentric that cuts it, the
/// drawn train and the clank at the end of the cut.</summary>
public partial class ShearStationTests {
  private static (TestWorld World, BlockEntityShear Shear, BlockPos Pos) Bladed(
    float wheel,
    float speed = 1f
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, speed, angle: wheel * BlockEntityShear.CrankRatio);
    return (world, shear, pos);
  }

  // Input-shaft radians from the click to the lever down again, for a tooth `wheel` radians of the loose wheel away.
  private static float FromTooth(float wheel) =>
    BlockEntityShear.StrokeAngleRad + wheel * BlockEntityShear.CrankRatio;

  private static IWorldAccessor ClientWorld() {
    var world = Substitute.For<IWorldAccessor>();
    world.Side.Returns(EnumAppSide.Client);
    return world;
  }

  private static string[] Sounds(IWorldAccessor world) =>
    [
      .. world
        .ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "PlaySoundAt")
        .Select(c =>
          string.Join(",", c.GetArguments().Select(a => a?.ToString()))
        ),
    ];

  // Fails when a piece waits for another tooth than the one the wheel brings round next, by the way it turns (mutants:
  // NextTooth always forward; Teeth 2).
  [Theory]
  [InlineData(0f, 1f, 0, 0f)]
  [InlineData(0.5f, 1f, 1, MathF.PI / 2f - 0.5f)]
  [InlineData(6f, 1f, 0, MathF.Tau - 6f)]
  [InlineData(0.5f, -1f, 0, 0.5f)]
  [InlineData(6f, -1f, 3, 6f - 1.5f * MathF.PI)]
  public void A_piece_laid_waits_for_the_next_tooth(
    float wheel,
    float speed,
    int tooth,
    float away
  ) {
    (TestWorld world, BlockEntityShear shear, _) = Bladed(wheel, speed);
    Assert.Equal(-1, shear.Tooth);

    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Assert.Equal(tooth, shear.Tooth);
    Assert.Equal(FromTooth(away), shear.Remaining, 3);
    Assert.Equal(0f, shear.Eccentric, 3);
  }

  // Fails when the eccentric starts before its tooth has come, the product drops elsewhere than at half its turn
  // (mutant: ReturnRad 0), or the shear takes a piece before the lever is down.
  [Fact]
  public void A_piece_is_cut_at_half_the_eccentrics_turn_and_the_next_waits_for_the_lever() {
    (TestWorld world, BlockEntityShear shear, _) = Bladed(0.5f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Advance(shear, (MathF.PI / 2f - 0.5f) * BlockEntityShear.CrankRatio - 0.3f);
    Assert.Equal(0f, shear.Eccentric);
    Advance(shear, 1f);
    Assert.InRange(shear.Eccentric, 0.1f, 0.3f);
    for (int tick = 0; tick < 240 && shear.IsCutting; tick++) {
      Assert.Empty(world.Drops);
      Roll(shear, 0.25f);
    }

    Assert.NotEmpty(world.Drops);
    int dropped = world.Drops.Count;
    Assert.InRange(
      shear.Remaining,
      BlockEntityShear.StrokeAngleRad / 2f - 0.26f,
      BlockEntityShear.StrokeAngleRad / 2f
    );
    Assert.Equal(ShearVerdict.Busy, shear.TryCrop(Stock(world)).Verdict);
    Advance(shear, BlockEntityShear.StrokeAngleRad / 2f - 0.5f);
    Assert.True(shear.IsStroking);
    Advance(shear, 0.75f);
    Assert.False(shear.IsStroking);
    Assert.Equal(-1, shear.Tooth);
    Assert.Equal(0f, shear.Eccentric);
    Assert.Equal(dropped, world.Drops.Count);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
  }

  // Fails when a stroke short of its cut goes on from where the wheel stood before the run's angle jumped (mutant: the
  // second CatchTooth of StrokeLeft dropped).
  [Fact]
  public void A_stroke_short_of_its_cut_waits_for_a_tooth_again_after_a_jump() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0.5f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Jump(world, -0.2 * BlockEntityShear.CrankRatio, pos);
    shear.AdvanceStroke(0.25f);

    Assert.Equal(1, shear.Tooth);
    Assert.Equal(FromTooth(MathF.PI / 2f - 0.3f), shear.Remaining, 3);
  }

  // Fails when a cut under way waits for a tooth again after a jump (mutant: the re-catch not held to strokes short of
  // their cut), or the eccentric jumps with the wheel (mutant: ToothAt not called).
  [Fact]
  public void A_stroke_in_its_cut_goes_on_by_the_turn_after_a_jump() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    IntoCut(shear, 1f);
    Assert.True(shear.IsCutting);
    float left = shear.Remaining;
    float eccentric = shear.Eccentric;

    Jump(world, 1.2 * BlockEntityShear.CrankRatio, pos);
    shear.AdvanceStroke(0.25f);

    Assert.Equal(left, shear.Remaining, 3);
    Assert.InRange(
      CircularGap(eccentric, shear.Eccentric),
      0d,
      ShearCrank.ToothRad / 2f
    );
  }

  private static readonly double[] NodeAngles = [0d, 0.7, -1.3, 3d, 7.9, -13d];

  private static double CircularGap(double a, double b) {
    double gap = (a - b) % (2 * Math.PI);
    return Math.Min(Math.Abs(gap), 2 * Math.PI - Math.Abs(gap));
  }

  // Fails when the server's wheel is not the phase of the run's absolute angle, at each orientation and at negative
  // angles and angles above a turn (mutant: Wheel adds the angle's change since it last read, from phase 0).
  [Fact]
  public void The_server_wheel_is_the_phase_of_the_nodes_angle_on_every_orientation() {
    foreach (string orientation in new[] { "ns", "we" })
      foreach (double node in NodeAngles) {
        (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
          orientation: orientation
        );
        Turning(world, pos, angle: node);
        int sign = MPAnim.FaceSign(
          ((BlockShear)world.GetBlock(pos)).ShaftPositiveEnd
        );

        Assert.InRange(
          CircularGap(shear.Wheel, sign * node / BlockEntityShear.CrankRatio),
          0d,
          0.001d
        );
        Assert.InRange(shear.Wheel, 0f, MathF.Tau - 1e-6f);
      }
  }

  // Fails when the drawn eccentric depends on the angles drawn before, with the clutch out or in (mutant: DrawTrain adds
  // the turn since the last angle to the drawn phase).
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  public void The_drawn_eccentric_is_the_same_by_a_walk_to_the_angle_and_by_a_reload(
    string orientation
  ) {
    IWorldAccessor client = ClientWorld();
    BlockEntityShear Caught(double? drawnBefore = null) {
      (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
        Registry(),
        orientation: orientation
      );
      shear.TryFitBlades(Blades(world, 1), out _);
      Turning(world, pos);
      if (drawnBefore is { } node)
        shear.DrawTrain(client, node, 1f);
      Assert.True(shear.TryCrop(Stock(world)).Accepted);
      Assert.Equal(0, shear.Tooth);
      return shear;
    }
    BlockEntityShear walked = Caught(3.0);
    BlockEntityShear reloaded = Caught();
    foreach (double node in new[] { 0.2, 1.0, 5.0, 2.0, 7.9, 9.5 })
      walked.DrawTrain(client, node, 1f);

    reloaded.DrawTrain(client, 9.5, 1f);

    Assert.Equal(Drawn(reloaded), Drawn(walked), 3);
    Assert.InRange(
      CircularGap(
        Drawn(walked),
        MPAnim.FaceSign(((BlockShear)reloaded.Block).ShaftPositiveEnd)
          * 9.5
          / BlockEntityShear.CrankRatio
      ),
      0d,
      0.001d
    );
  }

  // Fails when the eccentric is drawn turning forward on a run turning backward, or a run that stopped in a backward
  // stroke draws it on the other side of its turn (mutant: `forward` true at speed 0).
  [Theory]
  [InlineData(1f)]
  [InlineData(-1f)]
  public void The_eccentric_is_drawn_turning_with_the_run_and_stands_when_it_stops(
    float speed
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f, speed);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    IWorldAccessor client = ClientWorld();

    shear.DrawTrain(client, speed * 0.25 * BlockEntityShear.CrankRatio, speed);
    Assert.Equal(speed > 0f ? 0.25f : MathF.Tau - 0.25f, Drawn(shear), 3);

    Advance(shear, BlockEntityShear.CrankRatio);
    double angle = MpRun.Read(world.Networks, NodeKey.Centre(pos)).AngleRad;
    shear.DrawTrain(client, angle, speed);
    Assert.Equal(speed > 0f ? 1f : MathF.Tau - 1f, Drawn(shear), 3);
    Assert.Equal(shear.Eccentric, Drawn(shear), 3);
    shear.DrawTrain(client, angle, 0f);
    Assert.Equal(speed > 0f ? 1f : MathF.Tau - 1f, Drawn(shear), 3);
  }

  // Fails when the shaft's positive end is read as another face than south on the ns shear.
  [Fact]
  public void The_shafts_positive_end_points_south_on_the_ns_shear() {
    (TestWorld world, _, BlockPos pos) = Shear();

    Assert.Equal(
      BlockFacing.SOUTH,
      ((BlockShear)world.GetBlock(pos)).ShaftPositiveEnd
    );
  }

  private static float Drawn(BlockEntityShear shear) =>
    (float)ReflectionHelpers.GetField(shear, "_drawPhase")!;

  // Fails when the cut ends where the shipped clip draws the moving blade above its lowest (mutant: ShearCrank.CloseRad
  // 2.8). The tail lies loose on the eccentric: the clip is lowest a frame past half the turn, by under 0.02 voxels.
  [Fact]
  public void The_blade_closes_where_the_clip_draws_it_lowest() {
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "shear.json"
        )
      )
    )!;
    Animation cycle = shape.Animations.Single(a => a.Code == "cycle");

    float lowest = cycle.KeyFrames.Min(k => TopBladeHeight(shape, k));
    float close = TopBladeHeight(
      shape,
      cycle.KeyFrames.Single(k =>
        k.Frame == (int)MathF.Round(ShearCrank.Frame(ShearCrank.CloseRad))
      )
    );

    Assert.Equal(ShearCrank.Frames, cycle.QuantityFrames);
    Assert.InRange(16f * (close - lowest), 0f, 0.02f);
  }

  // The elements from the root of `level` down to `name`; empty when it is not under it.
  private static ShapeElement[] PathTo(ShapeElement[]? level, string name) {
    foreach (ShapeElement element in level ?? []) {
      if (element.Name == name)
        return [element];
      if (PathTo(element.Children, name) is { Length: > 0 } rest)
        return [element, .. rest];
    }
    return [];
  }

  // The height of the middle of the moving blade's lower edge with the clip held at the keyframe, in blocks.
  private static float TopBladeHeight(Shape shape, AnimationKeyFrame at) {
    float[] m = Mat4f.Create();
    ShapeElement[] path = PathTo(shape.Elements, "BladeTopLand");
    foreach (ShapeElement element in path) {
      var pose = new ElementPose();
      if (
        at.Elements.TryGetValue(element.Name, out AnimationKeyFrameElement? key)
      )
        pose.degZ = (float)(key.RotationZ ?? 0);
      m = Mat4f.Mul(
        Mat4f.Create(),
        m,
        element.GetLocalTransformMatrix(0, null, pose)
      );
    }
    ShapeElement blade = path[^1];
    float middle = (float)(blade.To[0] - blade.From[0]) / 32f;
    return Mat4f.MulWithVec4(m, [middle, 0f, 0f, 1f])[1];
  }

  // A client's copy of the shear as the server's last sync left it.
  private static void Sync(
    TestWorld world,
    BlockEntityShear server,
    BlockEntityShear client
  ) {
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    client.FromTreeAttributes(tree, world.World);
  }

  // Fails when a client reads the stroke's speed off the run, which it does not hold, and so shows every stroke
  // stalled (mutant: BlockEntityMpBench.Speed always MathF.Abs(Run.SpeedRadS)).
  [Fact]
  public void A_client_shows_a_turning_stroke_cutting_and_a_stopped_one_stalled() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    var client = new TestShear(null) { Block = shear.Block };
    Sync(world, shear, client);
    var capi = Substitute.For<ICoreClientAPI>();
    capi.Side.Returns(EnumAppSide.Client);
    ReflectionHelpers.SetField(client, "Api", capi);

    Assert.True(client.IsStroking);
    Assert.Equal(shear.Remaining, client.SecondsLeft, 3);
    Assert.Equal(BlockEntityShear.StrokeAngleRad / 2f, client.SecondsToCut, 3);

    Stopped(world, pos);
    Sync(world, shear, client);
    Assert.True(client.IsStroking);
    Assert.Equal(0f, client.SecondsLeft);
    Assert.Equal(0f, client.SecondsToCut);
  }

  // Fails when a run that stops under a piece sends nothing, leaving a client on the last turning speed (mutant:
  // SyncStop never marks dirty).
  [Fact]
  public void A_run_that_stops_under_a_piece_is_synced_once() {
    (TestWorld world, BlockEntityShear _, BlockPos pos) = Bladed(0f);
    var shear = new StopShear();
    world.Place(pos, world.GetBlock(pos), shear);
    world.Initialize(shear);
    PlantRcc(shear, Stages - 1);
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    shear.ToTreeAttributes(new TreeAttribute());
    Stopped(world, pos);
    shear.Dirtied = 0;

    shear.AdvanceStroke(0.25f);
    Assert.Equal(1, shear.Dirtied);
    shear.ToTreeAttributes(new TreeAttribute());
    shear.AdvanceStroke(0.25f);
    Assert.Equal(1, shear.Dirtied);
  }

  private sealed class StopShear : BlockEntityShear {
    internal StopShear() => Jobs = Registry();

    internal int Dirtied;

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      Dirtied++;
      base.MarkDirty(redrawOnClient, skipPlayer);
    }
  }

  private static double AngleAt(TestWorld world, BlockPos pos) =>
    MpRun.Read(world.Networks, NodeKey.Centre(pos)).AngleRad;

  // Fails when the drawn close does not clank, clanks again on the way down, or the next piece makes none (mutant:
  // _clanked never cleared). The server has cut the piece before the client draws the close.
  [Fact]
  public void Every_cut_clanks_once_as_the_drawn_blade_closes() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f);
    IWorldAccessor client = ClientWorld();
    for (int cut = 1; cut <= 2; cut++) {
      Assert.True(shear.TryCrop(Stock(world)).Accepted);
      while (shear.Remaining > BlockEntityShear.StrokeAngleRad / 2f + 0.5f)
        Roll(shear, 0.25f);
      shear.DrawTrain(client, AngleAt(world, pos), 1f);
      Assert.Equal(cut - 1, Sounds(client).Length);
      while (shear.IsCutting)
        Roll(shear, 0.25f);
      Assert.Equal(cut - 1, Sounds(client).Length);

      while (shear.IsStroking) {
        Roll(shear, 0.25f);
        shear.DrawTrain(client, AngleAt(world, pos), 1f);
        Assert.Equal(cut, Sounds(client).Length);
      }
    }
    Assert.Contains(ExSounds.HeavyMetalHit.ToString(), Sounds(client)[0]);
  }

  // Fails when a pull on an empty jaw sounds a cut (mutant: _loaded not asked).
  [Fact]
  public void An_empty_turn_makes_no_clank() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f);
    IWorldAccessor client = ClientWorld();
    shear.PullLever();
    while (shear.IsStroking) {
      Roll(shear, 0.25f);
      shear.DrawTrain(client, AngleAt(world, pos), 1f);
    }

    Assert.Empty(Sounds(client));
  }

  // Fails when a client that comes to the shear after the cut hears it (mutant: _drawn not asked).
  [Fact]
  public void A_shear_first_drawn_after_its_cut_is_silent() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    while (shear.IsCutting)
      Roll(shear, 0.25f);
    IWorldAccessor client = ClientWorld();

    shear.DrawTrain(client, AngleAt(world, pos), 1f);
    Roll(shear, 0.25f);
    shear.DrawTrain(client, AngleAt(world, pos), 1f);

    Assert.Empty(Sounds(client));
  }

  // Fails when a lever sinking back through its close on a run turned about sounds a cut that is not made (mutant:
  // _clanked set to `closed` alone), or the cut is made again.
  [Fact]
  public void A_lever_going_back_the_way_it_came_makes_no_second_clank() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f);
    IWorldAccessor client = ClientWorld();
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    while (shear.Eccentric < ShearCrank.CloseRad + 0.5f) {
      Roll(shear, 0.25f);
      shear.DrawTrain(client, AngleAt(world, pos), 1f);
    }
    int dropped = world.Drops.Count;
    float up = shear.Eccentric;

    Turning(world, pos, speed: -1f, angle: AngleAt(world, pos));
    Roll(shear, 0.25f);
    Assert.InRange(CircularGap(up, shear.Eccentric), 0d, 0.07d);
    Assert.InRange(
      shear.Remaining,
      up * BlockEntityShear.CrankRatio - 0.51f,
      up * BlockEntityShear.CrankRatio + 0.01f
    );
    for (int tick = 0; tick < 240 && shear.IsStroking; tick++) {
      shear.DrawTrain(client, AngleAt(world, pos), -1f);
      Roll(shear, 0.25f);
    }

    Assert.False(shear.IsStroking);
    Assert.Equal(dropped, world.Drops.Count);
    Assert.Single(Sounds(client));
  }

  // Fails when a shear with no piece draws its lever moving or sounds (mutant: DrawTrain asks neither ClutchIn nor the
  // tooth), or its gears stand (mutant: a ratio of TurningRatios at 0).
  [Fact]
  public void An_empty_shear_turns_its_gears_and_rests_its_lever_in_silence() {
    (_, BlockEntityShear shear, _) = Bladed(0f);
    IWorldAccessor client = ClientWorld();

    for (int step = 0; step <= 30; step++) {
      shear.DrawTrain(client, step, 1f);
      Assert.Equal(
        new MotionClip("cycle", 0f),
        Assert.Single(shear.DrawnMotion().Clips)
      );
    }

    MotionState drawn = shear.DrawnMotion();
    Assert.Equal(
      [("Shaft", 30d), ("MiddleShaft", -15d), ("ThirdWheel", 7.5d)],
      drawn
        .Offsets.SkipLast(1)
        .Select(o =>
          (
            o.Element,
            new[] { 30d, -15d, 7.5d }.Single(turn =>
              CircularGap(turn, double.DegreesToRadians(o.Degrees.Z)) < 0.001d
            )
          )
        )
    );
    Assert.Equal(
      new MotionOffset("HandLever", Vector3.Zero, Vector3.Zero),
      drawn.Offsets[^1]
    );
    Assert.Empty(Sounds(client));
  }

  // Fails when a piece taken out from under the blades leaves the lever up or sounds a cut (mutant: ReleasePiece
  // keeps the stroke).
  [Fact]
  public void A_piece_taken_out_lets_the_lever_down_in_silence() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    IWorldAccessor client = ClientWorld();
    Advance(shear, (ShearCrank.CloseRad - 0.2f) * BlockEntityShear.CrankRatio);
    shear.DrawTrain(client, AngleAt(world, pos), 1f);
    Assert.True(Drawn(shear) > 2f);

    Assert.NotNull(shear.ReleasePiece());
    shear.DrawTrain(client, AngleAt(world, pos) + 2d, 1f);

    Assert.Equal(0f, Drawn(shear));
    Assert.Equal(-1, shear.Tooth);
    Assert.Empty(Sounds(client));
    Assert.Empty(world.Drops);
  }

  // Rolls the stroke until its cut is made and returns the eccentric's phase then, with no product before the last tick.
  private static float LandsAt(
    BlockEntityShear shear,
    TestWorld world,
    float dt
  ) {
    for (int i = 0; i < 800 && shear.IsCutting; i++) {
      Assert.Empty(world.Drops);
      Roll(shear, dt);
    }
    Assert.False(shear.IsCutting);
    Assert.NotEmpty(world.Drops);
    return shear.Eccentric;
  }

  // Fails when a run turning backward cuts elsewhere than where the drawn blade is lowest (mutant: TurnsForward always
  // true).
  [Fact]
  public void A_run_turning_back_cuts_where_the_drawn_blade_bottoms() {
    (TestWorld world, BlockEntityShear shear, _) = Bladed(0.5f, speed: -2f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Assert.Equal(FromTooth(0.5f), shear.Remaining, 3);
    Assert.InRange(
      LandsAt(shear, world, 0.25f),
      ShearCrank.CloseRad - 0.126f,
      ShearCrank.CloseRad + 0.001f
    );
  }

  // Fails when DrawSign is left out of TurnsForward: a forward run then draws the wheel falling and the piece is caught
  // on a tooth that has gone by.
  [Fact]
  public void A_shear_drawn_against_its_shaft_cuts_where_the_drawn_blade_bottoms() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    ((TestShear)shear).Sign = -1;
    shear.TryFitBlades(Blades(world, 1), out _);
    float wheel = MathF.PI / 2f + 0.5f;
    Turning(world, pos, speed: 2f, angle: -wheel * BlockEntityShear.CrankRatio);

    Assert.Equal(wheel, shear.Wheel, 3);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Assert.Equal(1, shear.Tooth);
    Assert.Equal(FromTooth(0.5f), shear.Remaining, 3);
    Assert.InRange(
      LandsAt(shear, world, 0.25f),
      ShearCrank.CloseRad - 0.126f,
      ShearCrank.CloseRad + 0.001f
    );
  }

  // Fails when the radians turned in the step a run stops in are not counted, leaving the piece whole (mutant:
  // TurnedToRest false), or are read against the sense it ran in (mutant: `forward` is TurnsForward at rest).
  [Theory]
  [InlineData(1f)]
  [InlineData(-1f)]
  public void A_run_that_stops_past_the_end_of_the_cut_has_cut_the_piece(
    float speed
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0f, speed);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    RollWhile(
      shear,
      () => shear.Remaining > BlockEntityShear.StrokeAngleRad / 2f + 0.1f,
      0.05f
    );
    float left = shear.Remaining;

    Turning(
      world,
      pos,
      speed: 0f,
      torque: 0f,
      angle: AngleAt(world, pos) + speed * 0.3d
    );
    shear.AdvanceStroke(0.25f);

    Assert.False(shear.IsCutting);
    Assert.NotEmpty(world.Drops);
    Assert.Equal(left - 0.3f, shear.Remaining, 3);

    shear.AdvanceStroke(0.25f);
    Assert.Equal(left - 0.3f, shear.Remaining, 3);
  }

  // Fails when the stroke counts a run's turn back as progress toward the cut it was heading for (mutant: `reversed`
  // always false).
  [Fact]
  public void A_run_reversed_short_of_the_cut_catches_a_tooth_again_and_cuts_a_half_turn_on() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(
      0.5f,
      speed: 2f
    );
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    for (int tick = 0; tick < 240 && shear.Eccentric < 0.4f; tick++)
      Roll(shear, 0.05f);
    Assert.True(shear.IsCutting);

    Turning(world, pos, speed: -2f, angle: AngleAt(world, pos));
    Roll(shear, 0.05f);

    Assert.InRange(shear.Remaining, FromTooth(0f), FromTooth(MathF.PI / 2f));
    Assert.Equal(0f, shear.Eccentric, 3);
    Assert.InRange(
      LandsAt(shear, world, 0.05f),
      ShearCrank.CloseRad - 0.026f,
      ShearCrank.CloseRad + 0.001f
    );
  }

  // Fails when a run turned about inside the cut ends it there and then, or loses or doubles the piece (mutant:
  // StrokeLeft catches a tooth again on a reversed run only short of the cut).
  [Theory]
  [InlineData(2f)]
  [InlineData(-2f)]
  public void A_run_reversed_inside_the_cut_cuts_the_piece_once(float speed) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(
      0.5f,
      speed: speed
    );
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    float end = BlockEntityShear.StrokeAngleRad / 2f;
    float arc = StrokeCut.Arc(
      1f,
      BlockEntityShear.BladeTravelVx,
      BlockEntityShear.CrankRatio
    );
    RollWhile(shear, () => shear.Remaining > end + arc / 2f, 0.05f);
    Assert.True(shear.IsCutting);

    Turning(world, pos, speed: -speed, angle: AngleAt(world, pos));
    Roll(shear, 0.05f);

    Assert.True(shear.IsCutting);
    Assert.Empty(world.Drops);
    Assert.InRange(shear.Remaining, FromTooth(0f), FromTooth(MathF.PI / 2f));
    RollWhile(shear, () => shear.IsStroking, 0.25f);
    Assert.Null(shear.HeldPiece);
    Assert.Equal(2, Dropped(world, ProductCode));
    Assert.Equal(0, Dropped(world, StockCode));
  }
}
