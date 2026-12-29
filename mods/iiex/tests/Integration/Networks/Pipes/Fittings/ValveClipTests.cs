using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The relief valve's two clips on a client twin: the gate clip's frame follows the gate's
/// share of the rating, and the lift clip follows whether the valve is passing overflow.</summary>
public class ValveClipTests {
  private const float Dt = 1f / 60f;

  private static TestWorld NewWorld() {
    PipeTestWorld.SeedTiers();
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    // Lockable is a block behaviour, which RegisterClasses does not take.
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    return world;
  }

  private static BlockEntityPressureValve Stand(
    TestWorld world,
    string tier,
    BlockPos pos,
    string orientation = "ns"
  ) {
    ExBlockDef def = BlockPressureValve.Definitions("iiex").Single();
    var variant = DefinitionCodes
      .Expand(def)
      .Single(c =>
        c.Code.EndsWith(
          $"-{tier}-pressurevalve-{orientation}-{PipeTurns.PressureValve(orientation)[0]}"
        )
      );
    Block block = world.DefineBlock(def, variant);
    world.Accessor.SetBlock(block.Id, pos);
    var valve = (BlockEntityPressureValve)world.GetBlockEntity(pos)!;
    ReflectionHelpers.SetProperty(
      valve,
      nameof(valve.NetworkSystem),
      world.Networks
    );
    return valve;
  }

  // A cast valve on the end of a two-pipe run, with the run's net returned for filling and draining.
  private static BlockEntityPressureValve StandOnRun(
    TestWorld world,
    out PipeNetwork net
  ) {
    var pipe = PipeTestWorld.MakePipe(orientation: "ns");
    world.Place(new BlockPos(0, 0, -1), pipe);
    world.Place(new BlockPos(0, 0, 0), pipe);
    var rock = TestBlocks.Configure(new Block(), "game:rock", 99);
    world.Place(new BlockPos(0, 0, -2), rock);
    BlockEntityPressureValve valve = Stand(
      world,
      "cast",
      new BlockPos(0, 0, 1)
    );
    world.AddNode(new BlockPos(0, 0, -1), "pipe");
    world.AddNode(new BlockPos(0, 0, 0), "pipe");
    net = (PipeNetwork)world.NetworkAt(new BlockPos(0, 0, 0))!;
    return valve;
  }

  private static void DrainTo(TestWorld world, PipeNetwork net, float volume) {
    for (int i = 0; i < 512 && net.State!.Volume > volume; i++)
      net.TryConsumeGas(net.State.Volume - volume, world.Accessor);
  }

  private static BEBehaviorClipActions Clips(ClientTwin twin) =>
    twin.Twin.GetBehavior<BEBehaviorClipActions>()!;

  private static float Frame(ClientTwin twin, string clip) =>
    Clips(twin).Drawn.FirstOrDefault(c => c.Clip == clip).Frame;

  // Fails when the gate clip's target is the gate itself, not its share of the span from the floor to the rating.
  [Fact]
  public void The_gate_frame_is_its_share_of_the_rating() {
    using var world = NewWorld();
    BlockEntityPressureValve valve = Stand(
      world,
      "cast",
      new BlockPos(0, 64, 0)
    );
    ClientTwin twin = ClientTwin.Stand(world, valve)[0];
    twin.Frames(Dt, 1);

    Assert.True(valve.AdjustGatePressure(increase: true));
    twin.Sync();
    twin.Frames(Dt, 240);

    float share =
      (valve.GatePressure - BlockEntityPressureValve.MinGatePressure)
      / (valve.MaxGatePressure - BlockEntityPressureValve.MinGatePressure);
    Assert.InRange(share, 0.01f, 0.99f);
    Assert.Equal(share * 29f, Frame(twin, "gate"), 0.05f);
  }

  // Fails when `venting` is not written to the tree, so the twin never lifts.
  [Fact]
  public void Lift_rises_while_the_valve_vents_and_settles_after() {
    using var world = NewWorld();
    BlockEntityPressureValve valve = StandOnRun(world, out PipeNetwork net);
    ClientTwin twin = ClientTwin.Stand(world, valve)[0];
    twin.Frames(Dt, 1);
    Assert.Equal(0f, Frame(twin, "lift"));

    PipeTestWorld.Saturate(
      net,
      150f,
      "Steam",
      world.Accessor,
      maxOutputPressure: 10f
    );
    ReflectionHelpers.Invoke(valve, "OnTick", 1f);
    Assert.True(twin.Sync());
    twin.Frames(Dt, 60);
    Assert.Equal(9f, Frame(twin, "lift"), 0.05f);

    DrainTo(world, net, 0f);
    ReflectionHelpers.Invoke(valve, "OnTick", 1f);
    Assert.True(twin.Sync());
    twin.Frames(Dt, 60);
    Assert.Equal(0f, Frame(twin, "lift"));
  }

  // Fails when `venting` alone does not mark the valve dirty: a trickle under 0.01 L moves the volume
  // clause too little to sync, so the twin lifts only when the venting change is written.
  [Fact]
  public void A_trickle_under_a_centilitre_lifts_the_valve_and_seats_it() {
    using var world = NewWorld();
    BlockEntityPressureValve valve = StandOnRun(world, out PipeNetwork net);
    ClientTwin twin = ClientTwin.Stand(world, valve)[0];
    twin.Frames(Dt, 1);

    PipeTestWorld.Saturate(
      net,
      150f,
      "Steam",
      world.Accessor,
      maxOutputPressure: 10f
    );
    DrainTo(world, net, net.State!.MaxVolume + 0.005f);
    float before = net.State.Volume;
    ReflectionHelpers.Invoke(valve, "OnTick", 1f);
    Assert.InRange(before - net.State.Volume, 0.004f, 0.01f);
    Assert.True(twin.Sync());
    twin.Frames(Dt, 60);
    Assert.Equal(9f, Frame(twin, "lift"), 0.05f);

    DrainTo(world, net, 0f);
    ReflectionHelpers.Invoke(valve, "OnTick", 1f);
    Assert.True(twin.Sync());
    twin.Frames(Dt, 60);
    Assert.Equal(0f, Frame(twin, "lift"));
  }

  // Fails when a riser variant takes the horizontal shape turned onto its end: the lever's long side then runs up.
  [Theory]
  [InlineData("cast", "ud")]
  [InlineData("cast", "du")]
  public void The_riser_relief_valves_lever_runs_level(
    string tier,
    string orientation
  ) {
    using var world = NewWorld();
    BlockEntityPressureValve valve = Stand(
      world,
      tier,
      new BlockPos(0, 64, 0),
      orientation
    );
    ClientTwin twin = ClientTwin.Stand(world, valve)[0];
    twin.Frames(Dt, 1);
    Assert.NotNull(Clips(twin).Motion);

    Shape shape = ExMeshCache.LoadShape(
      world.ClientApi,
      ExMeshCache.ShapePathOf(valve.Block)
    )!;
    ShapeElement arm = shape.GetElementByName("LeverArm")!;
    double[] run = Turned(
      valve.Block.Shape,
      [
        arm.To[0] - arm.From[0],
        arm.To[1] - arm.From[1],
        arm.To[2] - arm.From[2],
      ]
    );
    Assert.True(
      Math.Max(Math.Abs(run[0]), Math.Abs(run[2])) > 2 * Math.Abs(run[1]),
      $"the lever arm runs {run[0]:F2}, {run[1]:F2}, {run[2]:F2}"
    );
  }

  // The vector after the shape's rotateX, then rotateY, then rotateZ, in degrees.
  private static double[] Turned(CompositeShape shape, double[] v) {
    double a = shape.rotateX * Math.PI / 180;
    double[] x =
    [
      v[0],
      v[1] * Math.Cos(a) - v[2] * Math.Sin(a),
      v[1] * Math.Sin(a) + v[2] * Math.Cos(a),
    ];
    double b = shape.rotateY * Math.PI / 180;
    double[] y =
    [
      x[0] * Math.Cos(b) + x[2] * Math.Sin(b),
      x[1],
      -x[0] * Math.Sin(b) + x[2] * Math.Cos(b),
    ];
    double c = shape.rotateZ * Math.PI / 180;
    return
    [
      y[0] * Math.Cos(c) - y[1] * Math.Sin(c),
      y[0] * Math.Sin(c) + y[1] * Math.Cos(c),
      y[2],
    ];
  }
}
