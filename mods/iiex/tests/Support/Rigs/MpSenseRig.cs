using System;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A real "mpshaft" run from a machine's node out along one face: <c>junctions</c> straight cells that each reverse the
/// drawn sense across their far face, then a producer. What a client draws is read back as the client computes it,
/// from the ratio the run named the cell with and the run's angle.
/// </summary>
internal sealed class MpSenseRig {
  private const float StallNm = 50_000f;
  private const float FreeRadS = 2f;
  private const float Dt = 0.2f;

  private static int _ids = 31000;

  private class Cell : BlockEntity, IMpEnergyStorage {
    public float Inertia => 1f;
  }

  private sealed class Producer(int sense)
    : Cell,
      IMpEnergyProducer,
      IMpEnergyConsumer {
    public float BrakeNm;

    public bool Driven = true;

    public float DriveTorque(float speed) =>
      Driven ? MathF.Max(0f, StallNm * (1f - MathF.Abs(speed) / FreeRadS)) : 0f;

    public float DriveSlope(float speed) =>
      Driven && MathF.Abs(speed) < FreeRadS ? -StallNm / FreeRadS : 0f;

    public int Sense = sense;

    public int DriveSense => Sense;

    public float LoadTorque(float speed) => BrakeNm;
  }

  private sealed class Junction(BlockFacing far) : Cell, IMpEnergySense {
    public int SenseAt(byte slot, BlockFacing face) => face == far ? -1 : 1;
  }

  private sealed class Member : BEBehaviorNetworkMember {
    public Member(BlockEntity be, BlockFacing face)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [face, face.Opposite];
    }
  }

  private readonly TestWorld _world;
  private readonly BlockPos _node;
  private readonly Producer _producer;

  private MpSenseRig(TestWorld world, BlockPos node, Producer producer) {
    _world = world;
    _node = node;
    _producer = producer;
  }

  /// <summary>Lays the line and joins it to <paramref name="node"/>, which must be a cell of the machine already
  /// placed in <paramref name="world"/> with an "mpshaft" membership.</summary>
  /// <param name="world">A world with the "mpshaft" network registered.</param>
  /// <param name="node">The machine's node cell.</param>
  /// <param name="nodeMember">The membership at <paramref name="node"/>; its connectors become <paramref name="face"/>.</param>
  /// <param name="face">The horizontal face of the node the line leaves by.</param>
  /// <param name="junctions">Reversing junctions between the node and the producer.</param>
  /// <param name="driveSense">+1 or -1, the sense the producer drives its node in.</param>
  public static MpSenseRig Lay(
    TestWorld world,
    BlockPos node,
    BEBehaviorNetworkMember nodeMember,
    BlockFacing face,
    int junctions,
    int driveSense
  ) {
    nodeMember.Connectors = [face];
    for (int k = 1; k <= junctions; k++)
      Put(world, node.AddCopy(face, k), new Junction(face), face);
    var producer = new Producer(driveSense);
    Put(world, node.AddCopy(face, junctions + 1), producer, face);
    world.AddNode(node, "mpshaft");
    return new MpSenseRig(world, node, producer);
  }

  private static void Put(
    TestWorld world,
    BlockPos pos,
    BlockEntity be,
    BlockFacing face
  ) {
    be.Behaviors.Add(new Member(be, face));
    be.Behaviors.Add(new BEBehaviorTurningParts(be));
    int id = _ids++;
    world.Place(
      pos,
      TestBlocks.Configure(new Block(), $"test:senserig{id}", id),
      be
    );
    world.Initialize(be);
  }

  private MpShaftNetwork Net => (MpShaftNetwork)_world.NetworkAt(_node)!;

  /// <summary>Steps the run's network <paramref name="times"/> times of 0.2 s.</summary>
  public void Tick(int times = 1) {
    for (int i = 0; i < times; i++)
      Net.OnTick(_world.Accessor, Dt, _world.Networks);
  }

  /// <summary>Cuts the producer's drive and brakes the run at <paramref name="brakeNm"/> N*m.</summary>
  public void Stop(float brakeNm) {
    _producer.Driven = false;
    _producer.BrakeNm = brakeNm;
  }

  /// <summary>Turns the producer's drive to the other sense.</summary>
  public void Reverse() => _producer.Sense = -_producer.Sense;

  /// <summary>The solved speed at the node, rad/s, signed.</summary>
  public float NodeSpeed() {
    MpShaftStore store = Net.Store;
    return store.NodeSpeed(store.IndexOf(NodeKey.Centre(_node)));
  }

  /// <summary>The angle the client draws the node's slot 0 at: the run anchor's angle times the ratio the cell was
  /// given by <c>SetRun</c>, signed and unwrapped.</summary>
  /// <param name="machine">The block entity holding the node's turning parts.</param>
  public double ClientAngle(BlockEntity machine) {
    var tree = new TreeAttribute();
    machine.ToTreeAttributes(tree);
    ITreeAttribute run = ((ITreeAttribute)tree["turnRun"]).GetTreeAttribute(
      "s0"
    );
    var anchor = new NodeKey(
      SavedOffset.Read(run, "off", machine.Pos)!,
      (byte)run.GetInt("sl")
    );
    MpShaftStore store = Net.Store;
    return store.Angle(store.GroupOf(store.IndexOf(anchor)))
      * run.GetFloat("r");
  }
}
