using System;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The crank, the drive shaft and the parts they move, as a client draws them off the shaft.</summary>
public class MotionTests : LoadedTest {
  // Shaft angles of one turn of the crank.
  private const double CrankTurn = 3 * Math.Tau;

  // Rad/s that names the shaft as turning and drifts it too little to show.
  private const float Crawl = 1e-4f;

  // The keyed elements of the clip, each under the stage that shows it.
  private static readonly (int Stage, string Element)[] Moving =
  [
    (4, "S5Drive"),
    (5, "S6Crank"),
    (7, "S8Pinion"),
    (7, "S8Wheel"),
    (9, "S10Rods"),
    (9, "S10Cross"),
    (11, "S12Pistons"),
  ];

  [Theory]
  [InlineData("n", 2.0)]
  [InlineData("e", 2.0)]
  [InlineData("s", -2.0)]
  [InlineData("w", -2.0)]
  [InlineData("n", 2.0, "blowermirror")]
  [InlineData("e", 2.0, "blowermirror")]
  [InlineData("s", -2.0, "blowermirror")]
  [InlineData("w", -2.0, "blowermirror")]
  public void The_drive_shaft_turns_as_the_shaft_outside_does(
    string side,
    double angle,
    string hand = "blower"
  ) {
    var (rig, twin) = Stand(side, hand: hand);
    Turn(rig, twin, angle);

    // The outside shaft turns by its angle about the world's +x or +z; the drawn one is keyed about the shape's x,
    // which the block's rotation carries into the world.
    Vector3 axis = Vector3.Transform(
      Vector3.UnitX,
      Matrix4x4.CreateRotationY(
        twin.Twin.Block.Shape.rotateY * GameMath.DEG2RAD
      )
    );
    Same(MathF.Round(axis.X + axis.Z) * angle, Turned(twin, "S5Drive"));
  }

  // A quarter, a half and both sides of the wrap of one crank turn, which is three of the shaft.
  [Theory]
  [InlineData(0.0)]
  [InlineData(0.25)]
  [InlineData(0.5)]
  [InlineData(0.98)]
  [InlineData(1.02)]
  public void The_crank_turns_once_in_three_turns_of_the_shaft(double turns) {
    var (rig, twin) = Stand();
    Turn(rig, twin, turns * CrankTurn);

    // North: the drawn shaft turns with the outside one, the crank against it.
    Same(-turns * Math.Tau, Turned(twin, "S6Crank"));
  }

  [Fact]
  public void A_turn_of_the_shaft_leaves_the_crank_a_third_round() {
    var (rig, twin) = Stand();
    Turn(rig, twin, Math.Tau);

    Same(-Math.Tau / 3, Turned(twin, "S6Crank"));
    Same(0, Turned(twin, "S5Drive"));
  }

  [Fact]
  public void A_shaft_turned_back_takes_the_crank_back() {
    var (rig, twin) = Stand();
    Turn(rig, twin, 4);
    Same(-4.0 / 3, Turned(twin, "S6Crank"));

    Turn(rig, twin, -1);

    Same(1.0 / 3, Turned(twin, "S6Crank"));
  }

  [Fact]
  public void A_standing_blower_uploads_nothing_and_keeps_its_state() {
    var (rig, twin) = Stand();
    Turn(rig, twin, 4, speed: 0f);
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    Matrix4x4 crank = motion.PoseOf("S6Crank");
    World.ClientApi.Render.ClearReceivedCalls();
    MotionState state = motion.Motion!;

    twin.Frames(1f / 30f, 30);

    // The state is filled in place: the same object answers every frame.
    Assert.Same(state, motion.Motion);
    Assert.Equal(crank, motion.PoseOf("S6Crank"));
    Assert.DoesNotContain(
      World.ClientApi.Render.ReceivedCalls(),
      c => c.GetMethodInfo().Name.StartsWith("Upload")
    );
  }

  [Fact]
  public void The_boxes_stay_where_they_stand() {
    var (rig, twin) = Stand();
    Turn(rig, twin, 4);

    Assert.Empty(((IMotionSource)twin.Twin).Motion!.Clips);
  }

  [Fact]
  public void Each_stage_moves_only_the_parts_it_has_built() {
    var (rig, twin) = Stand(stages: 0);

    for (int stage = 0; stage <= BuildingTests.Stages.Length; stage++) {
      if (stage > 0) {
        BuildingTests.Pay(
          World,
          rig.Player,
          rig.Pos,
          BuildingTests.Stages[stage - 1]
        );
        Assert.True(twin.Sync());
        twin.Frames(1f / 30f, 2);
      }
      string[] built =
      [
        "S1Bed/*",
        .. BuildingTests
          .Stages[..stage]
          .SelectMany(s => s.Shown)
          .Select(e => e + "/*"),
      ];
      string[] moving =
      [
        .. Moving.Where(m => m.Stage <= stage).Select(m => m.Element + "/*"),
      ];

      int body = DrawnCell.Of(World, rig.Pos).Vertices;
      int all = DrawnCell.WithParts(World, rig.Pos).Vertices;

      Assert.Equal(
        (stage, Vertices(twin, built), Vertices(twin, moving)),
        (stage, all, all - body)
      );
    }
  }

  // The first angle read is a turn and a half round, so it must pass for a start and not for a beat.
  [Theory]
  [InlineData("blower")]
  [InlineData("blowermirror")]
  public void A_built_blower_puffs_once_for_each_turn_of_the_shaft(string hand) {
    var (rig, twin) = Stand(hand: hand);
    Turn(rig, twin, 3 * Math.PI);
    World.ClientApi.World.ClearReceivedCalls();

    for (int turn = 2; turn <= 4; turn++)
      Turn(rig, twin, turn * Math.Tau + Math.PI);

    Assert.Equal(3, Puffs());
  }

  // Frames run before the first packet that names the run.
  [Theory]
  [InlineData(0)]
  [InlineData(10)]
  public void A_blower_first_seen_turned_does_not_puff(int before) {
    var (rig, twin) = Stand();
    twin.Frames(1f / 30f, before);

    Turn(rig, twin, 3 * Math.PI);

    Assert.Equal(0, Puffs());
  }

  [Fact]
  public void A_blower_that_starts_again_at_another_angle_does_not_puff() {
    var (rig, twin) = Stand();
    Turn(rig, twin, Math.PI);
    Turn(rig, twin, Math.PI, speed: 0f);
    World.ClientApi.World.ClearReceivedCalls();

    Turn(rig, twin, 5 * Math.PI);

    Assert.Equal(0, Puffs());
  }

  [Fact]
  public void A_blower_short_of_its_last_stage_turns_without_a_puff() {
    var (rig, twin) = Stand(stages: BuildingTests.Stages.Length - 1);

    for (int turn = 1; turn <= 3; turn++)
      Turn(rig, twin, turn * Math.Tau + Math.PI);

    Assert.NotEqual(0, Turned(twin, "S5Drive"), 0.02);
    Assert.Equal(0, Puffs());
  }

  private int Puffs() =>
    World
      .ClientApi.World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt)
        && c.GetArguments()[0] is SoundAttributes played
        && played.Location.Equals(ExSounds.Bellows)
      );

  // The vertices of the named elements of the machine's shape.
  private int Vertices(ClientTwin twin, string[] elements) {
    if (elements.Length == 0)
      return 0;
    Block block = twin.Server.Block;
    int all = Vertices(block, elements);
    return elements.Contains("S5Drive/*")
      ? all
        - Vertices(
          block,
          [
            .. ((IUndrawnElements)block)
              .Undrawn(World.World)
              .Select(half => $"S5Drive/{half}/*"),
          ]
        )
      : all;
  }

  private int Vertices(Block block, string[] elements) {
    Shape shape = ExpandedLib.Helpers.ExMeshCache.LoadShape(
      World.ClientApi,
      ExpandedLib.Helpers.ExMeshCache.ShapePathOf(block)
    )!;
    World.ClientApi.Tesselator.TesselateShape(
      new TesselationMetaData {
        SelectiveElements = elements,
        TexSource = World.ClientApi.Tesselator.GetTextureSource(block),
        TypeForLogging = "stage",
      },
      shape,
      out MeshData mesh
    );
    return mesh.VerticesCount;
  }

  // A blower on its shaft, and its client twin.
  private (DriveTests.Rig, ClientTwin) Stand(
    string side = "n",
    int? stages = null,
    string hand = "blower"
  ) {
    World.ClientTesselates = true;
    var rig = new DriveTests.Rig(
      World,
      side,
      driven: false,
      stages: stages,
      hand: hand
    );
    // The network names each run at its tick.
    rig.Turn();
    ClientTwin twin = ClientTwin.Stand(World, World.GetBlockEntity(rig.Pos)!)[
      0
    ];
    // The client takes the run's angles, as a joined player's does.
    new IndustryModule().StartClientSide(World.ClientApi);
    DrawnCell.Of(twin);
    return (rig, twin);
  }

  // Sends the client the angle of the blower's run as the server does, and runs it on until the shaft stands there.
  // The run is named by one of its two cells, the port's or the shaft's beside it, so both are sent.
  private void Turn(
    DriveTests.Rig rig,
    ClientTwin twin,
    double angle,
    float speed = Crawl
  ) {
    BlockPos[] cells =
    [
      rig.ShaftCell,
      .. BlockFacing.HORIZONTALS.Select(f => rig.ShaftCell.AddCopy(f)),
    ];
    World
      .Channels("exlibMpTurn")
      .Server.BroadcastPacket(
        new MpRunAnglePacket {
          X = [.. cells.Select(c => c.X)],
          Y = [.. cells.Select(c => c.Y)],
          Z = [.. cells.Select(c => c.Z)],
          Slot = new int[cells.Length],
          Angle = [.. cells.Select(_ => (float)angle)],
          Speed = [.. cells.Select(_ => speed)],
        }
      );
    twin.Frames(1f / 30f, 150);
  }

  // The angle the element stands turned about the shape's x.
  private static double Turned(ClientTwin twin, string element) {
    Vector3 up = Vector3.TransformNormal(
      Vector3.UnitY,
      twin.Twin.GetBehavior<BEBehaviorMotion>()!.PoseOf(element)
    );
    return Math.Atan2(up.Z, up.Y);
  }

  private static void Same(double expected, double actual) =>
    Assert.Equal(0, Math.IEEERemainder(actual - expected, Math.Tau), 0.02);
}
