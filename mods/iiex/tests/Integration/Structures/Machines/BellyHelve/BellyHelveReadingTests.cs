using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a shaft segment beside the belly helve's cam load shows the player: the torque readings written while
/// the run turns steadily.</summary>
public class BellyHelveReadingTests {
  private const float StepS = BlockEntityBellyHelve.NetworkStepS;

  private abstract class Run : BlockEntity, IMpEnergySegment, IMpEnergyStorage {
    public MpShaftSize Size => MpShaftSize.Main;

    public float RatingNm => 5000f;

    public virtual float StandingNm => 0f;

    public float StiffnessNmPerRad => 1f;

    public float Strain { get; set; }

    public virtual float Inertia => 1e5f;

    public List<float> Written { get; } = [];

    public void StoreReading(MpSegmentReading reading) =>
      Written.Add(reading.TorqueNm);
  }

  private sealed class Drive : Run, IMpEnergyProducer {
    public float TorqueNm { get; set; }

    public float DriveTorque(float speed) => TorqueNm;
  }

  private sealed class Cams : Run, IMpEnergyReadingLoad {
    private static readonly MpCamLoad Load = new(
      BlockEntityBellyHelve.BlowEnergyJ,
      BlockEntityBellyHelve.Cams,
      BlockEntityBellyHelve.LiftArc
    );

    public float PhaseRad { get; set; } = MathF.PI / 2f;

    float IMpEnergyConsumer.StandingNm =>
      BlockEntityBellyHelve.StandingTorqueNm;

    public override float Inertia => 50f;

    public float LoadTorque(float speed) =>
      Load.StepTorque(PhaseRad, speed, StepS);

    public float ReadingTorqueNm =>
      Load.LiftTorque + BlockEntityBellyHelve.StandingTorqueNm;

    public static float MeanNm => Load.MeanTorque();

    public static float LiftNm => Load.LiftTorque;
  }

  /// <summary>Turns a run at <paramref name="speed"/> for <paramref name="seconds"/> under the helve's cams and returns
  /// each step's last written torque from the end of the first window on, with the time of each step.</summary>
  internal static List<(float TimeS, float ShownNm)> Turn(
    float speed,
    float seconds
  ) {
    var world = new TestWorld();
    var drive = new Drive {
      TorqueNm = Cams.MeanNm + BlockEntityBellyHelve.StandingTorqueNm,
    };
    var cams = new Cams();
    var net = new MpShaftNetwork(world.Networks);
    int id = 1;
    var keys = new List<NodeKey>();
    foreach (
      (BlockPos pos, BlockEntity be) in new (BlockPos, BlockEntity)[]
      {
        (new BlockPos(0, 0, 0), drive),
        (new BlockPos(1, 0, 0), cams),
      }
    ) {
      world.Place(
        pos,
        TestBlocks.Configure(new Block(), $"test:mpshaft{id}", id),
        be
      );
      net.Nodes.Add(pos);
      net.NodeKeys.Add(NodeKey.Centre(pos));
      keys.Add(NodeKey.Centre(pos));
      id++;
    }
    int group = net.Store.AddGroup(speed);
    net.Store.AddNode(keys[0], group, drive.Inertia, 0f);
    net.Store.AddNode(keys[1], group, cams.Inertia, 0f);
    net.OnTick(world.Accessor, StepS, world.Networks);
    Assert.True(
      net.Store.TryAddEdge(
        net.Store.IndexOf(keys[0]),
        net.Store.IndexOf(keys[1]),
        1f,
        1
      )
    );

    var shown = new List<(float, float)>();
    for (int i = 1; i * StepS <= seconds; i++) {
      net.OnTick(world.Accessor, StepS, world.Networks);
      cams.PhaseRad = (float)(
        (cams.PhaseRad + net.Store.Speed(0) * StepS) % (2 * Math.PI)
      );
      if (cams.Written.Count > 0 && i * StepS > 3f)
        shown.Add((i * StepS, cams.Written[^1]));
    }
    return shown;
  }

  // Fails when the network gates the cam's sampled torque instead of the lift torque it declares: at 33 rpm the 0.2 s
  // step aliases against the three lifts and the 3 s peaks differ by up to a fifth.
  [Theory]
  [InlineData(1f)]
  [InlineData(33f * MathF.Tau / 60f)]
  public void The_cam_load_reads_its_lift_torque_steady_at_any_speed(
    float speed
  ) {
    float lift = Cams.LiftNm + BlockEntityBellyHelve.StandingTorqueNm;
    var shown = Turn(speed, 20f);

    Assert.True(shown[^1].TimeS - shown[0].TimeS >= 15f);
    Assert.All(
      shown,
      s => Assert.InRange(s.ShownNm, 0.99f * lift, 1.01f * lift)
    );
  }
}
