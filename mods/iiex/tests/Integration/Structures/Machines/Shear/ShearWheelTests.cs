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
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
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

  private static JobRegistry WholeItemRegistry() =>
    Holding(StockCode, ProductCode, 2);

  private static StockForm Probe(float width, float thickness) =>
    new("shearprobe", width, thickness, width, 20f, 0f);

  // Fails when the cut's energy leaves out the depth term, the cold multiplier or the section.
  [Theory]
  [InlineData(3.49f, 0.25f, HotC, 2_290f)]
  [InlineData(2f, 0.5f, HotC, 5_250f)]
  [InlineData(1f, 1f, HotC, 10_500f)]
  [InlineData(3.49f, 0.25f, ColdC, 4_581f)]
  [InlineData(2f, 0.5f, ColdC, 10_500f)]
  [InlineData(1f, 1f, ColdC, 21_000f)]
  [InlineData(1.25f, 1.25f, HotC, 20_508f)]
  [InlineData(1.25f, 1.25f, ColdC, 41_016f)]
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
    float flywheel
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

    var shear = new TestShear(WholeItemRegistry());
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

  // The cut on the wheel, fed at the run's idle with the loose wheel at `phase` when one is given; Done once the lever
  // is down again.
  private static (float Idle, float Least, bool Done, double WorkJ) CutOnWheel(
    TestWorld world,
    BlockEntityShear shear,
    ItemStack piece,
    double? phase = null
  ) {
    var wheelNet = (MpShaftNetwork)world.NetworkAt(ShearAt.AddCopy(0, 0, -5))!;
    for (int i = 0; i < 3000; i++)
      wheelNet.OnTick(world.Accessor, 0.2f, world.Networks);
    float idle = SpeedAt(world, ShearAt);

    if (phase is { } wheel) {
      Jump(
        world,
        (wheel - shear.Wheel) * BlockEntityShear.CrankRatio,
        ShearAt.AddCopy(0, 0, -5),
        ShearAt
      );
      Assert.Equal(wheel, shear.Wheel, 0.001);
    }
    Assert.True(shear.TryCrop(piece).Accepted);
    float least = idle;
    double work = 0d;
    double turned = TurnedAt(world);
    // The run steps every 200 ms and the stroke every 250 ms, as the server's clocks do.
    for (int i = 1; i < 4000 && shear.IsStroking; i++) {
      if (i % 4 == 0) {
        float load = shear.LoadTorque(SpeedAt(world, ShearAt));
        wheelNet.OnTick(world.Accessor, 0.2f, world.Networks);
        double now = TurnedAt(world);
        work += load * System.Math.Abs(now - turned);
        turned = now;
      }
      if (i % 5 == 0)
        shear.AdvanceStroke(0.25f);
      least = System.MathF.Min(least, SpeedAt(world, ShearAt));
    }
    return (idle, least, !shear.IsStroking, work);
  }

  private static (float Idle, float Least, bool Done, double WorkJ) Cut(
    float flywheel,
    StockForm form,
    float thickness,
    float tempC,
    double? phase = null
  ) {
    Tests.Stock.Register(form);
    try {
      (TestWorld world, BlockEntityShear shear) = OnWheel(flywheel);
      using (world) {
        shear.TryFitBlades(Blades(world, 1), out _);
        return CutOnWheel(
          world,
          shear,
          Piece(world, form, thickness, tempC),
          phase
        );
      }
    } finally {
      Tests.Stock.Unregister(form.Name);
    }
  }

  // Fails when the strength is so high a wheel with no flywheel stops in a cold cut (mutant: ShearHotStrength 40,000),
  // or a cold cut costs no more than a hot one (mutant: the cold factor at 1).
  [Theory]
  [InlineData(1f)]
  [InlineData(1.25f)]
  public void A_bare_wheel_makes_every_cut_hot_and_cold(float side) {
    StockForm piece = Probe(side, side);

    var hot = Cut(0f, piece, side, HotC);
    var cold = Cut(0f, piece, side, ColdC);

    Assert.True(hot.Done, $"{hot}");
    Assert.True(cold.Done, $"{cold}");
    Assert.True(cold.Least > 0.5f * cold.Idle, $"{cold}");
    Assert.True(cold.Least < hot.Least - 0.1f, $"{cold} against {hot}");
  }

  // Fails when what a stroke asks of the run hangs on the wheel's place at the feed (mutants: the load counted from the
  // last stroke tick's place; the load looking a stroke tick ahead).
  [Theory]
  [InlineData(false, HotC, 20_508f)]
  [InlineData(false, ColdC, 41_016f)]
  [InlineData(true, HotC, 20_508f)]
  [InlineData(true, ColdC, 41_016f)]
  public void A_pile_fed_at_idle_costs_the_same_at_every_phase_of_the_wheel(
    bool flywheel,
    float tempC,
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
        phase: (i + 0.37) * System.Math.Tau / 12
      );

      Assert.True(cut.Done, $"phase {i}: {cut}");
      Assert.True(
        System.Math.Abs(cut.WorkJ - joules) <= 0.01f * joules,
        $"phase {i}: {cut}"
      );
    }
  }

  #endregion
}
