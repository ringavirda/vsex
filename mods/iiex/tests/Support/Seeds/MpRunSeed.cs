using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>Puts the "mpshaft" run at a machine's cell at a given speed and drive, without ticking it.</summary>
internal static class MpRunSeed {
  /// <summary>Replaces the store of the run at <paramref name="pos"/> with that cell alone, turning at
  /// <paramref name="speed"/> rad/s (signed), driven by <paramref name="driveNm"/> N*m, with
  /// <paramref name="inertia"/> kg*m^2 and <paramref name="standingNm"/> N*m of standing torque, its node at
  /// <paramref name="angle"/> rad.</summary>
  public static void Turn(
    TestWorld world,
    BlockPos pos,
    float speed,
    float driveNm = 0f,
    float inertia = 10f,
    float standingNm = 0f,
    double angle = 0d
  ) {
    var net = (MpShaftNetwork)world.NetworkAt(pos)!;
    var store = new MpShaftStore();
    int node = store.AddNode(
      NodeKey.Centre(pos),
      store.AddGroup(speed, angle),
      inertia,
      standingNm
    );
    store.SetDrive(node, driveNm);
    ReflectionHelpers.SetField(net, "_store", store);
  }

  /// <summary>Steps the run at <paramref name="pos"/> by 0.2 s for <paramref name="seconds"/> and reads its speed there.</summary>
  /// <returns>Rad/s, signed.</returns>
  public static float Coast(TestWorld world, BlockPos pos, float seconds = 2f) {
    var net = (MpShaftNetwork)world.NetworkAt(pos)!;
    for (int i = 0; i < (int)(seconds / 0.2f); i++)
      net.OnTick(world.Accessor, 0.2f, world.Networks);
    return MpRun.Read(world.Networks, NodeKey.Centre(pos)).SpeedRadS;
  }

  /// <summary><see cref="Turn"/> for the fastener bench at <paramref name="pos"/>, on the cell its shaft port is on.</summary>
  public static void TurnBench(
    TestWorld world,
    BlockPos pos,
    float speed,
    float driveNm = 0f,
    float inertia = 10f,
    float standingNm = 0f,
    double angle = 0d
  ) =>
    Turn(world, PortOf(world, pos), speed, driveNm, inertia, standingNm, angle);

  /// <summary>The cell the fastener bench at <paramref name="pos"/> reads its run on; a footprint cell holding a
  /// membership on "mpshaft" is put there when the bench's port is not on its principal and none stands.</summary>
  public static BlockPos PortOf(TestWorld world, BlockPos pos) {
    if (world.Accessor.GetBlock(pos) is not BlockFastenerBench bench)
      return pos;
    BlockPos port = bench.PortCell(pos);
    if (!port.Equals(pos) && world.NetworkAt(port) == null) {
      bench.Attributes ??= new JsonObject(
        BenchDef(bench.MachineKey)["attributes"]!
      );
      FillerBehavior spec = StructureFillers
        .FootprintCells(bench, pos, ((IFillerHost)bench).StructureAngle)
        .Single(c => c.Behaviors is { Length: > 0 })
        .Behaviors![0];
      var cell = new BlockEntityStructureFiller { Principal = pos };
      cell.Behaviors.Add(new PortCellMember(cell, pos, spec));
      world.Place(
        port,
        TestBlocks.Configure(
          new Block(),
          $"test:portcell{_cells}",
          9900 + _cells++
        ),
        cell
      );
      world.Initialize(cell);
    }
    return port;
  }

  /// <summary>The blocktype definition of the fastener bench whose <c>type</c> state is
  /// <paramref name="type"/>.</summary>
  public static JObject BenchDef(string type) =>
    DefinitionLayouts.Resolved(
      BlockFastenerBench
        .Definitions("iiex")
        .Single(d =>
          d.VariantGroups.Single(g => g.Name == "type").States[0] == type
        )
    );

  private static int _cells;

  private sealed class PortCellMember : BEBehaviorNetworkMember {
    public PortCellMember(
      BlockEntity be,
      BlockPos principal,
      FillerBehavior spec
    )
      : base(be) {
      NetworkType = "mpshaft";
      ConfigureFromFiller(principal, spec.ConnectorFace, spec.Properties);
    }
  }
}
