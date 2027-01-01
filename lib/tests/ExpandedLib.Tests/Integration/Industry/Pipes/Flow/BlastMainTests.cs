using System;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Covers the blowers' side of an air main: <see cref="BlastMain.Blow"/> and
/// <see cref="BlastMain.GaugeKPa"/>. The main is an east-west line of three stand-in nodes, 90 L at 1 atm, shut at
/// both ends by rock.</summary>
public class BlastMainTests {
  #region Fixtures

  private static readonly BlockPos West = new(0, 0, 0);
  private static readonly BlockPos Middle = new(1, 0, 0);
  private static readonly BlockPos East = new(2, 0, 0);
  private static readonly BlockPos Blower = new(0, 1, 0);

  private static (TestWorld, PipeNetwork) Main() {
    var w = new TestWorld();
    w.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    foreach (BlockPos pos in new[] { West, Middle, East }) {
      w.Place(pos, LineNode.Shut());
      w.AddNode(pos, "pipe");
    }
    Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 10);
    w.Place(West.WestCopy(), rock);
    w.Place(East.EastCopy(), rock);
    return (w, Assert.IsType<PipeNetwork>(w.NetworkAt(West)));
  }

  private static float Blow(
    PipeNetwork main,
    float litres,
    float seconds = 1f,
    float ceiling = 1.05f
  ) => BlastMain.Blow(main, Blower, West, litres, seconds, 20f, ceiling);

  private static void NoServerWorld(TestWorld w) =>
    ReflectionHelpers.SetProperty(
      w.Networks,
      nameof(w.Networks.ServerWorld),
      (IServerWorldAccessor?)null
    );

  #endregion

  private static int Wisps(TestWorld w) =>
    w
      .World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "SpawnParticles");

  // Fails with the leak at the inlet taken out.
  [Fact]
  public void A_member_inlet_open_on_air_shows_the_air_leaving() {
    var w = new TestWorld();
    w.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    w.PlaceFillerNode(West, "pipe", "w");
    w.AddNode(West, "pipe");
    var main = Assert.IsType<PipeNetwork>(w.NetworkAt(West));
    w.World.ClearReceivedCalls();

    Blow(main, 10f);

    Assert.Equal(1, Wisps(w));
  }

  // Fails when a network node's open end is shown here as well as by the network's leak pass.
  [Fact]
  public void A_node_blocks_open_end_is_left_to_the_network() {
    var (w, main) = Main();
    w.Accessor.SetBlock(0, West.WestCopy());
    w.World.ClearReceivedCalls();

    Blow(main, 10f);

    Assert.Equal(0, Wisps(w));
  }

  // Fails with the offer left unrecorded (nothing unblown).
  [Fact]
  public void A_blow_lands_its_air_and_records_its_offer() {
    var (w, main) = Main();

    float landed = Blow(main, 3f, seconds: 2f);

    Assert.Equal(3f, landed, 3);
    Assert.Equal(3f, main.State!.Volume, 3);
    Assert.Equal("Air", main.State.MediumType);
    long now = w.World.ElapsedMilliseconds;
    Assert.Equal(3.0, BlastMain.UnblownLitres(main, now), 3);
    Assert.Equal(1.5, BlastMain.UnblownLitres(main, now + 1000), 3);
  }

  // Fails when the offer records the litres landed, none on a main at its ceiling.
  [Fact]
  public void A_blow_at_the_ceiling_still_offers_its_litres() {
    var (w, main) = Main();
    Blow(main, 200f);
    long now = w.World.ElapsedMilliseconds;
    double before = BlastMain.UnblownLitres(main, now);

    float landed = Blow(main, 40f);

    Assert.Equal(0f, landed, 3);
    Assert.Equal(1.05f, main.State!.Pressure, 4);
    Assert.Equal(40.0, BlastMain.UnblownLitres(main, now) - before, 3);
  }

  // Fails with the ceiling check skipped.
  [Theory]
  [InlineData(0.999f)]
  [InlineData(0.5f)]
  public void A_ceiling_under_an_atmosphere_throws(float ceiling) {
    var (_, main) = Main();

    var thrown = Assert.Throws<ArgumentOutOfRangeException>(() =>
      Blow(main, 10f, ceiling: ceiling)
    );

    Assert.Equal("ceilingAtm", thrown.ParamName);
    Assert.Null(main.State);
  }

  // Fails with a ceiling of 1 atm refused, or with its air offered.
  [Fact]
  public void A_ceiling_of_an_atmosphere_fills_the_pool_and_offers_nothing() {
    var (_, main) = Main();

    Assert.Equal(90f, Blow(main, 200f, ceiling: 1f), 3);

    Assert.Equal(1f, main.State!.Pressure, 4);
    Assert.Equal(0.0, main.OfferedTotalLitres);
    BlastMain.Ledger ledger = BlastMain.Ledgers.GetOrCreateValue(main);
    Assert.Equal(0f, Assert.Single(ledger.Offers[Blower]).RateLps);
  }

  // Fails with 0 or negative litres pushed into the pool.
  [Theory]
  [InlineData(0f)]
  [InlineData(-5f)]
  public void No_litres_push_nothing(float litres) {
    var (_, main) = Main();

    Assert.Equal(0f, Blow(main, litres));

    Assert.Null(main.State);
  }

  // Fails with 0 litres returning before the offer is recorded.
  [Fact]
  public void No_litres_record_a_stopped_blower() {
    var (_, main) = Main();

    Blow(main, 0f);

    BlastMain.Ledger ledger = BlastMain.Ledgers.GetOrCreateValue(main);
    Assert.Equal(West, ledger.Inlets[Blower]);
    Assert.Equal(0f, Assert.Single(ledger.Offers[Blower]).RateLps);
  }

  // Fails with the span check skipped (the air pushed).
  [Theory]
  [InlineData(0f)]
  [InlineData(-1f)]
  public void No_span_blows_and_records_nothing(float seconds) {
    var (w, main) = Main();

    Assert.Equal(0f, Blow(main, 10f, seconds: seconds));

    Assert.Null(main.State);
    Assert.Equal(
      0.0,
      BlastMain.UnblownLitres(main, w.World.ElapsedMilliseconds)
    );
  }

  // Fails with the pool filled to the blower's ceiling over the settled gauge (5.07 kPa), with the offer cut by the
  // hold, or with the settle's age ignored (2 kPa once the furnace has stopped drawing).
  [Fact]
  public void A_blow_into_a_settled_main_offers_its_air_and_leaves_its_gauge() {
    var (w, main) = Main();
    Blow(main, 200f);
    float settled = 1f + 2f / BlastOperatingPoint.AtmosphereKPa;
    main.SettleThroughflow(200f, settled, w.Accessor);
    BlastMain.RecordSettle(main, 2f, w.World.ElapsedMilliseconds);
    double offered = main.OfferedTotalLitres;

    Assert.Equal(0f, Blow(main, 20f), 3);

    Assert.Equal(settled, main.State!.Pressure, 5);
    Assert.Equal(1.05f, main.OfferCeiling, 5);
    Assert.Equal(20.0, main.OfferedTotalLitres - offered, 3);

    w.FireBlockEntityTicks(2.001f);
    Blow(main, 20f);
    Assert.Equal(1.05f, main.State.Pressure, 5);
  }

  // Fails with the held pool left at its old warmth.
  [Fact]
  public void A_blow_into_a_settled_main_still_brings_its_warmth() {
    var (w, main) = Main();
    Blow(main, 200f);
    main.SettleThroughflow(200f, 1.01f, w.Accessor);
    BlastMain.RecordSettle(main, 1.01325f, w.World.ElapsedMilliseconds);

    BlastMain.Blow(main, Blower, West, 200f, 1f, 300f, 1.05f);

    Assert.True(main.State!.Temperature > 25f);
  }

  // Fails with the server world not asked (the call throws on the missing world).
  [Fact]
  public void A_main_with_no_server_world_takes_no_blow() {
    var (w, main) = Main();
    NoServerWorld(w);

    Assert.Equal(0f, Blow(main, 10f));

    Assert.Null(main.State);
  }

  // Fails with the pool read in place of the settled gauge, or the age ignored.
  [Fact]
  public void The_gauge_is_the_settled_one_while_fresh_and_the_pools_after() {
    var (w, main) = Main();
    Blow(main, 200f);
    float pool = BlastOperatingPoint.GaugeKPa(1.05f);
    BlastMain.RecordSettle(main, 2f, w.World.ElapsedMilliseconds);

    Assert.Equal(2f, BlastMain.GaugeKPa(main, 2f), 3);
    w.FireBlockEntityTicks(2.001f);
    Assert.Equal(pool, BlastMain.GaugeKPa(main, 2f), 3);
  }

  // Fails with the settled gauge read on a main with no server world.
  [Fact]
  public void The_gauge_with_no_server_world_is_the_pools() {
    var (w, main) = Main();
    Blow(main, 200f);
    BlastMain.RecordSettle(main, 2f, w.World.ElapsedMilliseconds);
    NoServerWorld(w);

    Assert.Equal(
      BlastOperatingPoint.GaugeKPa(1.05f),
      BlastMain.GaugeKPa(main, 2f),
      3
    );
  }

  private sealed class LineNode : BlockNetworkNode {
    public override string NetworkType => "pipe";

    public override bool HasConnectorAt(BlockFacing face) =>
      face == BlockFacing.EAST || face == BlockFacing.WEST;

    public static LineNode Shut() =>
      TestBlocks.Configure(new LineNode(), "test:linenode-shut", 1);
  }
}
