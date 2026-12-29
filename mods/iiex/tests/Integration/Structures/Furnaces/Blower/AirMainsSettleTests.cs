using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins how the furnaces on one air main settle it together by pressure, and the main's own loss.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class AirMainsSettleTests {
  private const float Coke = 26.9f;
  private const float Charcoal = 10.3f;
  private const long TickMs = 1000;

  private static readonly BlockPos FurnaceA = new(1, 1, 1);
  private static readonly BlockPos FurnaceB = new(9, 1, 1);
  private static readonly BlockPos Blower = new(0, -64, 0);

  private static PipeNetwork Main() => new(null!);

  /// <summary>Ticks each furnace in order for <paramref name="rounds"/> rounds a second apart, the first round settling
  /// as the first furnace to tick, and returns the last round's shares.</summary>
  private static BlastMainDraw.RunShare[] Rounds(
    PipeNetwork net,
    (BlockPos Pos, float K)[] furnaces,
    float offeredLps,
    float ceilingKPa,
    float mainK = 0f,
    int rounds = 2
  ) {
    var last = new BlastMainDraw.RunShare[furnaces.Length];
    for (int round = 0; round < rounds; round++)
      for (int i = 0; i < furnaces.Length; i++)
        last[i] = BlastMainDraw.Settle(
          net,
          furnaces[i].Pos,
          furnaces[i].K,
          round * TickMs,
          2f,
          offeredLps,
          ceilingKPa,
          mainK
        );
    return last;
  }

  /// <summary>Two coke furnaces of one resistance on one run read half the air each once both have ticked, at the gauge
  /// <c>K / 4</c> of their pair. Fails with each furnace taking its own need from the offer in tick order (500 L/s each).</summary>
  [Fact]
  public void Two_equal_furnaces_on_one_run_read_half_the_air_each() {
    var shares = Rounds(
      Main(),
      [(FurnaceA, Coke), (FurnaceB, Coke)],
      offeredLps: 500f,
      ceilingKPa: 20f
    );

    Assert.Equal(250f, shares[0].Lps, 0.5f);
    Assert.Equal(250f, shares[1].Lps, 0.5f);
    Assert.Equal(Coke / 4f * 0.25f, shares[0].GaugeKPa, 0.01f);
  }

  /// <summary>A coke furnace (26.9) and a charcoal furnace (10.3) on one run split the air 0.38 to 0.62, the shares in
  /// proportion to <c>K^(-1/2)</c>, and read one gauge. Fails with the shares in proportion to <c>1 / K</c> (0.28 to 0.72).</summary>
  [Fact]
  public void Coke_and_charcoal_split_the_air_by_inverse_root_of_resistance() {
    var shares = Rounds(
      Main(),
      [(FurnaceA, Coke), (FurnaceB, Charcoal)],
      offeredLps: 400f,
      ceilingKPa: 20f
    );

    Assert.Equal(0.382f, shares[0].Lps / 400f, 0.002f);
    Assert.Equal(0.618f, shares[1].Lps / 400f, 0.002f);
    Assert.Equal(
      BlastOperatingPoint.PressureKPa(Coke, shares[0].Lps / 1000f),
      BlastOperatingPoint.PressureKPa(Charcoal, shares[1].Lps / 1000f),
      0.01f
    );
  }

  /// <summary>A riveted main of 20 straight nodes reads 0.98 kPa +- 0.02 at 1.4 m3/s, 25.0 Pa a metre per (m3/s)^2. Fails
  /// with the riveted coefficient at 0.</summary>
  [Fact]
  public void Twenty_metres_of_riveted_main_lose_0_98_kPa_at_1_4_cubic_metres() {
    float mainK = BlastMain.Resistance(
      StraightRun(20),
      [new(0, 0, 0)],
      [new(19, 0, 0)],
      _ => "riveted",
      Joined
    );

    Assert.Equal(0.98f, BlastOperatingPoint.MainLossKPa(mainK, 1.4f), 0.02f);
  }

  /// <summary>Every node on the air's path is a metre at its own tier's coefficient and a turn adds ten metres of
  /// riveted straight, 250 Pa a metre per (m3/s)^2, whatever its own tier: an L of five riveted nodes with its elbow reads
  /// 0.375, and a tee of four cast nodes the air leaves by its side, three nodes on the path, 0.34. Fails with a turn
  /// costing ten metres at its own tier in place of its metre (0.35, 0.36).</summary>
  [Fact]
  public void A_turn_adds_ten_metres_of_riveted_to_its_own_metre() {
    var elbow = new List<BlockPos>
    {
      new(0, 0, 0),
      new(1, 0, 0),
      new(2, 0, 0),
      new(2, 0, 1),
      new(2, 0, 2),
    };

    Assert.Equal(
      0.375f,
      BlastMain.Resistance(
        elbow,
        [new(0, 0, 0)],
        [new(2, 0, 2)],
        _ => "riveted",
        Joined
      ),
      0.0001f
    );
    Assert.Equal(
      0.34f,
      BlastMain.Resistance(
        Tee(),
        [new(0, 0, 0)],
        [new(1, 0, 1)],
        _ => "cast",
        Joined
      ),
      0.0001f
    );
  }

  /// <summary>Air through a tee straight to the furnace, past a dead branch, crosses three cast metres and no turn:
  /// 0.09. Fails with every node of the run counted (0.12), or with the tee's head charged by its joints whichever way
  /// the air goes (0.34).</summary>
  [Fact]
  public void A_tee_passed_straight_past_a_dead_branch_costs_its_path_metres() {
    float k = BlastMain.Resistance(
      Tee(),
      [new(0, 0, 0)],
      [new(2, 0, 0)],
      _ => "cast",
      Joined
    );

    Assert.Equal(0.09f, k, 0.0001f);
  }

  /// <summary>A tap lying beside the run with no joint to it is not on the air's path: four riveted nodes and a fifth
  /// beside the second read 0. Fails with adjacency in the node set counted as a joint (0.325: three metres and the
  /// turn into it).</summary>
  [Fact]
  public void A_tap_beside_the_run_without_a_joint_takes_no_path() {
    var nodes = StraightRun(4);
    nodes.Add(new BlockPos(1, 0, 1));

    float k = BlastMain.Resistance(
      nodes,
      [new(0, 0, 0)],
      [new(1, 0, 1)],
      _ => "riveted",
      (pos, face) => pos.Z == 0 && face.Axis == EnumAxis.X
    );

    Assert.Equal(0f, k, 0.0001f);
  }

  /// <summary>A riveted run of five with an open valve in line, blown at one end and drawn at the other, reads its five
  /// metres, 0.125: the air passes the valve straight. Fails with a valve in line charged a velocity head (0.375).</summary>
  [Fact]
  public void A_valve_passed_straight_costs_its_own_metre() {
    var (world, net) = Run(5, valveAt: 2);
    BlastMain.RecordOffer(net, Blower, new BlockPos(0, 0, 0), 100f, 1f, 1000);
    BlastMainDraw.Register(net, FurnaceA, Coke, 1000, [new BlockPos(0, 0, 4)]);

    float k = BlastMainDraw.MainResistance(net, world.Accessor, 1000);

    Assert.Equal(0.125f, k, 0.0001f);
  }

  /// <summary>A riveted run of four between two machines' filler cells, the blower's port cell blown into at one end and
  /// the furnace's tuyere cell drawn at the other, each joined by the pipe membership its filler hosts, reads the four
  /// riveted metres and the two cells at the untiered 30 Pa, 0.16. Fails with the joints read off the blocks alone: a
  /// filler block shows no connector of its own, and the main reads 0.</summary>
  [Fact]
  public void A_run_between_hosted_port_cells_reads_its_path() {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var pipe = PipeTestWorld.MakePipe("iron");
    var filler = new BlockStructureFiller {
      Code = new AssetLocation("exlib", "structurefiller"),
    };
    for (int z = 0; z <= 5; z++) {
      var pos = new BlockPos(0, 0, z);
      if (z is 0 or 5) {
        var port = new BlockEntityStructureFiller {
          Pos = pos.Copy(),
          Block = filler,
        };
        port.Behaviors.Add(
          new HostedPipePort(port) {
            Connectors = [z == 0 ? BlockFacing.SOUTH : BlockFacing.NORTH],
          }
        );
        world.Place(pos, filler, port);
        world.Attach(port);
        continue;
      }
      var be = new BlockEntityPipe { Pos = pos.Copy(), Block = pipe };
      world.Place(pos, pipe, be);
      world.Attach(be);
    }
    for (int z = 0; z <= 5; z++)
      world.AddNode(new BlockPos(0, 0, z), "pipe");
    var net = (PipeNetwork)world.NetworkAt(new BlockPos(0, 0, 0))!;
    BlastMain.RecordOffer(net, Blower, new BlockPos(0, 0, 0), 100f, 1f, 1000);
    BlastMainDraw.Register(net, FurnaceA, Coke, 1000, [new BlockPos(0, 0, 5)]);

    float k = BlastMainDraw.MainResistance(net, world.Accessor, 1000);

    Assert.Equal(0.16f, k, 0.0001f);
  }

  private sealed class HostedPipePort(BlockEntity be)
    : BEBehaviorNetworkMember(be) {
    public override string NetworkType => "pipe";
  }

  /// <summary>Two furnaces on a riveted run of six, one drawing at its third node and one at its end, read the whole
  /// run, 0.15; once the far one withdraws, the air goes only to the near one, 0.075. Fails with the reading kept while
  /// the run's node count stands (0.15).</summary>
  [Fact]
  public void A_withdrawn_furnace_s_branch_drops_out_of_the_loss() {
    var (world, net) = Run(6);
    BlastMain.RecordOffer(net, Blower, new BlockPos(0, 0, 0), 100f, 1f, 1000);
    BlastMainDraw.Register(net, FurnaceA, Coke, 1000, [new BlockPos(0, 0, 2)]);
    BlastMainDraw.Register(net, FurnaceB, Coke, 1000, [new BlockPos(0, 0, 5)]);
    float both = BlastMainDraw.MainResistance(net, world.Accessor, 1000);

    BlastMainDraw.Withdraw(net, FurnaceB);
    float near = BlastMainDraw.MainResistance(net, world.Accessor, 1000);

    Assert.Equal(0.15f, both, 0.0001f);
    Assert.Equal(0.075f, near, 0.0001f);
  }

  /// <summary>One furnace on a riveted main of 20 m (0.5 kPa per (m3/s)^2) reads the main's loss on top of its own gauge:
  /// (26.9 + 0.5) kPa per (m3/s)^2 at 500 L/s is 6.85 kPa, and the run's pool is written there. Fails with the loss left
  /// out of the settle (6.725).</summary>
  [Fact]
  public void The_run_gauge_adds_the_mains_loss_to_the_furnace_s() {
    var share = Rounds(
      Main(),
      [(FurnaceA, Coke)],
      offeredLps: 500f,
      ceilingKPa: 20f,
      mainK: 0.5f
    )[0];

    Assert.Equal(500f, share.Lps, 0.5f);
    Assert.Equal(6.85f, share.GaugeKPa, 0.001f);
  }

  /// <summary>A run offered 900 L/s past its 5.2 kPa ceiling with 100 m of riveted main (2.5 kPa per (m3/s)^2) clamps to
  /// the capacity over the furnace's and the main's resistance together, 420.6 L/s at a gauge of 5.2. Fails with the
  /// capacity taken on the furnace's resistance alone (439.7 L/s).</summary>
  [Fact]
  public void A_run_past_the_ceiling_clamps_with_the_mains_loss_inside() {
    var share = Rounds(
      Main(),
      [(FurnaceA, Coke)],
      offeredLps: 900f,
      ceilingKPa: 5.2f,
      mainK: 2.5f
    )[0];

    Assert.Equal(420.6f, share.Lps, 0.5f);
    Assert.Equal(5.2f, share.GaugeKPa, 0.01f);
  }

  /// <summary>A run offered 900 L/s past its 5.2 kPa ceiling clamps to the capacity there, 439.7 L/s on a coke furnace
  /// at a gauge of 5.2. Fails with the clamp dropped (900 L/s).</summary>
  [Fact]
  public void A_run_past_the_ceiling_clamps() {
    var share = Rounds(
      Main(),
      [(FurnaceA, Coke)],
      offeredLps: 900f,
      ceilingKPa: 5.2f
    )[0];

    Assert.Equal(439.7f, share.Lps, 0.5f);
    Assert.Equal(5.2f, share.GaugeKPa, 0.01f);
  }

  /// <summary>A furnace not registered for two ticks drops out of the run, so the other takes the whole offer. Fails with
  /// the stale entry kept (it takes half).</summary>
  [Fact]
  public void A_furnace_not_refreshed_for_two_ticks_drops_out() {
    var net = Main();
    BlastMainDraw.Settle(net, FurnaceB, Coke, 0, 2f, 400f, 20f, 0f);

    var share = BlastMainDraw.Settle(
      net,
      FurnaceA,
      Coke,
      3000,
      2f,
      400f,
      20f,
      0f
    );

    Assert.Equal(400f, share.Lps, 0.5f);
    Assert.Equal(1, BlastMain.ConsumerCount(net));
  }

  /// <summary>A furnace that last registered 1.5 s ago, as one ticking once a production tick does, still counts when a
  /// consumer ticking every half second draws. Fails with the entry's age limit twice the drawing tick (1 s): the furnace
  /// drops out.</summary>
  [Fact]
  public void A_slow_consumer_one_and_a_half_seconds_old_still_counts() {
    var net = Main();
    BlastMainDraw.Register(net, FurnaceB, Coke, 0);

    BlastMainDraw.Draw(
      net,
      FurnaceA,
      [],
      Coke,
      0f,
      0f,
      20f,
      0.5f,
      1500,
      Substitute.For<IBlockAccessor>()
    );

    Assert.Equal(2, BlastMain.ConsumerCount(net));
  }

  /// <summary>Fifty litres reached over half a second of a one second tick are 100 L/s and a hundred litres taken.
  /// Fails with the offer divided by the tick instead of the span it covers (50 litres taken).</summary>
  [Fact]
  public void An_offer_is_a_rate_over_the_span_it_was_reached_in() {
    var net = Main();

    float taken = BlastMainDraw.Draw(
      net,
      FurnaceA,
      [],
      Coke,
      50f,
      0.5f,
      20f,
      1f,
      1000,
      Substitute.For<IBlockAccessor>()
    );

    Assert.Equal(100f, taken, 1f);
  }

  /// <summary>A complete furnace never blown in, on a fed main, stays Idle over three ticks yet keeps its line registered
  /// on the main and burns none of the air. Fails with an Idle furnace withdrawing from its main (no consumer registered).</summary>
  [Fact]
  public void An_unlit_standing_furnace_passes_its_blast() {
    var scene = ColdBlastFurnaceScenes
      .CompleteUnlit()
      .JoinTuyereMains()
      .PressuriseBlast(pressure: 14f, blowerLps: 30f);

    scene.RunLive(3);

    Assert.Equal(FurnaceState.Idle, scene.State);
    Assert.Equal(1, BlastMain.ConsumerCount(scene.Main));
    Assert.Equal(0f, scene.Core.BlastFlowLps);
  }

  /// <summary>An unlit standing furnace on a fed main reads blast passing, and none once the blowers deliver nothing.
  /// Fails with the flag set only while the furnace is lit, or never cleared when the air stops.</summary>
  [Fact]
  public void An_unlit_standing_furnace_reads_blast_passing_until_the_air_stops() {
    var scene = ColdBlastFurnaceScenes
      .CompleteUnlit()
      .JoinTuyereMains()
      .PressuriseBlast(pressure: 14f, blowerLps: 30f);

    scene.RunLive(3);
    Assert.Equal(FurnaceState.Idle, scene.State);
    Assert.True(scene.Core.BlastPassing);

    scene.PressuriseBlast(pressure: 14f, blowerLps: 0f).RunLive(3);
    Assert.False(scene.Core.BlastPassing);
  }

  /// <summary>A lit furnace on a main with another furnace registered at its own resistance reads half the 30 L/s the
  /// blowers offer, not the whole. Fails with the furnace settling the main alone.</summary>
  [Fact]
  public void A_lit_furnace_shares_the_main_with_another_furnace() {
    float alone = LitFlow(shared: false);
    float shared = LitFlow(shared: true);

    Assert.Equal(30f, alone, 0.6f);
    Assert.Equal(15f, shared, 0.6f);
  }

  /// <summary>A main read while its nodes' chunk is unloaded reads every node as cast and is not kept: once the chunk
  /// loads, the riveted node the air is blown into and drawn at reads its own coefficient. Fails with the unloaded reading kept by node count.</summary>
  [Fact]
  public void A_main_read_in_an_unloaded_chunk_is_read_again_once_it_loads() {
    var scene = ColdBlastFurnaceScenes.Complete(charge: 0).JoinTuyereMains();
    BlockPos riveted = scene.Main.Nodes.First();
    scene.World.Place(riveted, PipeTestWorld.MakePipe("iron", 900), null);
    BlastMain.RecordOffer(scene.Main, Blower, riveted, 100f, 1f, scene.NowMs);
    BlastMainDraw.Register(scene.Main, FurnaceA, Coke, scene.NowMs, [riveted]);
    scene.World.UnloadChunkAt(riveted);
    float unloaded = BlastMainDraw.MainResistance(
      scene.Main,
      scene.World.Accessor,
      scene.NowMs
    );

    scene.World.LoadChunkAt(riveted);
    float loaded = BlastMainDraw.MainResistance(
      scene.Main,
      scene.World.Accessor,
      scene.NowMs
    );

    Assert.True(loaded < unloaded, $"{loaded} against {unloaded}");
  }

  /// <summary>A lit furnace whose tuyere cells hold no pipe entity, a part's filler cells, still reads the blast at the
  /// network standing there and takes its 30 L/s. Fails with only the pipe entity read (the furnace takes no air).</summary>
  [Fact]
  public void HostedTuyere_ReadsNetwork() {
    var scene = HostedScene();
    float flow = 0f;

    scene.RunLive(20, s => flow = s.Core.BlastFlowLps);

    Assert.Equal(30f, flow, 0.6f);
  }

  /// <summary>A lit furnace whose tuyere cells hold a network member and no block entity keeps the cells it scanned. Fails
  /// with the rescan on every cell without a block entity (the list is read again each tick).</summary>
  [Fact]
  public void MemberCell_NoRescan() {
    var scene = HostedScene();
    var cells = new List<BlockPos>(
      (IReadOnlyList<BlockPos>)
        ReflectionHelpers.GetField(scene.Core, "_tuyeres")!
    );
    ReflectionHelpers.SetField(scene.Core, "_tuyeres", cells);

    scene.RunLive(5);

    Assert.Same(cells, ReflectionHelpers.GetField(scene.Core, "_tuyeres"));
  }

  private static ColdBlastFurnaceRig HostedScene() {
    var scene = ColdBlastFurnaceScenes
      .Complete(charge: 0)
      .JoinTuyereMains()
      .PressuriseBlast(pressure: 14f, blowerLps: 30f);
    Assert.True(scene.RunUntil(s => s.State != FurnaceState.Idle, 30) > 0);
    object store = ReflectionHelpers.GetField(scene.World, "_blockEntities")!;
    var remove = store.GetType().GetMethod("Remove", [typeof(BlockPos)])!;
    foreach (
      BlockPos pos in (IReadOnlyList<BlockPos>)
        ReflectionHelpers.GetField(scene.Core, "_tuyeres")!
    )
      remove.Invoke(store, [pos]);
    return scene;
  }

  private static bool Joined(BlockPos pos, BlockFacing face) => true;

  private static float LitFlow(bool shared) {
    var scene = ColdBlastFurnaceScenes
      .Complete(charge: 0)
      .JoinTuyereMains()
      .PressuriseBlast(pressure: 14f, blowerLps: 30f);
    Assert.True(scene.RunUntil(s => s.State != FurnaceState.Idle, 30) > 0);
    float k = (float)
      ReflectionHelpers.Invoke(
        scene.Core,
        "BlastDemandK",
        ReflectionHelpers.Invoke(scene.Core, "CollectCharge")!
      )!;
    float flow = 0f;
    scene.RunLive(
      20,
      s => {
        if (shared)
          BlastMainDraw.Register(s.Main, FurnaceB, k, s.NowMs);
        flow = s.Core.BlastFlowLps;
      }
    );
    return flow;
  }

  // Four nodes: three along x and a branch off the middle one along z.
  private static List<BlockPos> Tee() =>
    [new(0, 0, 0), new(1, 0, 0), new(2, 0, 0), new(1, 0, 1)];

  // A riveted run of length cells along +z as one network, with a valve entity at valveAt when given.
  private static (TestWorld World, PipeNetwork Net) Run(
    int length,
    int? valveAt = null
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var pipe = PipeTestWorld.MakePipe("iron");
    for (int z = 0; z < length; z++) {
      var pos = new BlockPos(0, 0, z);
      var be = new BlockEntityPipe { Pos = pos.Copy(), Block = pipe };
      if (z == valveAt) {
        be = new BlockEntityValve { Pos = pos.Copy(), Block = pipe };
        ReflectionHelpers.SetField(be, "_open", true);
      }
      world.Place(pos, pipe, be);
      world.Attach(be);
    }
    for (int z = 0; z < length; z++)
      world.AddNode(new BlockPos(0, 0, z), "pipe");
    return (world, (PipeNetwork)world.NetworkAt(new BlockPos(0, 0, 0))!);
  }

  private static List<BlockPos> StraightRun(int nodes) =>
    Enumerable.Range(0, nodes).Select(x => new BlockPos(x, 0, 0)).ToList();
}
