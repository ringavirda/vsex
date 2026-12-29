using System;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A fastener bench's hot work on a real run behind the 2-to-1 belt: what the belt carries, standing torque of
/// the bench's side included.</summary>
public class FastenerBenchBeltTests {
  private const string HeadingRod = "iiex:headingrod";
  private const string SmallSquare = "iiex:smallsquare";
  private const string BoltBlank = "iiex:boltblank";

  // Cells of the recorded line on the bench's side besides the driven shaft, which stands for itself: four mains and
  // the bevel, the main and the port cell into the bench, all main cells at ShaftStandingNm.
  private const int ShaftCellsBesideBench = 7;

  private static readonly BlockPos Driving = new(10, 10, 10);
  private static readonly BlockPos Driven = new(13, 10, 10);
  private static readonly BlockPos BenchAt = new(0, 1, 0);

  // The wheel and flywheel end of the line: a drive that falls to nothing at 4.1 rad/s, the normal flywheel's friction.
  private sealed class Line
    : BlockEntityCastIronShaft,
      IMpEnergyProducer,
      IMpEnergyStorage,
      IMpEnergyConsumer {
    float IMpEnergyStorage.Inertia => 10300f;

    float IMpEnergyConsumer.StandingNm => IiexValues.FlywheelStandingNormalNm;

    float IMpEnergyConsumer.LoadTorque(float speed) => 0f;

    public float DriveTorque(float speed) =>
      MathF.Max(0f, 2400f * (1f - speed / 4.1f));

    public float DriveSlope(float speed) => speed < 4.1f ? -2400f / 4.1f : 0f;
  }

  // The bench's end of the belt: the bench's load, and the standing of every cell of its side.
  private sealed class BenchSide(BlockEntityFastenerBench bench)
    : BlockEntityCastIronShaft,
      IMpEnergyConsumer {
    public float Load { get; private set; }

    float IMpEnergyConsumer.StandingNm =>
      ShaftCellsBesideBench * IiexValues.ShaftStandingNm
      + IiexValues.BenchStandingNm;

    float IMpEnergyConsumer.LoadTorque(float speed) =>
      Load = bench.LoadTorque(speed);
  }

  private sealed class NorthSouthBench : BlockFastenerBench;

  private static ItemStack Die(
    TestWorld world,
    string code,
    string wildcard,
    string variant
  ) {
    var json = (JObject)
      BenchDieItemDefinitions
        .Definitions("iiex")
        .Single(d => d.ToJson()["code"]!.ToString() == code)
        .ToJson();
    Item item = world.RegisterItem($"iiex:{code}-{variant}");
    if (json["attributesByType"]?[wildcard] is { } attributes)
      item.Attributes = new JsonObject(attributes);
    return new ItemStack(item);
  }

  // The most the belt asked of the driving shaft (N*m) over the strokes of one hot piece, and whether the belt slipped.
  private static (float PeakNm, bool Slipped, float DieNm) HotRun(
    string machine,
    string dieCode,
    string variant,
    string blank
  ) {
    var rig = new ItemBeltTests.Rig();
    var world = rig.World;
    foreach (
      string code in new[]
      {
        HeadingRod,
        SmallSquare,
        BoltBlank,
        "iiex:rivet",
        "iiex:bolt",
      }
    )
      world.RegisterItem(code);
    Block block = TestBlocks.Configure(
      new NorthSouthBench { Attributes = ShippedAttributes.Bench(machine) },
      $"iiex:forming-{machine}-{(machine == BlockFastenerBench.Riveter ? "w" : "s")}",
      2,
      ("type", machine),
      ("orientation", (machine == BlockFastenerBench.Riveter ? "w" : "s"))
    );
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(BenchAt, block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    var side = new BenchSide(bench);
    rig.Place(Driving, 2, be: new Line());
    var far = rig.Place(Driven, 1, be: side);
    rig.Click(Driving, rig.Stack());
    rig.Click(Driven);

    float strikeFrame = BenchDrive.StrikeFrame(machine) ?? 0f;
    double angle =
      strikeFrame
      / BenchDrive.ClipFrames
      * (machine == BlockFastenerBench.NailCutter ? 2d : 4d)
      * Math.PI;
    MpRunSeed.TurnBench(world, BenchAt, 1f, 0f, angle: angle);
    Assert.True(
      bench.TryFitDie(Die(world, dieCode, $"*-{variant}", variant), out _)
    );
    var piece = new ItemStack(world.GetItem(new AssetLocation(blank))!);
    piece.Collectible.SetTemperature(world.World, piece, 1100f);
    Assert.True(bench.TryPress(piece).Accepted);

    float peak = 0f;
    float die = 0f;
    bool slipped = false;
    for (int i = 0; i < 160 && (i < 40 || bench.IsStroking); i++) {
      rig.Tick(Driving, 1, 0.25f);
      MpRunSeed.TurnBench(
        world,
        BenchAt,
        MathF.Abs(rig.SpeedAt(Driven)),
        0f,
        angle: angle
      );
      bench.AdvanceStroke(0.25f);
      far.Pulley.WatchBelt();
      var run = (MpShaftNetwork)world.NetworkAt(Driven)!;
      peak = MathF.Max(peak, run.CarriedNm(Driven) * 2f);
      die = MathF.Max(die, side.Load * 2f);
      slipped |= run.DemandNm(Driving) > 0f;
    }
    Assert.True(side.Load > 0f || peak > 0f, "the bench drew nothing");
    return (peak, slipped, die);
  }

  // Fails when a hot heading or the thread, with the standing of the bench's side, asks the 2-to-1 belt more than it
  // grips (mutants: BenchHotFlowStress 500, BenchHotStrength 1,000).
  [Theory]
  [InlineData(BlockFastenerBench.Riveter, "die", "rivet", HeadingRod)]
  [InlineData(BlockFastenerBench.Riveter, "die", "bolt", SmallSquare)]
  [InlineData(BlockFastenerBench.BoltCutter, "threaddie", "iron", BoltBlank)]
  public void A_hot_heading_runs_on_the_two_to_one_belt(
    string machine,
    string dieCode,
    string variant,
    string blank
  ) {
    var (peak, slipped, die) = HotRun(machine, dieCode, variant, blank);

    Assert.False(
      slipped,
      $"{variant}: the belt slipped; the run asked {peak:0} N*m, the die {die:0}"
    );
    Assert.True(
      peak < MpBeltWear.CapNm(2, 1),
      $"{variant} asks {peak:0} N*m of the driving shaft; the belt grips {MpBeltWear.CapNm(2, 1):0}"
    );
  }
}
