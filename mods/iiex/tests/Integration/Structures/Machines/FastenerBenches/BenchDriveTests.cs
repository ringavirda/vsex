using System;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drive groups of the three fastener benches turn with the run node, in a clip of their own.</summary>
public class BenchDriveTests {
  private static readonly string[] Benches =
  [
    BlockFastenerBench.NailCutter,
    BlockFastenerBench.BoltCutter,
    BlockFastenerBench.Riveter,
  ];

  private static string ShapeOf(string machine) =>
    machine == BlockFastenerBench.NailCutter ? "nailcutter"
    : machine == BlockFastenerBench.BoltCutter ? "boltcutter"
    : "riveter";

  private static string[] DriveGroups(string machine) =>
    machine == BlockFastenerBench.NailCutter ? ["Shaft"]
    : machine == BlockFastenerBench.BoltCutter
      ? ["PortShaft", "DieSpindle", "TapSpindle", "ThreadDie", "ThreadTap"]
    : ["Shaft1", "Shaft3"];

  private static JObject Shape(string machine) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          ShapeOf(machine) + ".json"
        )
      )
    );

  private static BlockEntityFastenerBench Bench(string machine, int rotateY) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    Block block = TestBlocks.Configure(
      new BlockFastenerBench { Attributes = ShippedAttributes.Bench(machine) },
      $"iiex:forming-{machine}-{(machine == BlockFastenerBench.Riveter ? "w" : "s")}",
      1,
      ("type", machine),
      ("orientation", (machine == BlockFastenerBench.Riveter ? "w" : "s"))
    );
    block.Shape = new CompositeShape { rotateY = rotateY };
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(new BlockPos(0, 1, 0), block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    return bench;
  }

  private static float StrokeRad(string machine) =>
    machine == BlockFastenerBench.NailCutter ? 2f * MathF.PI : 4f * MathF.PI;

  // Fails when one rotation's sign is flipped, or the table is not the one the drawn shaft and port give (mutant:
  // the rotateY 270 row negated).
  [Theory]
  [InlineData("nailcutter", 0, 1f)]
  [InlineData("nailcutter", 90, -1f)]
  [InlineData("nailcutter", 180, -1f)]
  [InlineData("nailcutter", 270, 1f)]
  [InlineData("boltcutter", 0, 1f)]
  [InlineData("boltcutter", 90, 1f)]
  [InlineData("boltcutter", 180, -1f)]
  [InlineData("boltcutter", 270, -1f)]
  [InlineData("riveter", 0, 1f)]
  [InlineData("riveter", 90, 1f)]
  [InlineData("riveter", 180, -1f)]
  [InlineData("riveter", 270, -1f)]
  public void Sign_follows_the_drawn_port_at_each_rotation(
    string machine,
    int rotateY,
    float expected
  ) {
    Assert.Equal(expected, BenchDrive.Sign(machine, rotateY));
  }

  // Fails when the table departs from the drawn shaft: its keyed axis, turned by the block, against the
  // +x or +z the run's line runs positive along.
  [Theory]
  [InlineData("nailcutter", 0)]
  [InlineData("nailcutter", 90)]
  [InlineData("nailcutter", 180)]
  [InlineData("nailcutter", 270)]
  [InlineData("boltcutter", 0)]
  [InlineData("boltcutter", 90)]
  [InlineData("boltcutter", 180)]
  [InlineData("boltcutter", 270)]
  [InlineData("riveter", 0)]
  [InlineData("riveter", 90)]
  [InlineData("riveter", 180)]
  [InlineData("riveter", 270)]
  public void Sign_matches_the_shaft_the_shape_draws(
    string machine,
    int rotateY
  ) {
    JObject shape = Shape(machine);
    JToken? group = null;
    void Find(JToken elements) {
      foreach (JToken e in elements) {
        if ((string?)e["name"] == DriveGroups(machine)[0])
          group = e;
        Find(e["children"] ?? new JArray());
      }
    }
    Find(shape["elements"]!);
    double own = ((double?)group!["rotationY"] ?? 0d) * Math.PI / 180d;
    double r = rotateY * Math.PI / 180d;
    (double x, double z) axis = (Math.Sin(own), Math.Cos(own));
    (double x, double z) world = (
      axis.x * Math.Cos(r) + axis.z * Math.Sin(r),
      -axis.x * Math.Sin(r) + axis.z * Math.Cos(r)
    );
    double along = Math.Abs(world.x) > 0.5 ? world.x : world.z;

    Assert.Equal(Math.Sign(along), BenchDrive.Sign(machine, rotateY));
  }

  // Fails when the drawn lip leaves the neighbour shaft's angle, on a bench that has seen only the present angle
  // as a reload has (mutant: StepDrive accumulates the delta from the last angle it saw).
  [Fact]
  public void Drive_frame_draws_the_lip_at_the_neighbour_shafts_angle_on_every_rotation() {
    foreach (string machine in Benches)
      foreach (int rotateY in new[] { 0, 90, 180, 270 })
        foreach (double node in new[] { 0.0, 0.7, -1.3, 3.0, 7.9, -13.0 }) {
          BlockEntityFastenerBench bench = Bench(machine, rotateY);
          double shaft = DrawnSign(machine, rotateY) * node;

          bench.StepDrive(node);

          double lip =
            bench.DriveFrame / BenchDrive.ClipFrames * StrokeRad(machine);
          double gap = (lip - shaft) % (2 * Math.PI);
          Assert.InRange(
            Math.Min(Math.Abs(gap), 2 * Math.PI - Math.Abs(gap)),
            0d,
            0.001d
          );
        }
  }

  // Fails when the frame depends on the angles the bench saw before (mutant: StepDrive adds the delta from the
  // last angle it saw).
  [Fact]
  public void Drive_frame_is_the_same_by_a_walk_to_the_angle_and_by_a_jump() {
    foreach (string machine in Benches) {
      BlockEntityFastenerBench walked = Bench(machine, 90);
      BlockEntityFastenerBench jumped = Bench(machine, 90);
      foreach (double node in new[] { 0.2, 1.0, 5.0, 2.0, -3.0, 9.5 })
        walked.StepDrive(node);

      jumped.StepDrive(9.5);

      Assert.Equal(jumped.DriveFrame, walked.DriveFrame, 3);
    }
  }

  private static float DrawnSign(string machine, int rotateY) =>
    machine == BlockFastenerBench.NailCutter
      ? rotateY is 0 or 270
        ? 1f
        : -1f
      : rotateY is 0 or 90
        ? 1f
        : -1f;

  private static float GameMathMod(float frame) =>
    (frame % BenchDrive.ClipFrames + BenchDrive.ClipFrames)
    % BenchDrive.ClipFrames;

  private static string[] Linkage(string machine) =>
    machine == BlockFastenerBench.NailCutter
      ?
      [
        "Leaver",
        "TransmissionRod",
        "CutterRod",
        "Cutter",
        "RamLever",
        "RamLinkUp",
        "RamLinkDown",
        "HeadingRam",
        "ToggleLever",
        "ToggleLink",
        "GripLink",
        "GripSlide",
        "JawSlide",
      ]
    : machine == BlockFastenerBench.Riveter
      ?
      [
        "TopLever",
        "HeaderRam",
        "HeaderLinkN",
        "HeaderLinkS",
        "RiviterTopDie",
        "BoltTopDie",
        "ToggleRod",
        "ToggleLever",
        "ToggleLink",
        "GripSlide",
        "RiviterDieGrip",
        "BoltDieGrip",
        "Ejector",
        "PieceInWork",
      ]
    : [];

  private static string[] KeyedIn(string machine, string code) =>
    [
      .. Shape(machine)["animations"]!.Single(c => (string?)c["code"] == code)[
        "keyframes"
      ]!
        .SelectMany(k => ((JObject)k["elements"]!).Properties())
        .Select(p => p.Name)
        .Distinct(),
    ];

  // Fails when a linkage part is keyed in cycle and not in drive, or a drive group keeps a key in cycle or idle
  // (mutant: the TransmissionRod keys moved from drive to cycle).
  [Theory]
  [InlineData("nailcutter")]
  [InlineData("boltcutter")]
  [InlineData("riveter")]
  public void Drive_keys_the_shafts_and_the_linkage_and_cycle_the_work(
    string machine
  ) {
    string[] drive = [.. DriveGroups(machine), .. Linkage(machine)];
    string[] cycle = KeyedIn(machine, "cycle");

    Assert.Empty(cycle.Intersect(drive));
    Assert.Empty(KeyedIn(machine, "idle"));
    Assert.Equal(
      drive.Distinct().Order(),
      KeyedIn(machine, BenchDrive.Clip).Order()
    );
    if (machine == BlockFastenerBench.BoltCutter)
      Assert.NotEmpty(cycle);
    else if (machine == BlockFastenerBench.NailCutter)
      Assert.Equal(
        ["NailPlate", "NailPlate1", "NailPlate2", "NailPlate3"],
        cycle.Order()
      );
    else
      Assert.Empty(cycle);
  }

  // Fails when the strike is not where the node's angle puts the drive clip on the strike frame, in either sense
  // (mutant: StrikeDistance reads the phase as sign * angle with the sense dropped).
  [Theory]
  [InlineData("nailcutter", 0, 1f, 0.0)]
  [InlineData("nailcutter", 90, -1f, 2.3)]
  [InlineData("nailcutter", 180, 1f, -4.1)]
  [InlineData("riveter", 0, 1f, 5.5)]
  [InlineData("riveter", 90, -1f, -0.4)]
  [InlineData("riveter", 270, -1f, 9.9)]
  [InlineData("riveter", 180, 1f, 3.0)]
  public void The_strike_distance_turns_the_node_onto_the_strike_frame(
    string machine,
    int rotateY,
    float senseSign,
    double node
  ) {
    float sign = BenchDrive.Sign(machine, rotateY);
    float strike = BenchDrive.StrikeFrame(machine)!.Value;

    float distance = BenchDrive.StrikeDistance(
      node,
      sign,
      senseSign,
      StrokeRad(machine),
      strike
    );

    Assert.InRange(distance, 1e-4f, StrokeRad(machine));
    double frame = BenchDrive.Frame(
      node + senseSign * distance,
      sign,
      StrokeRad(machine)
    );
    double gap = Math.Abs(frame - strike);
    Assert.InRange(Math.Min(gap, BenchDrive.ClipFrames - gap), 0d, 0.01d);
  }

  // Fails when a node standing on the strike goes at once (mutant: a distance of 0 is returned as 0).
  [Fact]
  public void A_node_on_the_strike_has_a_whole_stroke_to_go() {
    float stroke = StrokeRad(BlockFastenerBench.NailCutter);
    double onStrike = 44.0 / 60.0 * stroke;

    Assert.Equal(
      stroke,
      BenchDrive.StrikeDistance(onStrike, 1f, 1f, stroke, 44f),
      3
    );
  }

  // Fails when the bolt cutter strikes, or the nail cutter and riveter share a frame (mutant: the riveter's
  // frame set to 44).
  [Fact]
  public void The_strike_frames_are_the_drawn_ones() {
    Assert.Equal(44f, BenchDrive.StrikeFrame(BlockFastenerBench.NailCutter));
    Assert.Equal(17f, BenchDrive.StrikeFrame(BlockFastenerBench.Riveter));
    Assert.Null(BenchDrive.StrikeFrame(BlockFastenerBench.BoltCutter));
  }
}
