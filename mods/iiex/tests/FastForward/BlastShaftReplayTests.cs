using System.Collections.Generic;
using System.Linq;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A lit cold blast furnace on the walked plant, its blower turned by a vanilla water wheel, over a calendar gap: the gap leaves the furnace where the same span run live leaves it.</summary>
public class BlastShaftReplayTests {
  // Seconds the wheel turns the unlit plant: the crank's 60 s running mean holds no read of the wheel's start by the gap.
  private const int TurnSeconds = 90;
  private const int WarmSeconds = 30;
  private const int ExactSeconds = 1440;

  // Calendar seconds a real second adds at the sleep rate: 284 times the default.
  private const double SleepRate = 284;

  // Smallest charge that lights: eight coke units standing at the raceways.
  private const int ThinCharge = 16;

  // The blow-in to the first iron on the tubs, 9 to 12 minutes.
  private const int FirstIronFrom = 540;
  private const int FirstIronTo = 720;

  private const string Coke = ColdBlastFurnaceRig.CokeCode;

  // Crank speeds that blow the water wheel's mean air on each fuel.
  private const float CokeSpeed = 0.194f;
  private const float CharcoalSpeed = 0.229f;

  // Seconds a replay's first iron stands off live on a steady crank: the live tick after a gap runs on top of its steps.
  private const int StepsOffLive = 2;

  // Degrees C a gap on a steady crank misses live by.
  private const float SteadyC = 3f;

  // Degrees C by which the live hearth, which keeps the peaks of the wheel's wavering flame, stands over a replay blown at the crank's
  // running mean: 23 at the most on coke, with a little room.
  private const float WaverC = 25f;

  // The share of the first iron's time by which a replay misses live on the wheel: 652 s live against 661 on coke.
  private const double WaverShare = 0.04;

  // The melt runs in batches, so a second's difference shows as a whole one: units of iron, slag and shaft in the one batch the replay
  // misses live by, with a little room.
  private const float BatchIron = 50f;
  private const float BatchSlag = 30f;
  private const int BatchShaft = 3;

  // Machine seconds slept, 5 to 30 game hours.
  private static readonly int[] Nights = [600, 1200, 1800, 2400, 3600];

  // The longest wait between two batches, seconds.
  private const int NextBatch = 150;

  // Seconds a slept night's batches may stand off live: a fixed part and a share of the seconds slept, as the crank's mean
  // the replay blows is a little under live.
  private const float NightLag = 10f;
  private const float NightLagShare = 0.003f;

  // Seconds a plant runs after a gap before it is read.
  private const int Settle = 3;

  private static readonly double HoursPerSecond =
    1.0 / GameTime.MachineSecondsPerHour;

  private readonly record struct Reading(
    FurnaceState State,
    bool BlownIn,
    float Temp,
    float Iron,
    float Slag,
    int Shaft,
    float Carbon
  );

  private static BlastPlant Lit(
    int charge = 640,
    int warm = WarmSeconds,
    string? bedFuel = null
  ) {
    var plant = new BlastPlant(wheel: true, charge: charge, bedFuel: bedFuel);
    plant.Furnace.PressuriseBlast().CutBlast();
    Live(plant, TurnSeconds);
    Assert.True(Port(plant).IsTurning);
    plant.Furnace.BlowIn();
    Live(plant, warm);
    return plant;
  }

  private static BEBehaviorMPFillerPort Port(BlastPlant plant) =>
    plant
      .Furnace.World.GetBlockEntity(plant.Blower.Pos.UpCopy())!
      .GetBehavior<BEBehaviorMPFillerPort>();

  // The world's clock moves with the listeners, as on the server: the furnace reads the blower's offers over it.
  private static void Second(BlastPlant plant) {
    TestWorld world = plant.Furnace.World;
    HashSet<long> ids = world.TickListenerIds();
    for (int fire = 0; fire < 5; fire++)
      Fire(world, ids);
  }

  private static void Fire(TestWorld world, HashSet<long> ids) {
    world.Networks.ListenerTick(
      world.Accessor,
      BlockNetworkModSystem.ListenerIntervalMs / 1000f
    );
    world.AdvanceBlockEntityTime(BlockNetworkModSystem.ListenerIntervalMs, ids);
  }

  private static void Live(BlastPlant plant, int seconds) {
    for (int i = 0; i < seconds; i++)
      Second(plant);
  }

  private static void Jump(BlastPlant plant, double seconds) {
    plant.Furnace.World.AdvanceHours(seconds * HoursPerSecond);
    Second(plant);
  }

  /// <summary>A lit plant whose crank turns at one speed, live and in a gap: no wheel waver between the two.</summary>
  private static BlastPlant LitSteady(string fuel, float speed) {
    var plant = new BlastPlant(bedFuel: fuel);
    plant.Furnace.PressuriseBlast().CutBlast();
    ReflectionHelpers.SetField(
      Port(plant),
      "network",
      new MechanicalNetwork { Speed = speed }
    );
    Turn(plant, TurnSeconds);
    plant.Furnace.BlowIn();
    Turn(plant, WarmSeconds);
    return plant;
  }

  private static void Turn(BlastPlant plant, int seconds) {
    MechanicalNetwork network = Port(plant).Network!;
    for (int i = 0; i < seconds; i++) {
      network.AngleRad += network.Speed * NetworkUnit.RadPerSecond;
      Second(plant);
    }
  }

  private static void JumpSteady(BlastPlant plant, double seconds) {
    plant.Furnace.World.AdvanceHours(seconds * HoursPerSecond);
    Turn(plant, 1);
  }

  private static float Speed(BlastPlant plant) =>
    (float)ReflectionHelpers.GetField(plant.Blower, "_lastSpeed")!;

  private static float RunningSpeed(BlockEntityTwinTubMPBlower blower) =>
    (float)ReflectionHelpers.GetField(blower, "_runningSpeed")!;

  private static double Offered(BlastPlant plant) => Offered(plant.Blower);

  private static double Offered(BlockEntityTwinTubMPBlower blower) =>
    (
      (PipeNetwork)ReflectionHelpers.Invoke(blower, "BlastNetwork")!
    ).OfferedTotalLitres;

  // One real second in the game's order: the calendar moves through it at `rate` x the default, the network
  // listener fires every 200 ms and the block-entity listeners run between the fires, after the calendar moved.
  private static void GameSecond(BlastPlant plant, double rate) {
    TestWorld world = plant.Furnace.World;
    HashSet<long> ids = world.TickListenerIds();
    for (int fire = 0; fire < 5; fire++) {
      world.AdvanceHours(rate * 0.1 * HoursPerSecond);
      world.Networks.ListenerTick(world.Accessor, 0.2f);
      world.AdvanceHours(rate * 0.1 * HoursPerSecond);
      world.AdvanceBlockEntityTime(200, ids);
    }
  }

  private static Reading Read(BlastPlant plant) {
    var f = plant.Furnace;
    return new Reading(
      f.State,
      f.Core.BlownIn,
      f.Temp,
      f.MoltenIron,
      f.MoltenSlag,
      f.ColumnUnits,
      f.CarbonUnits
    );
  }

  private static void AssertSame(
    Reading live,
    Reading replayed,
    float degrees = WaverC,
    int batches = 1
  ) {
    Assert.Equal(live.State, replayed.State);
    Assert.Equal(live.BlownIn, replayed.BlownIn);
    Assert.Equal(live.Temp, replayed.Temp, degrees);
    Assert.Equal(live.Iron, replayed.Iron, batches * BatchIron);
    Assert.Equal(live.Slag, replayed.Slag, batches * BatchSlag);
    Assert.InRange(
      replayed.Shaft,
      live.Shaft - (batches * BatchShaft),
      live.Shaft + (batches * BatchShaft)
    );
    Assert.Equal(live.Carbon, replayed.Carbon, 0.5f);
  }

  // Fails when the blower's step in a replay takes no speed from the wheel's axle, so the gap blows no air and the hearth is left cooling.
  [Fact]
  public void A_three_hour_gap_leaves_the_lit_plant_as_live_does() {
    int seconds = 3 * GameTime.MachineSecondsPerHour;
    var live = Lit();
    Live(live, seconds + Settle);

    var replayed = Lit();
    Jump(replayed, seconds);
    Live(replayed, Settle);

    Assert.True(Read(live).BlownIn);
    Assert.True(Read(live).Temp > 1000f);
    AssertSame(Read(live), Read(replayed));
  }

  // Fails when a replay step burns, heats or melts otherwise than a live tick of the same air: the replay's first iron comes more than its two odd steps off live.
  [Theory]
  [InlineData(Coke, CokeSpeed)]
  [InlineData(ColdBlastFurnaceRig.CharcoalCode, CharcoalSpeed)]
  public void On_a_steady_crank_the_first_iron_pools_within_the_two_odd_steps_of_a_gap(
    string fuel,
    float speed
  ) {
    var live = LitSteady(fuel, speed);
    int first = 0;
    for (int s = 1; first == 0 && s <= ExactSeconds; s++) {
      Turn(live, 1);
      if (live.Furnace.MoltenIron > 0f)
        first = s;
    }
    Assert.True(first > 0);

    var early = LitSteady(fuel, speed);
    JumpSteady(early, first - StepsOffLive - 1);
    var late = LitSteady(fuel, speed);
    JumpSteady(late, first + StepsOffLive);

    Assert.Equal(0f, early.Furnace.MoltenIron);
    Assert.True(late.Furnace.MoltenIron > 0f);
  }

  // Fails when a replay step burns, heats or melts otherwise than a live tick of the same air.
  [Theory]
  [InlineData(Coke, CokeSpeed, 1200)]
  [InlineData(Coke, CokeSpeed, ExactSeconds)]
  [InlineData(ColdBlastFurnaceRig.CharcoalCode, CharcoalSpeed, 1200)]
  [InlineData(ColdBlastFurnaceRig.CharcoalCode, CharcoalSpeed, ExactSeconds)]
  public void On_a_steady_crank_a_gap_leaves_the_furnace_as_live_does(
    string fuel,
    float speed,
    int seconds
  ) {
    var live = LitSteady(fuel, speed);
    Turn(live, seconds + Settle);

    var replayed = LitSteady(fuel, speed);
    JumpSteady(replayed, seconds);
    Turn(replayed, Settle);

    Assert.True(Read(live).Iron > 0f);
    AssertSame(Read(live), Read(replayed), SteadyC);
  }

  // Fails when a replay blows the crank's last one-second read instead of its running mean.
  [Fact]
  public void On_the_wheel_the_first_iron_pools_within_the_wavering_of_its_air() {
    var live = Lit(bedFuel: Coke);
    int first = 0;
    for (int s = 1; first == 0 && s <= ExactSeconds; s++) {
      Live(live, 1);
      if (live.Furnace.MoltenIron > 0f)
        first = s;
    }
    Assert.InRange(first + WarmSeconds, FirstIronFrom, FirstIronTo);

    int off = (int)(WaverShare * first);
    var early = Lit(bedFuel: Coke);
    Jump(early, first - off);
    var late = Lit(bedFuel: Coke);
    Jump(late, first + off);

    Assert.Equal(0f, early.Furnace.MoltenIron);
    Assert.True(late.Furnace.MoltenIron > 0f);
  }

  private static BlastPlant Slept(int seconds) {
    var plant = Lit(bedFuel: Coke);
    var world = plant.Furnace.World;
    double left = seconds;
    while (left > 0) {
      double step = System.Math.Min(left, SleepRate);
      world.AdvanceHours(step * HoursPerSecond);
      world.AdvanceBlockEntityTime(1000);
      world.Tick(1);
      left -= step;
    }
    Live(plant, Settle);
    return plant;
  }

  // Fails when a night at the sleep rate, the calendar ahead by 284 machine seconds at each real second with the live tick running before the network's step, loses the blower's air in the replayed gaps or blows it 1.5% under the crank's mean. A player who sleeps finds the furnace 10 to 19 s behind one that was watched, the more the longer the night, and its iron level between two runs of batches. The lag is read at the first batch the slept plant melts after each night, against the second the played plant melted the same one.
  [Fact]
  public void A_night_at_the_sleep_rate_runs_seconds_behind_live() {
    var live = Lit(bedFuel: Coke);
    var played = new List<Reading> { Read(live) };
    while (played.Count <= Nights[^1] + Settle + NextBatch) {
      Live(live, 1);
      played.Add(Read(live));
    }

    var lags = new List<int>();
    float last = 0f;
    foreach (int seconds in Nights) {
      var slept = Slept(seconds);
      int at = seconds + Settle;
      float stood = Read(slept).Iron;
      last = stood;

      for (int i = 0; i < NextBatch && Read(slept).Iron == stood; i++, at++)
        Live(slept, 1);
      Reading batch = Read(slept);
      Assert.True(batch.Iron > stood);
      int melted = played.FindIndex(r => r.Iron >= batch.Iron - 1f);
      lags.Add(at - melted);
      AssertSame(played[melted], batch);
    }
    Assert.True(
      lags.Zip(Nights)
        .All(n =>
          System.Math.Abs(n.First) <= NightLag + (NightLagShare * n.Second)
        ),
      $"seconds behind live: {string.Join(", ", lags)}"
    );
    Assert.Equal(played[Nights[^1] + Settle].Iron, last, 1f);
  }

  // Fails when the replay keeps a furnace lit over a shaft that has burned out inside the gap: live puts it out and cools it, the replayed one stays at its flame temperature.
  [Fact]
  public void A_shaft_that_runs_out_inside_a_gap_stops_the_furnace_as_live_does() {
    int gaps = 2;
    var live = Lit(ThinCharge);
    Live(live, gaps * ExactSeconds);
    Assert.Equal(FurnaceState.Idle, Read(live).State);

    var replayed = Lit(ThinCharge);
    Assert.Equal(FurnaceState.Firing, Read(replayed).State);
    for (int i = 0; i < gaps; i++) {
      Jump(replayed, ExactSeconds);
      if (i == 0)
        Assert.Equal(FurnaceState.Firing, Read(replayed).State);
    }

    Assert.Equal(0, Read(replayed).Shaft);
    AssertSame(Read(live), Read(replayed));
  }

  // Fails when the hearth takes a cooler flame at once while blast passes, live or in the replayed gap.
  [Fact]
  public void A_gap_under_a_flame_below_the_hearth_falls_as_ticks_do() {
    int seconds = 3 * GameTime.MachineSecondsPerHour;
    var live = Lit();
    ReflectionHelpers.SetProperty(live.Furnace.Core, "_internalTemp", 2500f);
    Live(live, seconds + Settle);

    var replayed = Lit();
    ReflectionHelpers.SetProperty(
      replayed.Furnace.Core,
      "_internalTemp",
      2500f
    );
    Jump(replayed, seconds);
    Live(replayed, Settle);

    double rest = 20.0 + IiexValues.BankLeakLiftC;
    double fallen =
      rest
      + (
        (2500.0 - rest) * System.Math.Exp(-3.0 / IiexValues.ShaftBankTauHours)
      );
    Assert.InRange(live.Furnace.Heat.TProcess, 0f, (float)fallen - 100f);
    Assert.Equal((float)fallen, live.Furnace.Temp, 10f);
    Assert.Equal(live.Furnace.Temp, replayed.Furnace.Temp, 2f);
  }

  private static ColdBlastFurnaceRig BankedAt1780() {
    var s = ColdBlastFurnaceScenes.StandardBurden();
    Assert.True(s.RunUntil(x => x.State == FurnaceState.Melting, 900) > 0);
    s.RunLive(60);
    s.CutBlast();
    s.RunLive(2);
    ReflectionHelpers.SetProperty(s.Core, "_internalTemp", 1780f);
    s.RunLive(1);
    return s;
  }

  // Fails when the bank reads Api.World.Calendar.TotalHours instead of GameTime.NowHours: the replay's cursor is not read, each gap is counted twice, and the hearth reads under the curve (96.9 C against 167.9 C at 48 h).
  [Theory]
  [InlineData(20)]
  [InlineData(48)]
  [InlineData(7 * 24)]
  public void A_banked_hearth_slept_through_the_replay_stands_on_the_bank_curve(
    int hours
  ) {
    var s = BankedAt1780();
    var world = s.World;

    world.AdvanceHours(hours);
    world.Tick(1, world.TickListenerIds());
    world.Tick(1, world.TickListenerIds());

    Assert.Equal(
      ColdBlastFurnaceScenarioTests.BankClosedForm(hours),
      s.Temp,
      1f
    );
  }

  // Fails when the angle is read again at each replay step and the live tick after the sleep divides what is left by
  // the real seconds since its last read: the readout dips to 0.03 against the live 0.16 for the second after the sleep.
  [Fact]
  public void The_second_after_a_sleep_reads_the_live_mean() {
    var plant = Lit();
    var live = new List<float>();
    for (int i = 0; i < 20; i++) {
      GameSecond(plant, 1);
      live.Add(Speed(plant));
    }
    float mean = live.Average();
    Assert.True(mean > 0.1f);

    foreach (double rate in new double[] { 2, 10, 50, 200, 284, 284, 284 })
      GameSecond(plant, rate);
    var after = new List<float>();
    for (int i = 0; i < 5; i++) {
      GameSecond(plant, 1);
      after.Add(Speed(plant));
    }

    Assert.Equal(mean, after[0], 0.1f * mean);
    Assert.Equal(mean, after[^1], 0.1f * mean);
  }

  // Fails when a replay step blows the port's instant speed, a sample of a cycle between 0.06 and 0.31: a four hour
  // add blows its gap at a share of the live air far from 1.
  [Fact]
  public void A_four_hour_add_blows_the_live_mean_of_air() {
    int seconds = 4 * GameTime.MachineSecondsPerHour;
    var live = Lit();
    for (int i = 0; i < 20; i++)
      GameSecond(live, 1);
    double liveBefore = Offered(live);
    Live(live, seconds);
    double liveAir = Offered(live) - liveBefore;

    var added = Lit();
    for (int i = 0; i < 20; i++)
      GameSecond(added, 1);
    double addedBefore = Offered(added);
    Jump(added, seconds);
    double addedAir = Offered(added) - addedBefore;

    Assert.True(liveAir > 0.0);
    Assert.Equal(liveAir, addedAir, 0.05 * liveAir);
  }

  // Fails when a replay blows the crank's last one-second read instead of its running mean (BlockEntityTwinTubMPBlower.CrankSpeed returning held in a replay). The gaps end after the shaft's first iron, while it burns its first courses: iron, slag and shaft within a batch, carbon within half a unit, temperature within the wheel's waver.
  [Theory]
  [InlineData(1200)]
  [InlineData(1260)]
  [InlineData(1380)]
  [InlineData(ExactSeconds)]
  public void A_gap_mid_run_burns_the_fuel_the_span_played_burns(int seconds) {
    var live = Lit(bedFuel: Coke);
    Live(live, seconds + Settle);

    var replayed = Lit(bedFuel: Coke);
    Jump(replayed, seconds);
    Live(replayed, Settle);

    Assert.True(Read(live).Iron > 0f);
    AssertSame(Read(live), Read(replayed));
  }

  // Fails when the first live tick after a gap draws no blast: the network's tick drops the ceiling of the replay's last offer (PipeNetwork.OnTick), and the furnace reads the 7.7 L/s its main holds.
  [Fact]
  public void The_tick_after_a_gap_draws_the_live_air() {
    var live = LitSteady(Coke, CokeSpeed);
    Turn(live, 61);
    var replayed = LitSteady(Coke, CokeSpeed);
    JumpSteady(replayed, 60);

    float air = live.Furnace.Core.BlastFlowLps;
    Assert.True(air > 300f);
    Assert.Equal(air, replayed.Furnace.Core.BlastFlowLps, 0.02f * air);
  }

  // Fails when a replay step reads its air over the world's clock (BlastMainDraw.Reach): the clock moves 200 ms between two listener calls, so the first step of each call draws a second of air as if it came in 0.2 s.
  [Fact]
  public void A_replay_carried_over_calls_draws_the_live_air_at_each_step() {
    const int gap = 60;
    var live = LitSteady(Coke, CokeSpeed);
    Turn(live, gap);
    float air = live.Furnace.Core.BlastFlowLps;
    Assert.True(air > 300f);

    var replayed = LitSteady(Coke, CokeSpeed);
    TestWorld world = replayed.Furnace.World;
    FastForwardDriver driver = world.Networks.FastForward;
    driver.MaxStepsPerCall = 1;
    world.AdvanceHours(gap * HoursPerSecond);
    var draws = new List<float>();
    while (!driver.CaughtUp()) {
      Fire(world, world.TickListenerIds());
      draws.Add(replayed.Furnace.Core.BlastFlowLps);
    }

    Assert.True(draws.Count >= gap, $"{draws.Count} calls");
    Assert.All(draws, draw => Assert.Equal(air, draw, 0.05f * air));
  }

  // Fails when each blower whose mean is still filling turns the line itself (ReplayedLine turning at every call): the line turns twice the live angle and both blowers read twice the live speed.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Two_blowers_on_one_line_replay_at_the_live_speed_and_air(
    bool oneGroup
  ) {
    const int spin = 3;
    const int gap = 40;
    BlastPlant Turned() {
      var plant = new BlastPlant(wheel: true, second: true);
      plant.Furnace.PressuriseBlast().CutBlast();
      if (oneGroup)
        plant.Furnace.World.Networks.FastForward.Couple(
          plant.Blower.Pos,
          plant.Second!.Pos
        );
      Live(plant, spin);
      Assert.Equal(
        oneGroup,
        plant
          .Furnace.World.FastForwardGroupOf(plant.Blower.Pos)
          .Contains(plant.Second!.Pos)
      );
      return plant;
    }

    var live = Turned();
    Live(live, gap + 1);
    var replayed = Turned();
    Jump(replayed, gap);

    float angle = Port(live).Network!.AngleRad;
    Assert.True(angle > 1f);
    Assert.Equal(angle, Port(replayed).Network!.AngleRad, 0.05f * angle);
    foreach (
      var (l, r) in new[]
      {
        (live.Blower, replayed.Blower),
        (live.Second!, replayed.Second!),
      }
    ) {
      float speed = RunningSpeed(l);
      double air = Offered(l);
      Assert.True(speed > 0.05f && air > 0.0);
      Assert.Equal(speed, RunningSpeed(r), 0.05f * speed);
      Assert.Equal(air, Offered(r), 0.05 * air);
    }
  }
}
