using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's cut energy, and the cut on the normal breast wheel through the disengaging coupling.</summary>
public partial class ShearStationTests {
  #region The cut's energy

  private const float HotC = 1100f;
  private const float ColdC = 20f;

  private static ItemStack Piece(
    TestWorld world,
    StockForm form,
    float thickness,
    float tempC
  ) {
    var stack = new ItemStack(world.GetItem(new AssetLocation(StockCode))!);
    new WorkPiece(form, thickness, 0f, "grooved").ToStack(stack);
    stack.Collectible.SetTemperature(world.World, stack, tempC);
    return stack;
  }

  private static JobRegistry WholeItemRegistry(int strokes = 1) =>
    Holding(StockCode, ProductCode, 2, strokes: strokes);

  private static StockForm Probe(float width, float thickness) =>
    new("shearprobe", width, thickness, width, 20f, 0f);

  // Fails when the cut's energy leaves out the depth term, the cold multiplier or the section.
  [Theory]
  [InlineData(3.49f, 0.25f, HotC, 8_725f)]
  [InlineData(2f, 0.5f, HotC, 20_000f)]
  [InlineData(1f, 1f, HotC, 40_000f)]
  [InlineData(3.49f, 0.25f, ColdC, 17_450f)]
  [InlineData(2f, 0.5f, ColdC, 40_000f)]
  [InlineData(1f, 1f, ColdC, 80_000f)]
  public void A_cut_is_strength_times_section_times_depth(
    float width,
    float thickness,
    float tempC,
    float joules
  ) {
    StockForm probe = Probe(width, thickness);
    Tests.Stock.Register(probe);
    try {
      (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
        WholeItemRegistry()
      );
      shear.TryFitBlades(Blades(world, 1), out _);
      Turning(world, pos);

      Assert.True(
        shear.TryCrop(Piece(world, probe, thickness, tempC)).Accepted
      );

      Assert.Equal(joules, shear.CutEnergyJ, joules * 0.02f);
    } finally {
      Tests.Stock.Unregister(probe.Name);
    }
  }

  #endregion

  #region On the normal wheel

  // The normal breast wheel's drive law at the port: constant power to one and a half times the rated speed, then
  // falling to nothing at twice it, and nowhere above the torque of buckets two-thirds full.
  private sealed class WheelShaft
    : BlockEntityCastIronShaft,
      IMpEnergyProducer,
      IMpEnergyStorage,
      IMpEnergyConsumer {
    public const float PowerW = 11023f;
    public const float StallNm = 4921f;
    public const float RatedRadS = 2.24f;
    public const float PortInertia = 5874f;
    public const float PortStandingNm = 432f;

    public float DriveTorque(float speed) =>
      speed <= 0f ? StallNm : System.Math.Min(StallNm, WaterTorque(speed));

    private static float WaterTorque(float speed) {
      if (speed <= 1.5f * RatedRadS)
        return PowerW / speed;
      if (speed < 2f * RatedRadS)
        return PowerW
          / (1.5f * RatedRadS)
          * (2f * RatedRadS - speed)
          / (0.5f * RatedRadS);
      return 0f;
    }

    public float DriveSlope(float speed) =>
      speed <= 0f || WaterTorque(speed) >= StallNm ? 0f
      : speed <= 1.5f * RatedRadS ? -PowerW / (speed * speed)
      : speed < 2f * RatedRadS
        ? -PowerW / (1.5f * RatedRadS) / (0.5f * RatedRadS)
      : 0f;

    float IMpEnergyStorage.Inertia => IiexValues.ShaftInertia + PortInertia;

    float IMpEnergyConsumer.LoadTorque(float speed) => 0f;

    float IMpEnergyConsumer.StandingNm => PortStandingNm;
  }

  private sealed class FlywheelShaft(float inertia, float standingNm)
    : BlockEntityCastIronShaft,
      IMpEnergyStorage,
      IMpEnergyConsumer {
    float IMpEnergyStorage.Inertia => IiexValues.ShaftInertia + inertia;

    float IMpEnergyConsumer.LoadTorque(float speed) => 0f;

    float IMpEnergyConsumer.StandingNm => standingNm;
  }

  private static readonly BlockPos ShearAt = new(0, 1, 0);

  // Line north to south: wheel, coupling, three main cells (the last under a flywheel of `flywheel` kg m^2 when it is
  // above 0), a main against the shear's north face and the shear on its principal.
  private static (TestWorld World, BlockEntityShear Shear) OnWheel(
    float flywheel,
    int strokes = 1
  ) {
    TestLang.Init();
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    world.RegisterItem(StockCode);
    world.RegisterItem(ProductCode);

    ExBlockDef coupling = BlockDisengagingCoupling.Definitions("iiex").Single();
    ExBlockDef filler = ExDefinitions
      .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
      .Single();
    foreach (var variant in DefinitionCodes.Expand(filler))
      world.DefineBlock(filler, variant);
    Block couplingBlock = null!;
    foreach (var variant in DefinitionCodes.Expand(coupling)) {
      Block defined = world.DefineBlock(coupling, variant);
      if (variant.Code.EndsWith("-disengagingcoupling-n-drawn"))
        couplingBlock = defined;
    }

    BlockPos couplingAt = ShearAt.AddCopy(0, 0, -4);
    world.Accessor.SetBlock(couplingBlock.Id, couplingAt);
    var couplingBe = (BlockEntityDisengagingCoupling)
      world.GetBlockEntity(couplingAt)!;

    var shear = new TestShear(WholeItemRegistry(strokes));
    world.Place(ShearAt, ShearBlock(), shear);
    world.Place(couplingAt.AddCopy(0, 0, -1), ShaftBlock(), new WheelShaft());
    world.Place(
      couplingAt.AddCopy(0, 0, 1),
      ShaftBlock(),
      new FlywheelShaft(0f, 0f)
    );
    world.Place(
      couplingAt.AddCopy(0, 0, 2),
      ShaftBlock(),
      flywheel > 0f
        ? new FlywheelShaft(flywheel, IiexValues.FlywheelStandingNormalNm)
        : new FlywheelShaft(0f, 0f)
    );
    world.Place(
      ShearAt.AddCopy(0, 0, -1),
      ShaftBlock(),
      new FlywheelShaft(0f, 0f)
    );
    world.Initialize(shear);
    PlantRcc(shear, Stages - 1);
    world.Initialize(couplingBe);
    foreach (
      BlockPos pos in new[]
      {
        couplingAt.AddCopy(0, 0, -1),
        couplingAt.AddCopy(0, 0, 1),
        couplingAt.AddCopy(0, 0, 2),
        ShearAt.AddCopy(0, 0, -1),
        ShearAt,
      }
    )
      world.AddNode(pos, "mpshaft");
    return (world, shear);
  }

  // Moves the angle of every group of the runs at `at` by `rad` without turning a node, as a coupling's lock does.
  private static void Jump(TestWorld world, double rad, params BlockPos[] at) {
    foreach (
      MpShaftNetwork net in at.Select(p => (MpShaftNetwork)world.NetworkAt(p)!)
        .Distinct()
    ) {
      var turn = (double[])ReflectionHelpers.GetField(net.Store, "_turn")!;
      for (int g = 0; g < turn.Length; g++)
        turn[g] += rad;
    }
  }

  // The cut on the wheel, fed at the run's idle or, on `feedRadS` above 0, as the run comes up to that speed; the next
  // stroke of a crop with several is begun once the run is back within 5% of the speed it was fed at.
  private static (
    float Idle,
    float Least,
    bool Done,
    float WaitedS,
    double WorkJ
  ) CutOnWheel(
    TestWorld world,
    BlockEntityShear shear,
    ItemStack piece,
    float feedRadS = 0f,
    double? phase = null
  ) {
    var wheelNet = (MpShaftNetwork)world.NetworkAt(ShearAt.AddCopy(0, 0, -5))!;
    for (
      int i = 0;
      i < 3000 && (feedRadS <= 0f || SpeedAt(world, ShearAt) < feedRadS);
      i++
    )
      wheelNet.OnTick(world.Accessor, 0.2f, world.Networks);
    float idle = SpeedAt(world, ShearAt);

    if (phase is { } crank) {
      Jump(
        world,
        (crank - shear.Crank) * BlockEntityShear.CrankRatio,
        ShearAt.AddCopy(0, 0, -5),
        ShearAt
      );
      Assert.Equal(crank, shear.Crank, 0.001);
    }
    Assert.True(shear.TryCrop(piece).Accepted);
    float least = idle;
    float waited = 0f;
    double work = 0d;
    double turned = MpRun
      .Read(world.Networks, NodeKey.Centre(ShearAt))
      .TurnedRad;
    // The run steps every 200 ms and the stroke every 250 ms, as the server's clocks do.
    for (int i = 1; i < 4000 && (shear.IsStroking || shear.IsWaiting); i++) {
      if (shear.IsWaiting) {
        if (SpeedAt(world, ShearAt) >= 0.95f * idle) {
          Assert.True(shear.BeginNextStroke());
          continue;
        }
        waited += 0.05f;
      }
      if (i % 4 == 0) {
        float load = shear.LoadTorque(SpeedAt(world, ShearAt));
        wheelNet.OnTick(world.Accessor, 0.2f, world.Networks);
        double now = MpRun
          .Read(world.Networks, NodeKey.Centre(ShearAt))
          .TurnedRad;
        work += load * System.Math.Abs(now - turned);
        turned = now;
      }
      if (i % 5 == 0)
        shear.AdvanceStroke(0.25f);
      least = System.MathF.Min(least, SpeedAt(world, ShearAt));
    }
    return (idle, least, !shear.IsStroking && !shear.IsWaiting, waited, work);
  }

  private static (
    float Idle,
    float Least,
    bool Done,
    float WaitedS,
    double WorkJ
  ) Cut(
    float flywheel,
    StockForm form,
    float thickness,
    float tempC,
    int strokes = 1,
    float feedRadS = 0f,
    double? phase = null
  ) {
    Tests.Stock.Register(form);
    try {
      (TestWorld world, BlockEntityShear shear) = OnWheel(flywheel, strokes);
      using (world) {
        shear.TryFitBlades(Blades(world, 1), out _);
        return CutOnWheel(
          world,
          shear,
          Piece(world, form, thickness, tempC),
          feedRadS,
          phase
        );
      }
    } finally {
      Tests.Stock.Unregister(form.Name);
    }
  }

  // Fails when the strength is too low for the square cut to drag a bare wheel under 0.65 of its idle, or so high the
  // flywheel cannot carry it.
  [Fact]
  public void A_hot_square_cut_drags_the_bare_wheel_and_runs_on_the_flywheel() {
    StockForm square = Probe(1f, 1f);

    var bare = Cut(0f, square, 1f, HotC);
    var carried = Cut(IiexValues.FlywheelInertiaNormal, square, 1f, HotC);

    Assert.True(bare.Done);
    Assert.True(bare.Least < 0.65f * bare.Idle, $"{bare.Least} of {bare.Idle}");
    Assert.True(carried.Done);
    Assert.True(
      carried.Least > 0.5f * carried.Idle,
      $"{carried.Least} of {carried.Idle}"
    );
  }

  // Fails when a cold pile cut costs what a hot one does (mutant: the cold factor at 1), or a hot one what a cold one does
  // (the strength at 80,000): the pile's two strokes at 865 C stop when fed at 2.0 rad/s and finish when fed at 3.0.
  [Fact]
  public void A_pile_cut_in_two_strokes_stops_cold_at_two_rad_s_and_finishes_at_three() {
    StockForm pile = Probe(1.25f, 1.25f);
    float normal = IiexValues.FlywheelInertiaNormal;

    var hot = Cut(normal, pile, 1.25f, HotC, strokes: 2, feedRadS: 2f);
    var coldSlow = Cut(normal, pile, 1.25f, 865f, strokes: 2, feedRadS: 2f);
    var coldFast = Cut(normal, pile, 1.25f, 865f, strokes: 2, feedRadS: 3f);

    Assert.True(hot.Done, $"{hot}");
    Assert.True(hot.Least > 0.75f, $"{hot}");
    Assert.False(coldSlow.Done, $"{coldSlow}");
    Assert.Equal(0f, coldSlow.Least, 2);
    Assert.True(coldFast.Done, $"{coldFast}");
    Assert.True(coldFast.Least > 0.5f, $"{coldFast}");
  }

  // Fails when what a stroke asks of the run hangs on the crank's place at the feed (mutants: the load counted from the
  // last stroke tick's place; the load looking a stroke tick ahead). The energy is the pile's two strokes together.
  [Theory]
  [InlineData(false, HotC, true, 78_125f)]
  [InlineData(false, ColdC, false, 156_250f)]
  [InlineData(true, HotC, true, 78_125f)]
  [InlineData(true, ColdC, true, 156_250f)]
  public void A_pile_fed_at_idle_costs_the_same_at_every_crank_phase(
    bool flywheel,
    float tempC,
    bool cuts,
    float joules
  ) {
    StockForm pile = Probe(1.25f, 1.25f);
    float inertia = flywheel ? IiexValues.FlywheelInertiaNormal : 0f;

    for (int i = 0; i < 12; i++) {
      var cut = Cut(
        inertia,
        pile,
        1.25f,
        tempC,
        strokes: 2,
        phase: (i + 0.37) * System.Math.Tau / 12
      );

      Assert.True(cut.Done == cuts, $"phase {i}: {cut}");
      if (cuts)
        Assert.True(
          System.Math.Abs(cut.WorkJ - joules) <= 0.01f * joules,
          $"phase {i}: {cut}"
        );
    }
  }

  // Fails when the strength is high enough that the merchant crop drags the bare wheel or slips its coupling (the strength
  // at 70,000 stops the run).
  [Fact]
  public void A_hot_merchant_crop_runs_bare() {
    var bare = Cut(0f, Probe(2f, 0.5f), 0.5f, HotC);

    Assert.True(bare.Done);
    Assert.True(bare.Least > 0.5f * bare.Idle, $"{bare.Least} of {bare.Idle}");
  }

  // Fails when a cold cut costs no more than a hot one (the cold factor at 1). Whether the bare run stops before the
  // close hangs on the crank's place at the feed, so only the stop is asserted.
  [Fact]
  public void A_cold_merchant_crop_wants_the_flywheel() {
    StockForm crop = Probe(2f, 0.5f);

    var bare = Cut(0f, crop, 0.5f, ColdC);
    var carried = Cut(IiexValues.FlywheelInertiaNormal, crop, 0.5f, ColdC);

    Assert.Equal(0f, bare.Least, 2);
    Assert.True(carried.Done);
    Assert.True(carried.Least > 0.5f * carried.Idle);
  }

  // Fails when a stroke asks the whole cut (mutant: energy not divided by the strokes). The second click comes once
  // the run is back within 5% of idle: bare hot, normal cold and normal hot cut, bare cold stalls.
  [Fact]
  public void The_pile_crop_in_two_strokes_cuts_hot_bare_and_cold_on_the_normal_flywheel() {
    StockForm pile = Probe(1.25f, 1.25f);

    var hot = Cut(0f, pile, 1.25f, HotC, strokes: 2);
    var cold = Cut(
      IiexValues.FlywheelInertiaNormal,
      pile,
      1.25f,
      ColdC,
      strokes: 2
    );
    var hotNormal = Cut(
      IiexValues.FlywheelInertiaNormal,
      pile,
      1.25f,
      HotC,
      strokes: 2
    );
    var bareCold = Cut(0f, pile, 1.25f, ColdC, strokes: 2);

    Assert.True(hot.Done, $"{hot}");
    Assert.True(cold.Done, $"{cold}");
    Assert.True(hotNormal.Done, $"{hotNormal}");
    Assert.False(bareCold.Done, $"{bareCold}");
    Assert.Equal(0f, bareCold.Least, 2);
  }

  // Fails when the draw shown is the whole cut's (mutant: the energy not divided by the strokes).
  [Fact]
  public void A_stroke_of_two_draws_half_the_cuts_energy() {
    StockForm probe = Probe(1f, 1f);
    Tests.Stock.Register(probe);
    try {
      (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
        WholeItemRegistry(2)
      );
      shear.TryFitBlades(Blades(world, 1), out _);
      Turning(world, pos);

      Assert.True(shear.TryCrop(Piece(world, probe, 1f, HotC)).Accepted);

      Assert.Equal(20_000f, shear.CutEnergyJ, 400f);
    } finally {
      Tests.Stock.Unregister(probe.Name);
    }
  }

  #endregion
}
