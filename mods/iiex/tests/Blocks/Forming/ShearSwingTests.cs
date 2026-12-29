using System;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's crank: where a fed piece is cut in its turn, that it turns with the run, and the clank at the
/// close.</summary>
public partial class ShearStationTests {
  private static (TestWorld World, BlockEntityShear Shear, BlockPos Pos) Bladed(
    float crank
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, angle: crank * BlockEntityShear.CrankRatio);
    return (world, shear, pos);
  }

  private static float ToClose(float crank) =>
    (ShearCrank.CloseRad - crank + MathF.Tau) * BlockEntityShear.CrankRatio;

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

  // Fails when the way to the cut and the way to the close are rounded apart, so that a stroke armed short of the cut
  // waits a whole crank turn (mutant: the way to the cut worked out in floats of its own).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_crank_outside_the_cut_reaches_it_at_the_next_close(bool forward) {
    const float arc = 0.4f;
    const float ratio = BlockEntityShear.CrankRatio;
    int inside = 0;
    for (int i = 0; i < 6283; i++) {
      float phase = i / 1000f;
      float left = forward
        ? ShearCrank.CloseRad - phase
        : phase - ShearCrank.CloseRad;
      float toClose = ShearCrank.InputToClose(phase, ratio, forward);
      float toCut = ShearCrank.InputToCut(phase, arc, ratio, forward);
      if (left > 0f && left < arc) {
        inside++;
        Assert.Equal(toClose + MathF.Tau * ratio, toCut, 3);
      } else
        Assert.Equal(toClose, toCut);
    }
    Assert.InRange(inside, 398, 401);
  }

  // Fails when a piece fed on the upswing is cut at a fixed turn after the press, not at the next close.
  [Fact]
  public void A_piece_fed_on_the_upswing_is_cut_at_the_next_close() {
    (TestWorld world, BlockEntityShear shear, _) = Bladed(
      ShearCrank.CloseRad + 0.5f
    );

    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    float expected = ToClose(ShearCrank.CloseRad + 0.5f);
    Assert.Equal(expected, shear.Remaining, 3);
    Advance(shear, expected - 0.5f);
    Assert.True(shear.IsStroking);
    Assert.Empty(world.Drops);
    for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
      Roll(shear, 0.25f);
    Assert.False(shear.IsStroking);
    Assert.NotEmpty(world.Drops);
  }

  // Fails when a piece fed inside the cut arc is cut at the first close, which the blade is already closing on.
  [Fact]
  public void A_piece_fed_inside_the_arc_waits_for_the_next() {
    float arcCrank =
      StrokeCut.Arc(
        1.0f,
        BlockEntityShear.BladeTravelVx,
        BlockEntityShear.CrankRatio
      ) / BlockEntityShear.CrankRatio;
    float crank = ShearCrank.CloseRad - arcCrank / 2f;
    (TestWorld world, BlockEntityShear shear, _) = Bladed(crank);

    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Assert.Equal(ToClose(crank), shear.Remaining, 3);
    float firstClose =
      (ShearCrank.CloseRad - crank) * BlockEntityShear.CrankRatio;
    Advance(shear, firstClose + 0.5f);
    Assert.True(shear.IsStroking);
    Assert.Empty(world.Drops);
  }

  // Fails when a stroke short of its cut goes on from where the crank stood before the run's angle jumped (mutant: the
  // re-arm dropped).
  [Fact]
  public void A_stroke_short_of_its_cut_is_armed_again_after_a_jump() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(
      ShearCrank.CloseRad - 2f
    );
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    Assert.Equal(2f * BlockEntityShear.CrankRatio, shear.Remaining, 3);

    Jump(world, -0.5 * BlockEntityShear.CrankRatio, pos);
    shear.AdvanceStroke(0.25f);

    Assert.Equal(2.5f * BlockEntityShear.CrankRatio, shear.Remaining, 3);
  }

  // Fails when a cut under way is armed again after a jump (mutant: the re-arm not held to strokes short of their cut).
  [Fact]
  public void A_stroke_in_its_cut_goes_on_by_the_turn_after_a_jump() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(
      ShearCrank.CloseRad - 2f
    );
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    IntoCut(shear, 1f);
    float left = shear.Remaining;

    Jump(world, 0.5 * BlockEntityShear.CrankRatio, pos);
    shear.AdvanceStroke(0.25f);

    Assert.Equal(left, shear.Remaining, 3);
  }

  private static readonly double[] NodeAngles = [0d, 0.7, -1.3, 3d, 7.9, -13d];

  private static double CircularGap(double a, double b) {
    double gap = (a - b) % (2 * Math.PI);
    return Math.Min(Math.Abs(gap), 2 * Math.PI - Math.Abs(gap));
  }

  // Fails when the server's crank is not the phase of the run's absolute angle, at each orientation and at negative
  // angles and angles above a turn (mutant: Crank adds the angle's change since it last read, from phase 0).
  [Fact]
  public void The_server_crank_is_the_phase_of_the_nodes_angle_on_every_orientation() {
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
          CircularGap(shear.Crank, sign * node / BlockEntityShear.CrankRatio),
          0d,
          0.001d
        );
        Assert.InRange(shear.Crank, 0f, MathF.Tau - 1e-6f);
      }
  }

  // Fails when the drawn crank depends on the angles drawn before (mutant: DrawCrank adds the turn since the last
  // angle to the drawn crank).
  [Fact]
  public void The_drawn_crank_is_the_same_by_a_walk_to_the_angle_and_by_a_reload() {
    foreach (string orientation in new[] { "ns", "we" }) {
      (_, BlockEntityShear walked, _) = Shear(orientation: orientation);
      (_, BlockEntityShear reloaded, _) = Shear(orientation: orientation);
      IWorldAccessor client = ClientWorld();
      foreach (double node in new[] { 0.2, 1.0, 5.0, 2.0, -3.0, 9.5 })
        walked.DrawCrank(client, node);

      reloaded.DrawCrank(client, 9.5);

      Assert.Equal(DrawnCrank(reloaded), DrawnCrank(walked), 3);
      Assert.InRange(
        CircularGap(
          DrawnCrank(walked),
          MPAnim.FaceSign(((BlockShear)reloaded.Block).ShaftPositiveEnd)
            * 9.5
            / BlockEntityShear.CrankRatio
        ),
        0d,
        0.001d
      );
    }
  }

  // Fails when the drawn crank turns forward on a run turning backwards.
  [Fact]
  public void A_reversed_run_draws_the_crank_reversed() {
    (_, BlockEntityShear shear, _) = Bladed(1f);
    IWorldAccessor client = ClientWorld();

    shear.DrawCrank(client, 0d);
    shear.DrawCrank(client, -0.25 * BlockEntityShear.CrankRatio);

    Assert.Equal(MathF.Tau - 0.25f, DrawnCrank(shear), 3);
    shear.DrawCrank(client, 0d);
    Assert.Equal(0f, DrawnCrank(shear), 3);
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

  private static float DrawnCrank(BlockEntityShear shear) =>
    (float)ReflectionHelpers.GetField(shear, "_drawCrank")!;

  // Fails when the close sits at another frame than the one the shipped clip draws the moving blade lowest at
  // (mutant: ShearCrank.CloseFrame 44, where the blades stand open).
  [Fact]
  public void The_blade_closes_at_the_frame_the_clip_draws_it_lowest() {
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

    AnimationKeyFrame lowest = cycle
      .KeyFrames.Where(k => k.Elements.ContainsKey("CutterMass"))
      .MinBy(k => TopBladeHeight(shape, k))!;

    Assert.Equal(ShearCrank.Frames, cycle.QuantityFrames);
    Assert.Equal(lowest.Frame, ShearCrank.CloseFrame);
    Assert.Equal(
      ShearCrank.CloseFrame,
      ShearCrank.Frame(ShearCrank.CloseRad),
      3
    );
  }

  // The height of the middle of the moving blade's lower edge with the clip held at the keyframe, in blocks.
  private static float TopBladeHeight(Shape shape, AnimationKeyFrame at) {
    float[] m = Mat4f.Create();
    ShapeElement[] level = shape.Elements;
    ShapeElement element = null!;
    foreach (string name in new[] { "CutterGroup", "CutterMass", "CutterTop" }) {
      element = level.Single(e => e.Name == name);
      var pose = new ElementPose();
      if (at.Elements.TryGetValue(name, out AnimationKeyFrameElement? key))
        pose.degZ = (float)(key.RotationZ ?? 0);
      m = Mat4f.Mul(
        Mat4f.Create(),
        m,
        element.GetLocalTransformMatrix(0, null, pose)
      );
      level = element.Children ?? [];
    }
    float middle = (float)(element.To[0] - element.From[0]) / 32f;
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

    Stopped(world, pos);
    Sync(world, shear, client);
    Assert.True(client.IsStroking);
    Assert.Equal(0f, client.SecondsLeft);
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

  // Fails when the drawn crank passing the close with a piece held does not sound the clank.
  [Fact]
  public void A_cutting_close_clanks_once() {
    (TestWorld world, BlockEntityShear shear, _) = Bladed(
      ShearCrank.CloseRad - 0.1f
    );
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    IWorldAccessor client = ClientWorld();

    double at = (ShearCrank.CloseRad - 0.1f) * BlockEntityShear.CrankRatio;
    shear.DrawCrank(client, at);
    shear.DrawCrank(client, at + 0.1);
    Assert.Empty(Sounds(client));
    shear.DrawCrank(client, at + 0.5);
    shear.DrawCrank(client, at + 1);

    string[] sounds = Sounds(client);
    Assert.Single(sounds);
    Assert.Contains(ExSounds.HeavyMetalHit.ToString(), sounds[0]);
  }

  // Fails when the clank is made on every close and not only a cutting one.
  [Fact]
  public void An_empty_swing_is_silent() {
    (_, BlockEntityShear shear, _) = Bladed(ShearCrank.CloseRad - 0.1f);
    IWorldAccessor client = ClientWorld();

    double at = (ShearCrank.CloseRad - 0.1f) * BlockEntityShear.CrankRatio;
    shear.DrawCrank(client, at);
    shear.DrawCrank(client, at + 0.5);

    Assert.False(shear.IsStroking);
    Assert.Empty(Sounds(client));
  }

  // Fails when a cut the server finished before the drawn crank reached the close stays silent.
  [Fact]
  public void A_cut_finished_by_the_server_clanks_at_the_sync() {
    (TestWorld world, BlockEntityShear shear, _) = Bladed(
      ShearCrank.CloseRad - 0.1f
    );
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    float before = shear.Remaining;
    for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
      Roll(shear, 0.25f);
    Assert.False(shear.IsStroking);
    IWorldAccessor client = ClientWorld();

    shear.Synced(client, before);
    shear.Synced(client, 0f);

    Assert.Single(Sounds(client));
  }

  // Fails when a piece taken out from under the blades after an earlier cut sounds the cut's clank at the sync (mutant:
  // TryCrop no longer clears the finished-cut mark).
  [Fact]
  public void A_piece_taken_out_does_not_clank_at_the_sync() {
    (TestWorld world, BlockEntityShear shear, _) = Bladed(
      ShearCrank.CloseRad - 0.1f
    );
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
      Roll(shear, 0.25f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    float before = shear.Remaining;
    Assert.NotNull(shear.ReleaseStuckPiece());
    IWorldAccessor client = ClientWorld();

    shear.Synced(client, before);

    Assert.Empty(Sounds(client));
  }

  // Rolls the stroke until it ends and returns the crank phase it ended at, with no cut made before the last tick.
  private static float LandsAt(
    BlockEntityShear shear,
    TestWorld world,
    float dt
  ) {
    for (int i = 0; i < 400 && shear.IsStroking; i++) {
      Assert.Empty(world.Drops);
      Roll(shear, dt);
    }
    Assert.False(shear.IsStroking);
    Assert.NotEmpty(world.Drops);
    return shear.Crank;
  }

  // Fails when a run turning backward ends the stroke at the forward distance to the close, so the cut lands with the
  // drawn blade nowhere near its bottom (mutant: TurnsForward is always true).
  [Fact]
  public void A_run_turning_back_cuts_where_the_drawn_blade_bottoms() {
    float arcCrank =
      StrokeCut.Arc(
        1.0f,
        BlockEntityShear.BladeTravelVx,
        BlockEntityShear.CrankRatio
      ) / BlockEntityShear.CrankRatio;
    float crank = ShearCrank.CloseRad + arcCrank + 1f;
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(crank);
    Turning(world, pos, speed: -2f, angle: crank * BlockEntityShear.CrankRatio);

    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Assert.Equal(
      (arcCrank + 1f) * BlockEntityShear.CrankRatio,
      shear.Remaining,
      3
    );
    Advance(shear, 0.5f);
    Assert.True(shear.IsStroking);
    float landed = LandsAt(shear, world, 0.25f);
    Assert.InRange(landed, ShearCrank.CloseRad - 0.26f, ShearCrank.CloseRad);
  }

  // Fails when DrawSign is left out of TurnsForward: a forward run then draws the crank rising and the stroke ends a
  // turn off.
  [Fact]
  public void A_shear_drawn_against_its_shaft_cuts_where_the_drawn_blade_bottoms() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    ((TestShear)shear).Sign = -1;
    shear.TryFitBlades(Blades(world, 1), out _);
    float crank = ShearCrank.CloseRad - 1f;
    Turning(world, pos, speed: 2f, angle: -crank * BlockEntityShear.CrankRatio);

    Assert.InRange(shear.Crank, crank - 0.001f, crank + 0.001f);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Assert.Equal(
      (MathF.Tau - 1f) * BlockEntityShear.CrankRatio,
      shear.Remaining,
      3
    );
    float landed = LandsAt(shear, world, 0.25f);
    Assert.InRange(landed, ShearCrank.CloseRad - 0.26f, ShearCrank.CloseRad);
  }

  // Fails when the stroke counts a run's turn back as progress toward the close it was heading for, so the cut lands
  // on the way back at the phase the reversal began (mutant: StrokeLeft tests only the forward crossing).
  [Fact]
  public void A_run_reversed_mid_stroke_cuts_when_the_drawn_blade_comes_back_to_its_bottom() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Bladed(0.5f);
    Turning(world, pos, speed: 2f, angle: 0.5f * BlockEntityShear.CrankRatio);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    for (int tick = 0; tick < 240 && shear.Crank < 0.9f; tick++)
      Roll(shear, 0.05f);
    Assert.True(shear.IsStroking);

    MpRunReading now = MpRun.Read(world.Networks, NodeKey.Centre(pos));
    Turning(world, pos, speed: -2f, angle: now.AngleRad);

    float landed = LandsAt(shear, world, 0.05f);
    Assert.InRange(landed, ShearCrank.CloseRad - 0.11f, ShearCrank.CloseRad);
  }
}
