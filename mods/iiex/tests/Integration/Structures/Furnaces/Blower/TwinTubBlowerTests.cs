using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.FastForwarding;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The twin-tub blower, the iron tier's only air source. Pins the ordering of blast demand, bellows
/// pressure ceiling and riveted pipe's burst pressure, plus the speed response and production path.
/// </summary>
public class TwinTubBlowerTests {
  #region Tier balance

  private static readonly BurdenMix RichBurden = new(65f, 5f, 30f);
  private static readonly BurdenMix LeanBurden = new(85f, 5f, 10f);

  /// <summary>A cold blast furnace, purely to evaluate its burden-derived blast demand.</summary>
  private static BlockEntityBlastFurnaceCold Furnace() {
    var world = new TestWorld();
    var be = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new BlockColdBlastHearth(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Attach(be);
    // The reference rate Initialize primes, cached directly.
    ReflectionHelpers.Invoke(be, "CacheAttributes");
    return be;
  }

  /// <summary>The tubs' ceiling is Overman's wooden limit over ambient, read on the network's absolute atm.
  /// Fails with the kPa taken as atm or the ambient atmosphere dropped.</summary>
  [Fact]
  public void The_tubs_ceiling_is_five_point_two_kilopascals_over_ambient() {
    Assert.Equal(5.2f, IiexValues.TwinTubBlowerCeilingKPa, 3);
    Assert.Equal(1.0513f, BlockEntityTwinTubMPBlower.CeilingPressure, 4);
  }

  [Fact]
  public void The_bellows_never_burst_their_own_tier_of_pipe() {
    Assert.True(
      BlockEntityTwinTubMPBlower.CeilingPressure
        < PipeTestWorld.RivetedTierBurst,
      $"a blower at {BlockEntityTwinTubMPBlower.CeilingPressure} atm bursts riveted pipe "
        + $"(burst {PipeTestWorld.RivetedTierBurst} atm absolute)"
    );
  }

  #endregion

  #region Operating point

  /// <summary>The tubs at rated speed (418 L/s, 5.2 kPa ceiling) and the cast cylinder at its 3 lb valve (806 L/s,
  /// 20.7 kPa) settle a charcoal and a coke furnace at <c>Q = min(blower, sqrt(ceiling / K))</c>, <c>p = K Q^2</c>,
  /// with the figures of the air re-rating's calc.py. Fails with the two fuels' K swapped or the min dropped (the coke
  /// furnace on the tubs at the ceiling's 440 L/s, not the blower's 418).</summary>
  [Theory]
  [InlineData(10.3f, 418f, 5.2f, 418f, 1.80f)] // charcoal on the tubs
  [InlineData(26.9f, 418f, 5.2f, 418f, 4.70f)] // coke on the tubs
  [InlineData(10.3f, 806f, 20.7f, 806f, 6.69f)] // charcoal on the cylinder
  [InlineData(26.9f, 806f, 20.7f, 806f, 17.48f)] // coke on the cylinder
  [InlineData(26.9f, 900f, 5.2f, 439.7f, 5.20f)] // the ceiling binds before the blower
  public void The_furnace_settles_at_the_lesser_of_the_blower_and_the_ceiling(
    float k,
    float blowerLps,
    float ceilingKPa,
    float expectedLps,
    float expectedKPa
  ) {
    float q = BlastOperatingPoint.FlowM3s(k, blowerLps / 1000f, ceilingKPa);

    Assert.Equal(expectedLps, q * 1000f, 0);
    Assert.Equal(expectedKPa, BlastOperatingPoint.PressureKPa(k, q), 2);
  }

  /// <summary>A main carries its blowers' offer through the tuyeres it feeds up to its capacity at their ceiling, its resistance
  /// <c>K (n / m)^2</c>: the blast furnace's setup, one tub blower at axle speed 0.262 offering 156 L/s into both coke tuyeres, takes
  /// it all at 0.655 kPa; a main on one of two tuyeres takes 220 L/s of the full 418 (heat balance, The ruled demand).
  /// Fails with the offer bounded by anything but the capacity (the 156 row) or the tuyere ratio not squared (311 L/s).</summary>
  [Theory]
  [InlineData(156f, 2, 156f, 0.6546f)]
  [InlineData(418f, 1, 219.8f, 5.2f)]
  public void A_main_carries_its_offer_up_to_its_tuyeres_capacity(
    float offeredLps,
    int tuyeresOnLine,
    float expectedLps,
    float expectedKPa
  ) {
    float k = 26.9f;
    float lps = Math.Min(
      offeredLps,
      BlastOperatingPoint.CapacityM3s(
        BlastOperatingPoint.LineK(k, tuyeresOnLine, 2),
        5.2f
      ) * 1000f
    );

    Assert.Equal(expectedLps, lps, 1);
    Assert.Equal(
      expectedKPa,
      BlastOperatingPoint.PressureKPa(
        BlastOperatingPoint.LineK(k, tuyeresOnLine, 2),
        lps / 1000f
      ),
      3
    );
  }

  /// <summary>The tubs offer 1,995.8 L/s times the axle speed: 522.9 L/s at the setup's axle speed 0.262.
  /// Fails with the speed band back or the rated output moved.</summary>
  [Fact]
  public void The_tubs_offer_523_litres_a_second_at_axle_speed_0_262() =>
    Assert.Equal(
      522.9f,
      BlockEntityTwinTubMPBlower.DeliveredPerSecond(0.262f),
      1
    );

  /// <summary>The shipped K of each fuel feeds the same points. Fails with the defaults swapped.</summary>
  [Fact]
  public void The_shipped_resistances_give_the_tubs_their_points() {
    float charcoal = BlastOperatingPoint.PressureKPa(
      IiexValues.BfBlastDemandKCharcoal,
      BlastOperatingPoint.FlowM3s(
        IiexValues.BfBlastDemandKCharcoal,
        BlockEntityTwinTubMPBlower.DeliveredPerSecond(
          BlockEntityTwinTubMPBlower.RatedSpeed
        ) / 1000f,
        IiexValues.TwinTubBlowerCeilingKPa
      )
    );
    float coke = BlastOperatingPoint.PressureKPa(
      IiexValues.BfBlastDemandKCoke,
      BlastOperatingPoint.FlowM3s(
        IiexValues.BfBlastDemandKCoke,
        BlockEntityTwinTubMPBlower.DeliveredPerSecond(
          BlockEntityTwinTubMPBlower.RatedSpeed
        ) / 1000f,
        IiexValues.TwinTubBlowerCeilingKPa
      )
    );

    Assert.Equal(1.80f, charcoal, 2);
    Assert.Equal(4.70f, coke, 2);
  }

  /// <summary>The line's absolute atm reads as gauge kPa over ambient. Fails with the ambient atmosphere dropped.</summary>
  [Fact]
  public void The_tubs_ceiling_reads_five_point_two_kilopascals_of_gauge() {
    Assert.Equal(
      5.2f,
      BlastOperatingPoint.GaugeKPa(BlockEntityTwinTubMPBlower.CeilingPressure),
      1
    );
    Assert.Equal(0f, BlastOperatingPoint.GaugeKPa(0.9f));
  }

  // The ascending pipe-tier ordering is asserted in the iiex suite: iiex cannot see iiex's config.

  #endregion

  #region Speed response

  /// <summary>The air follows the crank with no band and no cap: 418 L/s at the drawn 10 rpm, 599 L/s at 0.30.
  /// Fails with the 0.15 to 0.45 band back (0.30 reads 209) or a cap at 418 (0.30 reads 418).</summary>
  [Theory]
  [InlineData(0f, 0f)]
  [InlineData(0.1047f, 209f)]
  [InlineData(0.2094f, 418f)]
  [InlineData(0.30f, 599f)]
  public void Air_follows_the_crank(float speed, float expected) {
    Assert.Equal(
      expected,
      BlockEntityTwinTubMPBlower.DeliveredPerSecond(speed),
      0
    );
  }

  #endregion

  #region Production

  /// <summary>A blower node in its own single-cell blast main, driven by <c>ProduceAir</c> with an axle
  /// speed directly.</summary>
  private static (
    TestWorld world,
    PipeNetwork net,
    BlockEntityTwinTubMPBlower blower
  ) Rig(string type = "twintubblower") {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));

    var blowerBlock = TestBlocks.Configure(
      new BlockTwinTubMPBlower(),
      $"iiex:furnace-{type}-n",
      120,
      ("type", type),
      ("orientation", "n")
    );
    blowerBlock.SetNetworkTypeForTest("twintubblower");
    blowerBlock.ApplyOrientationForTest("n");

    var blower = new BlockEntityTwinTubMPBlower();
    var pos = new BlockPos(0, 0, 0);
    world.Place(pos, blowerBlock, blower);
    world.Attach(blower);
    world.AddNode(pos, "pipe");
    ReflectionHelpers.SetProperty(
      blower,
      nameof(blower.NetworkSystem),
      world.Networks
    );

    return (world, (PipeNetwork)world.NetworkAt(pos)!, blower);
  }

  /// <summary>The air lands in the network of the blast connector's cell, not the core's own. Fails with the
  /// blast cell skipped for the core's network.</summary>
  [Fact]
  public void A_driven_blower_blows_into_the_network_its_blast_connector_joins() {
    var (world, own, blower) = Rig();
    var blastCell = new BlockPos(0, 1, -2);
    world.AddNode(blastCell, "pipe");
    var main = (PipeNetwork)world.NetworkAt(blastCell)!;

    float produced = blower.ProduceAir(
      BlockEntityTwinTubMPBlower.RatedSpeed,
      1f
    );

    Assert.True(produced > 0f, "a driven blower should produce air");
    Assert.Equal(produced, main.State!.Volume, 3);
    Assert.Equal(0f, own.State?.Volume ?? 0f);
  }

  /// <summary>The air enters at the climate's temperature now. Fails with the climate not read, or read in another
  /// mode.</summary>
  [Fact]
  public void A_driven_blower_blows_air_at_the_climate_temperature() {
    var (world, net, blower) = Rig();
    world
      .Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        EnumGetClimateMode.NowValues,
        Arg.Any<double>()
      )
      .Returns(new ClimateCondition { Temperature = -10f });

    blower.ProduceAir(BlockEntityTwinTubMPBlower.RatedSpeed, 1f);

    Assert.Equal(-10f, net.State!.Temperature, 3);
  }

  /// <summary>The blower's own node joins no main, yet its readout carries the main's air, not "empty". Fails with
  /// the copy of the main's state into the blower's readout dropped.</summary>
  [Fact]
  public void A_blower_on_a_main_reads_the_air_the_main_carries() {
    var (world, _, blower, _) = PortRig(true);

    ReflectionHelpers.Invoke(
      blower,
      "Blow",
      BlockEntityTwinTubMPBlower.RatedSpeed,
      1f
    );

    var info = new StringBuilder();
    blower.GetBlockInfo(world.Player().Player, info);
    Assert.Contains("exlib:pipe-info-medium", info.ToString());
    Assert.DoesNotContain("exlib:pipe-info-empty", info.ToString());
  }

  [Fact]
  public void A_driven_blower_puts_air_into_its_own_network() {
    var (_, net, blower) = Rig();
    Assert.Equal(0f, net.State?.Volume ?? 0f);

    float produced = blower.ProduceAir(
      BlockEntityTwinTubMPBlower.RatedSpeed,
      1f
    );

    Assert.True(produced > 0f, "a driven blower should produce air");
    Assert.Equal("Air", net.State!.MediumType);
    Assert.True(net.State!.Volume > 0f);
  }

  /// <summary>An unfinished blower blows nothing at full axle speed; paying the last stage lets it.
  /// Fails with the construction gate removed from <c>Blow</c>.</summary>
  [Fact]
  public void An_unfinished_blower_blows_nothing_until_its_last_stage_is_paid() {
    var (_, net, blower) = Rig();
    float speed = BlockEntityTwinTubMPBlower.RatedSpeed;

    ReflectionHelpers.Invoke(blower, "Blow", speed, 1f);
    Assert.Equal(0f, net.State?.Volume ?? 0f);

    RccFake.Complete(blower);
    ReflectionHelpers.Invoke(blower, "Blow", speed, 1f);
    Assert.True(
      net.State!.Volume > 0f,
      "a finished, driven blower should put air in its main"
    );
  }

  [Fact]
  public void An_undriven_blower_leaves_the_main_alone() {
    var (world, net, blower) = Rig();
    net.TryProduceGas(20f, 20f, "Air", world.Accessor, maxOutputPressure: 2f);
    float before = net.State!.Volume;

    Assert.Equal(0f, blower.ProduceAir(0f, 1f));

    Assert.Equal(before, net.State!.Volume, 3);
  }

  [Fact]
  public void A_half_speed_axle_delivers_half_the_air_of_a_rated_one() {
    var (_, fastNet, fast) = Rig();
    var (_, slowNet, slow) = Rig();
    float mid = BlockEntityTwinTubMPBlower.RatedSpeed / 2f;

    float fullOutput = fast.ProduceAir(
      BlockEntityTwinTubMPBlower.RatedSpeed,
      0.01f
    );
    float halfOutput = slow.ProduceAir(mid, 0.01f);

    Assert.True(fullOutput > 0f && halfOutput > 0f);
    Assert.Equal(fullOutput / 2f, halfOutput, 1);
  }

  [Fact]
  public void The_blower_never_pushes_its_line_past_the_pressure_ceiling() {
    var (_, net, blower) = Rig();

    // Blows past what the single cell can hold; the ceiling, not the volume, must stop it.
    for (int i = 0; i < 60; i++)
      blower.ProduceAir(BlockEntityTwinTubMPBlower.RatedSpeed, 1f);

    float ceiling = BlockEntityTwinTubMPBlower.CeilingPressure;
    Assert.True(
      net.State!.Pressure <= ceiling + 0.001f,
      $"line reached {net.State!.Pressure} atm, ceiling is {ceiling}"
    );
    Assert.True(
      net.State!.Pressure >= ceiling - 0.01f,
      $"line stopped at {net.State!.Pressure} atm, short of the ceiling {ceiling}"
    );
  }

  /// <summary>The tubs blow at the angle the crank turned over the real seconds since it was last read, not at the
  /// network's speed of the moment. Fails with the port's speed blown (0.299), the angle taken signed (-0.22), the
  /// gearing left out (0.22 at a ratio of -2) or the seconds left out (0.22 over two seconds).</summary>
  [Theory]
  [InlineData(1.1f, 1f, 1000, 0.22f)]
  [InlineData(-1.1f, 1f, 1000, 0.22f)]
  [InlineData(1.1f, -2f, 1000, 0.44f)]
  [InlineData(1.1f, 1f, 2000, 0.11f)]
  public void The_tubs_blow_at_the_crank_s_mean_speed(
    float turned,
    float ratio,
    long elapsedMs,
    float expected
  ) {
    var blower = new BlockEntityTwinTubMPBlower();
    blower.CrankSpeed(100f, 1, ratio, 5000, 0.299f, false);

    Assert.Equal(
      expected,
      blower.CrankSpeed(
        100f + turned,
        1,
        ratio,
        5000 + elapsedMs,
        0.299f,
        false
      ),
      4
    );
  }

  /// <summary>Where no angle measures the time, the tubs blow at the port's speed: on the first call, with no axle,
  /// after a change of network and while the port is not turning. Fails with any of the four guards dropped: 20.22
  /// on the first call, 20 with no axle, 0.22 on another network, 0.22 over a port at 0.</summary>
  [Theory]
  [InlineData(false, 1.1f, 1L, 0.299f)]
  [InlineData(true, null, 1L, 0.299f)]
  [InlineData(true, 1.1f, 2L, 0.299f)]
  [InlineData(true, 1.1f, 1L, 0f)]
  public void Without_a_measured_turn_the_tubs_blow_at_the_port_s_speed(
    bool read,
    float? turned,
    long networkId,
    float portSpeed
  ) {
    var blower = new BlockEntityTwinTubMPBlower();
    if (read)
      blower.CrankSpeed(100f, 1, 1f, 5000, 0.299f, false);

    Assert.Equal(
      portSpeed,
      blower.CrankSpeed(100f + turned, networkId, 1f, 6000, portSpeed, false)
    );
  }

  /// <summary>The crank's mean is read over at least a second; a read inside the window returns the last mean and
  /// leaves the angle where it was read. Fails with the window dropped: 0.22 becomes 0.20 over the half second and
  /// 0.24 over the next.</summary>
  [Fact]
  public void The_crank_is_read_once_a_second() {
    var blower = new BlockEntityTwinTubMPBlower();
    blower.CrankSpeed(100f, 1, 1f, 0, 0.299f, false);
    float first = blower.CrankSpeed(101.1f, 1, 1f, 1000, 0.299f, false);

    float inside = blower.CrankSpeed(101.6f, 1, 1f, 1500, 0.299f, false);
    float second = blower.CrankSpeed(102.2f, 1, 1f, 2000, 0.299f, false);

    Assert.Equal(0.22f, first, 4);
    Assert.Equal(0.22f, inside, 4);
    Assert.Equal(0.22f, second, 4);
  }

  /// <summary>A replay step after one read blows that read, whatever the port reads at the instant. Fails with the port's
  /// speed blown in a replay (0.299 against 0.22).</summary>
  [Fact]
  public void A_replay_step_blows_the_last_mean() {
    var blower = new BlockEntityTwinTubMPBlower();
    blower.CrankSpeed(100f, 1, 1f, 0, 0.299f, false);
    blower.CrankSpeed(101.1f, 1, 1f, 1000, 0.299f, false);

    Assert.Equal(
      0.22f,
      blower.CrankSpeed(101.1f, 1, 1f, 1000, 0.299f, true),
      4
    );
  }

  /// <summary>A replay step blows the running mean of the reads, not the last of them: forty reads that swing between
  /// 0.20 and 0.24 and end on 0.24 replay at 0.22. Fails with the last read blown in a replay (0.24).</summary>
  [Fact]
  public void A_replay_step_blows_the_running_mean_of_the_reads() {
    var blower = new BlockEntityTwinTubMPBlower();
    float angle = 100f;
    blower.CrankSpeed(angle, 1, 1f, 0, 0.299f, false);
    for (int read = 1; read <= 40; read++) {
      angle += read % 2 == 0 ? 1.2f : 1.0f;
      blower.CrankSpeed(angle, 1, 1f, read * 1000, 0.299f, false);
    }

    Assert.Equal(
      0.22f,
      blower.CrankSpeed(angle, 1, 1f, 40000, 0.299f, true),
      0.003f
    );
  }

  /// <summary>A wheel's spin-up reads do not stay in the running mean: reads of 0.08 and 0.18 and then thirty of 0.22
  /// replay at 0.22. Fails with the restart ratio off (0.214 against 0.22).</summary>
  [Fact]
  public void A_replay_step_forgets_the_spin_up_reads() {
    var blower = new BlockEntityTwinTubMPBlower();
    float angle = 100f;
    blower.CrankSpeed(angle, 1, 1f, 0, 0.299f, false);
    float[] steps = [.. new[] { 0.4f, 0.9f }, .. Enumerable.Repeat(1.1f, 30)];
    for (int read = 1; read <= steps.Length; read++) {
      angle += steps[read - 1];
      blower.CrankSpeed(angle, 1, 1f, read * 1000, 0.299f, false);
    }

    Assert.Equal(
      0.22f,
      blower.CrankSpeed(angle, 1, 1f, 32000, 0.299f, true),
      0.002f
    );
  }

  /// <summary>A change of network starts the running mean again: a replay step on the new network before its first
  /// read blows the port's speed. Fails with the running mean kept across the change (0.22 against 0.15).</summary>
  [Fact]
  public void A_new_network_starts_the_running_mean_again() {
    var blower = new BlockEntityTwinTubMPBlower();
    blower.CrankSpeed(100f, 1, 1f, 0, 0.299f, false);
    blower.CrankSpeed(101.1f, 1, 1f, 1000, 0.299f, false);
    blower.CrankSpeed(50f, 2, 1f, 1500, 0.15f, false);

    Assert.Equal(0.15f, blower.CrankSpeed(50f, 2, 1f, 1500, 0.15f, true), 4);
  }

  /// <summary>A replay step after a change of network, or with the port not turning, blows the port's speed. Fails
  /// with either guard dropped: 0.22 on another network, 0.22 over a port at 0.</summary>
  [Theory]
  [InlineData(2L, 0.299f)]
  [InlineData(1L, 0f)]
  public void A_replay_step_off_the_measured_network_blows_the_port_s_speed(
    long networkId,
    float portSpeed
  ) {
    var blower = new BlockEntityTwinTubMPBlower();
    blower.CrankSpeed(100f, 1, 1f, 0, 0.299f, false);
    blower.CrankSpeed(101.1f, 1, 1f, 1000, 0.299f, false);

    Assert.Equal(
      portSpeed,
      blower.CrankSpeed(101.1f, networkId, 1f, 1000, portSpeed, true)
    );
  }

  /// <summary>A vanilla network with no drive creeps at 1e-6 and its angle with it; the port reads not turning, so
  /// the tubs blow no air. Fails with the portSpeed guard dropped: the crank reads 5e-6 / RadPerSecond, above 0.</summary>
  [Fact]
  public void An_idle_vanilla_network_blows_no_air() {
    var blower = new BlockEntityTwinTubMPBlower();
    blower.CrankSpeed(0f, 1, 5f, 0, 0f, false);

    float speed = blower.CrankSpeed(1e-6f, 1, 5f, 1000, 0f, false);

    Assert.Equal(0f, speed);
  }

  #endregion

  #region Bellows clip

  /// <summary>The beat and the drawing count the shape's cycle clip in <c>CycleFrames</c>. Fails with the constant
  /// off the shipped clip's own frame count.</summary>
  [Fact]
  public void The_cycle_is_counted_in_the_clips_own_frames() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "furnace",
      "twintubblower.json"
    );
    JObject cycle = JObject.Parse(File.ReadAllText(path))["animations"]!
      .Cast<JObject>()
      .Single(a => (string?)a["code"] == "cycle");

    Assert.Equal(
      (int)cycle["quantityframes"]!,
      BlockEntityTwinTubMPBlower.CycleFrames
    );
  }

  #endregion

  #region Port load

  /// <summary>The axle's load is the gauge up to the ceiling times the air a radian over the efficiency and the
  /// 7,000 N m unit. Fails with the ceiling cap removed (8.0 reads 0.869), the unit at 10,000 (4.70 reads
  /// 0.357) or the efficiency multiplying (4.70 reads 0.141).</summary>
  [Theory]
  [InlineData(4.70f, 0.511f)]
  [InlineData(1.80f, 0.196f)]
  [InlineData(3.45f, 0.375f)]
  [InlineData(5.20f, 0.565f)]
  [InlineData(8.0f, 0.565f)]
  [InlineData(0f, 0f)]
  [InlineData(-1f, 0f)]
  public void Port_load_follows_back_pressure(float gaugeKPa, float expected) =>
    Assert.Equal(
      expected,
      BlockEntityTwinTubMPBlower.PortLoad(gaugeKPa),
      0.002f
    );

  /// <summary>The tubs move 0.399 m3 a radian of crank. Fails with the drawn 10 rpm taken as 10 rad/s
  /// (0.0418).</summary>
  [Fact]
  public void Volume_a_radian_is_the_drawn_tubs_air() =>
    Assert.Equal(0.399f, BlockEntityTwinTubMPBlower.VolumePerRadian, 0.001f);

  /// <summary>A rig whose blower has a mechanical port in its axle cell, a connector cell (0,1,-2) and, when
  /// <paramref name="mainCells"/> is true, a second pipe behind it, so the connector's run is a main.</summary>
  private static (
    TestWorld world,
    PipeNetwork? main,
    BlockEntityTwinTubMPBlower blower,
    BEBehaviorMPFillerPort port
  ) PortRig(bool mainCells, string type = "twintubblower") {
    var (world, _, blower) = Rig(type);
    var portBe = new PortHost { Pos = new BlockPos(0, 1, 0) };
    var port = new BEBehaviorMPFillerPort(portBe);
    portBe.Behaviors.Add(port);
    world.Place(portBe.Pos, new Block(), portBe);
    world.Attach(portBe);
    PipeTestWorld.SeedTiers();
    var pipe = PipeTestWorld.MakePipe(id: 2);
    for (int z = -2; z >= (mainCells ? -3 : -2); z--) {
      var pos = new BlockPos(0, 1, z);
      var be = new BlockEntityPipe { Pos = pos.Copy(), Block = pipe };
      world.Place(pos, pipe, be);
      world.Attach(be);
      world.AddNode(pos, "pipe");
    }
    RccFake.Complete(blower);
    return (
      world,
      world.NetworkAt(new BlockPos(0, 1, -2)) as PipeNetwork,
      blower,
      port
    );
  }

  private sealed class PortHost : BlockEntity;

  // Fails when the smoothed flow is read, one tick is enough, or a pipe's tree leaves out what the line reads: the
  // stroke that fills the main never reads as blocked, and only a shut main does, after two ticks that pass nothing.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_tubs_read_blocked_on_a_shut_main_alone(bool shut) {
    var (world, _, blower, _) = PortRig(true);
    Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 10);
    world.Place(new BlockPos(0, 1, -1), rock);
    if (shut)
      world.Place(new BlockPos(0, 1, -4), rock);
    var client = new BlockEntityTwinTubMPBlower {
      Pos = blower.Pos,
      Block = blower.Block,
    };
    world.Attach(client);
    RccFake.Complete(client);
    IPlayer player = world.Player().Player;

    for (int stroke = 1; stroke <= 12; stroke++) {
      ReflectionHelpers.Invoke(
        blower,
        "Blow",
        BlockEntityTwinTubMPBlower.RatedSpeed,
        1f
      );
      var tree = new TreeAttribute();
      blower.ToTreeAttributes(tree);
      client.FromTreeAttributes(tree, world.World);

      string key =
        shut && stroke > 3 ? "blower-info-blocked" : "blower-info-blowing";
      foreach (BlockEntityTwinTubMPBlower side in new[] { blower, client }) {
        var info = new StringBuilder();
        side.GetBlockInfo(player, info);
        Assert.True(info.ToString().Contains(key), $"stroke {stroke}: {info}");
      }
      world.Tick();
    }
  }

  // Fails when the connector's own state is shown: it stands full at the ceiling with no pipe on it.
  [Fact]
  public void The_tubs_with_no_pipe_read_blowing_and_an_empty_pipe() {
    var (world, main, blower, _) = PortRig(false);
    Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 10);
    world.Place(new BlockPos(0, 1, -1), rock);
    world.Place(new BlockPos(0, 1, -3), rock);
    IPlayer player = world.Player().Player;

    for (int stroke = 1; stroke <= 8; stroke++) {
      Tick(blower);
      var info = new StringBuilder();
      blower.GetBlockInfo(player, info);
      Assert.Contains("blower-info-blowing", info.ToString());
      Assert.Contains("exlib:pipe-info-empty", info.ToString());
      world.Tick();
    }
    Assert.Equal(
      BlockEntityTwinTubMPBlower.CeilingPressure,
      main!.State!.HeldPressure,
      0.002f
    );
  }

  private static void Tick(BlockEntityTwinTubMPBlower blower) =>
    ReflectionHelpers.Invoke(
      blower,
      "LoadAndBlow",
      BlockEntityTwinTubMPBlower.RatedSpeed,
      1f
    );

  /// <summary>The port reads the gauge of the main on the connector. Fails with the constant 0.2 back.</summary>
  [Fact]
  public void Blower_port_reads_its_main_s_gauge() {
    var (world, main, blower, port) = PortRig(true);
    main!.TryProduceGas(1f, 20f, "Air", world.Accessor, maxOutputPressure: 2f);
    main.SettleThroughflow(0f, 1f + 4.70f / 101.325f, world.Accessor);

    Tick(blower);

    Assert.Equal(0.511f, port.Resistance, 0.002f);
  }

  /// <summary>The port reads the gauge a furnace settled the main at, not the pool the last stroke filled. Fails with the pool
  /// read (0.565, the ceiling).</summary>
  [Fact]
  public void Blower_port_reads_the_furnace_s_settled_gauge() {
    var (_, main, blower, port) = PortRig(true);
    Tick(blower);
    BlastMain.RecordSettle(main!, 4.70f, 0);

    Tick(blower);

    Assert.Equal(0.511f, port.Resistance, 0.002f);
  }

  /// <summary>A blow records its offer on the main, rated over the tick it covers, and the furnace's reach leaves the
  /// share of that tick not yet elapsed unblown. Fails with the offer left unrecorded (nothing unblown).</summary>
  [Fact]
  public void A_blow_records_its_offer_over_its_tick() {
    var (_, main, blower, _) = PortRig(true);
    double before = main!.OfferedTotalLitres;

    ReflectionHelpers.Invoke(
      blower,
      "Blow",
      BlockEntityTwinTubMPBlower.RatedSpeed,
      2f
    );

    double offered = main.OfferedTotalLitres - before;
    Assert.True(offered > 0.0, "a driven blower offers air");
    Assert.Equal(offered * 3.0 / 4.0, BlastMain.UnblownLitres(main, 500), 3);
  }

  /// <summary>A standing shaft records a stopped blower on its main. Fails with a speed of 0 returning before the
  /// blow.</summary>
  [Fact]
  public void A_standing_blower_records_a_stopped_offer() {
    var (_, main, blower, _) = PortRig(true);

    blower.ProduceAir(0f, 1f);

    BlastMain.Ledger ledger = BlastMain.Ledgers.GetOrCreateValue(main!);
    Assert.Equal(0f, Assert.Single(ledger.Offers[blower.Pos]).RateLps);
    Assert.Equal(new BlockPos(0, 1, -2), ledger.Inlets[blower.Pos]);
  }

  /// <summary>Under a configured ceiling of 0 kPa or less the tubs fill their main to 1 atm and offer a furnace
  /// nothing. Fails with the blower standing still at such a ceiling, or with the ceiling passed to
  /// <see cref="BlastMain.Blow"/> unclamped (it throws under 1 atm).</summary>
  [Theory]
  [InlineData(0f)]
  [InlineData(-5f)]
  public void A_ceiling_of_zero_kilopascals_fills_the_main_and_offers_nothing(
    float ceilingKPa
  ) {
    var (_, main, blower, _) = PortRig(true);
    float original = IiexValues.TwinTubBlowerCeilingKPa;
    try {
      IiexValues.Edit(c => c.TwinTubBlowerCeilingKPa = ceilingKPa);

      for (int i = 0; i < 60; i++)
        Tick(blower);

      Assert.Equal("Air", main!.State!.MediumType);
      Assert.Equal(1f, main.State.Pressure, 3);
      Assert.Equal(0.0, main.OfferedTotalLitres);
      BlastMain.Ledger ledger = BlastMain.Ledgers.GetOrCreateValue(main);
      Assert.NotEmpty(ledger.Offers[blower.Pos]);
      Assert.All(ledger.Offers[blower.Pos], o => Assert.Equal(0f, o.RateLps));
    } finally {
      IiexValues.Edit(c => c.TwinTubBlowerCeilingKPa = original);
    }
  }

  /// <summary>A stroke of L litres over a span s is read at s/4, s/2 and s as L/4, L/2 and L. Fails with the whole stroke
  /// counted at once.</summary>
  [Fact]
  public void A_stroke_is_read_over_the_span_after_it() {
    var (world, main, _, _) = PortRig(true);
    double before = main!.OfferedTotalLitres;
    main.TryProduceGas(300f, 20f, "Air", world.Accessor, maxOutputPressure: 2f);
    double litres = main.OfferedTotalLitres - before;
    Assert.True(litres > 0.0, "the main takes the stroke");
    BlastMain.RecordOffer(
      main,
      new BlockPos(1, 1, 1),
      new BlockPos(1, 1, 1),
      (float)litres,
      2f,
      10_000
    );

    foreach (
      var (ms, share) in new[]
      {
        (10_500L, 0.25),
        (11_000L, 0.5),
        (12_000L, 1.0),
      }
    ) {
      double read =
        main.OfferedTotalLitres - BlastMain.UnblownLitres(main, ms) - before;
      Assert.Equal(litres * share, read, 3);
    }
  }

  /// <summary>A blower offering 100 L/s with its strokes 1.0, 1.1 and 0.9 s apart reads 100 L/s at each read between
  /// them, the late stroke's gap read as blown. Fails with each stroke read over the span after its own stamp (the
  /// gap reads 0, the read after it 90 L/s).</summary>
  [Fact]
  public void Strokes_a_little_late_or_early_still_read_a_steady_rate() {
    var (world, main, _, _) = PortRig(true);
    var pos = new BlockPos(1, 1, 1);
    BlastMainDraw.Accounted? last = null;
    var rates = new List<double>();
    foreach (
      var (at, span, readAt) in new[]
      {
        (1_000L, 1f, 1_500L),
        (2_100L, 1.1f, 2_500L),
        (3_000L, 0.9f, 3_500L),
      }
    ) {
      double before = main!.OfferedTotalLitres;
      main.TryProduceGas(
        100f * span,
        20f,
        "Air",
        world.Accessor,
        maxOutputPressure: 2f
      );
      BlastMain.RecordOffer(
        main,
        pos,
        pos,
        (float)(main.OfferedTotalLitres - before),
        span,
        at
      );
      if (last == null)
        last = BlastMainDraw.Reach(main, at, null).Accounted;
      BlastMainDraw.ReachRead read = BlastMainDraw.Reach(main, readAt, last);
      last = read.Accounted;
      rates.Add(read.Litres / read.Seconds);
    }

    Assert.All(rates, rate => Assert.Equal(100.0, rate, 1.0));
  }

  /// <summary>A blower that offers again four seconds after a one second stroke has its new stroke read over its own span, not
  /// the stall before it. Fails with any gap bridged (the new stroke reads whole at once).</summary>
  [Fact]
  public void A_stroke_after_a_long_stall_is_read_over_its_own_span() {
    var (world, main, _, _) = PortRig(true);
    var pos = new BlockPos(1, 1, 1);
    BlastMainDraw.Accounted? seed = null;
    foreach (long at in new[] { 1_000L, 5_000L }) {
      double before = main!.OfferedTotalLitres;
      main.TryProduceGas(
        100f,
        20f,
        "Air",
        world.Accessor,
        maxOutputPressure: 2f
      );
      BlastMain.RecordOffer(
        main,
        pos,
        pos,
        (float)(main.OfferedTotalLitres - before),
        1f,
        at
      );
      seed ??= BlastMainDraw.Reach(main, at, null).Accounted;
    }

    double stroke = main!.OfferedTotalLitres / 2.0;
    BlastMainDraw.ReachRead read = BlastMainDraw.Reach(main, 5_500, seed);

    Assert.Equal(stroke * 1.5, read.Litres, 1.0);
  }

  /// <summary>Strokes recorded inside a fast-forward replay, where the world's clock stands still across the steps, are
  /// each read whole in the step after, and the last over the second after the replay, whichever of the blower and the
  /// furnace ticks first. Fails with a replayed stroke chained after the last one's end (every read at the standing clock
  /// reaches nothing), with one that ends at its own stamp (blower first, the first live read after the replay reaches
  /// nothing) and with an earlier step's stroke still unblown (furnace first, that read reaches two strokes).</summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Replayed_strokes_are_read_whole_and_the_last_over_the_second_after(
    bool blowerFirst
  ) {
    var (world, main, _, _) = PortRig(true);
    var pos = new BlockPos(1, 1, 1);
    BlastMainDraw.Accounted last = BlastMainDraw
      .Reach(main!, 10_000, null)
      .Accounted;
    double Blow() {
      double before = main!.OfferedTotalLitres;
      main.TryProduceGas(
        100f,
        20f,
        "Air",
        world.Accessor,
        maxOutputPressure: 2f
      );
      return main.OfferedTotalLitres - before;
    }
    BlastMainDraw.ReachRead Read(long atMs) {
      BlastMainDraw.ReachRead read = BlastMainDraw.Reach(main!, atMs, last);
      last = read.Accounted;
      return read;
    }

    double blown = 0.0;
    for (int step = 0; step < 3; step++) {
      double litres = 0.0;
      void Stroke() {
        litres = Blow();
        Assert.True(litres > 0.0, "the main takes the stroke");
        BlastMain.RecordOffer(main!, pos, pos, (float)litres, 1f, 10_000);
      }
      using (FastForward.Replay(1.0 + (step / 120.0))) {
        if (blowerFirst)
          Stroke();
        Assert.Equal(blown, Read(10_000).Litres, 1.0);
        if (!blowerFirst)
          Stroke();
      }
      blown = litres;
    }

    Assert.Equal(blown, Read(10_800).Litres / 0.8, 1.0);
    double live = Blow();
    BlastMain.RecordOffer(main!, pos, pos, (float)live, 1f, 10_800);
    Assert.Equal((0.2 * blown) + (0.8 * live), Read(11_800).Litres, 1.0);
  }

  /// <summary>Strokes with an even blower swing are read by the furnace with no wider a swing. Fails with the forecast lead
  /// restored (the reach adds the rate over the time since the stroke, and the swing doubles).</summary>
  [Fact]
  public void Steady_offer_swings_no_wider_than_the_blower() {
    var (world, main, _, _) = PortRig(true);
    var pos = new BlockPos(1, 1, 1);
    var blown = new List<double>();
    var read = new List<double>();
    double last = main!.OfferedTotalLitres;
    double lastReach = last;
    for (int k = 0; k < 200; k++) {
      double rate =
        200.0 * (1.0 + 0.06 * Math.Sqrt(2.0) * Math.Sin(k * 2.399963));
      double before = main.OfferedTotalLitres;
      main.TryProduceGas(
        (float)rate,
        20f,
        "Air",
        world.Accessor,
        maxOutputPressure: 2f
      );
      double litres = main.OfferedTotalLitres - before;
      long at = 1_000_000L + 1000L * k + 300;
      BlastMain.RecordOffer(main, pos, pos, (float)litres, 1f, at);
      blown.Add(litres);
      double reach =
        main.OfferedTotalLitres - BlastMain.UnblownLitres(main, at + 500);
      read.Add(reach - lastReach);
      lastReach = reach;
    }

    Assert.True(blown.Average() > 0.0, "the blower offers air");
    Assert.True(
      Sd(read.Skip(2)) <= Sd(blown.Skip(2)),
      $"the furnace reads sd {Sd(read.Skip(2))} against the blower's {Sd(blown.Skip(2))}"
    );
  }

  private static double Sd(IEnumerable<double> values) {
    var list = values.ToList();
    double mean = list.Average();
    return Math.Sqrt(list.Sum(v => (v - mean) * (v - mean)) / list.Count);
  }

  /// <summary>A connector with nothing behind it blows into the air and loads nothing. Fails with the
  /// node-count rule dropped (0.565).</summary>
  [Fact]
  public void An_open_connector_carries_no_load() {
    var (_, main, blower, port) = PortRig(false);
    Assert.Equal(1, main!.Nodes.Count);

    Tick(blower);
    Tick(blower);

    Assert.Equal(0f, port.Resistance);
  }

  /// <summary>The load is read before the tubs fill the main. Fails with the read after <c>Blow</c>.</summary>
  [Fact]
  public void Blower_reads_the_gauge_before_it_blows() {
    var (_, main, blower, port) = PortRig(true);
    Assert.Null(main!.State);

    Tick(blower);

    Assert.Equal(0f, port.Resistance);
  }

  /// <summary>A main no furnace draws fills to the ceiling and loads the wheel there. Fails with the cap read
  /// as 0.</summary>
  [Fact]
  public void A_main_no_furnace_draws_loads_the_ceiling() {
    var (_, _, blower, port) = PortRig(true);

    Tick(blower);
    Tick(blower);

    Assert.Equal(0.565f, port.Resistance, 0.002f);
  }

  /// <summary>Either hand fills its main alike in either turning sense: the port its footprint declares drives the
  /// crank, and the air lands behind the blast connector it declares. Fails with the crank's turn read signed, or
  /// with the mirrored hand's drive port left on the west face.</summary>
  [Theory]
  [InlineData("twintubblower", "west", 1f)]
  [InlineData("twintubblower", "west", -1f)]
  [InlineData("twintubblowermirror", "east", 1f)]
  [InlineData("twintubblowermirror", "east", -1f)]
  public void Either_hand_fills_the_main_in_either_turning_sense(
    string type,
    string face,
    float sense
  ) {
    ExBlockDef def = BlockTwinTubMPBlower
      .Definitions("iiex")
      .Single(d =>
        d.Location.Path.EndsWith($"/{type}.json", StringComparison.Ordinal)
      );
    var cells = (JArray)
      DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;
    JToken Cell(int y, int z) =>
      cells.Single(o =>
        (int)o["x"]! == 0 && (int)o["y"]! == y && (int)o["z"]! == z
      );
    Assert.Equal(face, (string)Cell(1, 0)["behaviors"]![0]!["face"]!);
    Assert.NotNull(Cell(1, -2)["behaviors"]);
    var (_, main, blower, port) = PortRig(true, type);
    port.ConfigureFromFiller(null, BlockFacing.FromCode(face), null);
    var network = MechPower.Network(speed: 0.22f * sense);
    ReflectionHelpers.SetField(port, "network", network);

    ReflectionHelpers.Invoke(
      blower,
      "BlowTick",
      0.01f,
      0L,
      network.AngleRad,
      false
    );
    network.AngleRad = 1.1f * sense;
    ReflectionHelpers.Invoke(
      blower,
      "BlowTick",
      0.01f,
      1000L,
      network.AngleRad,
      false
    );

    // Two hundredths of a second at 439 L/s, the tubs' air at axle speed 0.22.
    Assert.Equal(8.78f, main!.State!.Volume, 0.02f);
  }

  #endregion

  #region Footprint

  [Fact]
  public void The_footprint_hosts_a_mechanical_port_on_its_axle_cell() {
    ExBlockDef def = BlockTwinTubMPBlower.Definitions("iiex").First();
    var offsets = (JArray)
      DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;

    // 2x6x4 with 42 cells, minus the principal = 41 filler cells.
    Assert.Equal(41, offsets.Count);

    JToken port = offsets.Single(o =>
      (int)o["y"]! == 1 && (int)o["z"]! == 0 && (int)o["x"]! == 0
    );
    var behaviors = (JArray)port["behaviors"]!;
    Assert.Equal(
      "exlib.BEBehaviorMPFillerPort",
      (string)behaviors[0]!["code"]!
    );
    Assert.Equal("west", (string)behaviors[0]!["face"]!);
    Assert.Contains("w", (string)port["attachFaces"]!);
  }

  // Fails when one of the four top cells at y 5 leaves the footprint, its box table entry takes a
  // collision box, or a selection box of its own rather than the 2-voxel top of the receiver's box below.
  [Fact]
  public void The_four_top_cells_are_claimed_and_hold_only_the_receivers_top() {
    ExBlockDef def = BlockTwinTubMPBlower.Definitions("iiex").First();
    var offsets = (JArray)
      DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;

    foreach ((int x, int z) in new[] { (0, -1), (1, -1), (0, 0), (1, 0) }) {
      Assert.Single(
        offsets.Where(o =>
          (int)o["x"]! == x && (int)o["y"]! == 5 && (int)o["z"]! == z
        )
      );
      CellBoxes boxes = LayoutCells.Of(def)[(x, 5, z)];
      Assert.Empty(boxes.Collision!);
      Cuboidf top = Assert.Single(boxes.Selection!);
      Assert.Equal(0f, top.Y1);
      Assert.Equal(0.125f, top.Y2);
    }
  }

  /// <summary>The blast connector is a pipe-network member on the north face of the first column's north cell and
  /// forwards nothing through. Fails with the member moved or a pass-through added.</summary>
  [Fact]
  public void The_blast_connector_is_a_pipe_member_on_the_north_cell_without_pass_through() {
    ExBlockDef def = BlockTwinTubMPBlower.Definitions("iiex").First();
    var offsets = (JArray)
      DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;

    JToken blast = offsets.Single(o =>
      (int)o["x"]! == 0 && (int)o["y"]! == 1 && (int)o["z"]! == -2
    );
    var behaviors = (JArray)blast["behaviors"]!;
    Assert.Equal(
      "exlib.BEBehaviorNetworkMember",
      (string)behaviors[0]!["code"]!
    );
    Assert.Equal("north", (string)behaviors[0]!["face"]!);
    Assert.Equal("pipe", (string)behaviors[0]!["properties"]!["networkType"]!);
    Assert.DoesNotContain("passThrough", offsets.ToString());
  }

  [Theory]
  [InlineData("n", 0)]
  [InlineData("e", 270)]
  [InlineData("s", 180)]
  [InlineData("w", 90)]
  public void The_structure_angle_follows_the_orientation_variant(
    string orientation,
    int expected
  ) {
    var block = TestBlocks.Configure(
      new BlockTwinTubMPBlower(),
      $"iiex:furnace-twintubblower-{orientation}",
      121,
      ("type", "twintubblower"),
      ("orientation", orientation)
    );
    Assert.Equal(expected, block.StructureAngle);
  }

  #endregion
}
