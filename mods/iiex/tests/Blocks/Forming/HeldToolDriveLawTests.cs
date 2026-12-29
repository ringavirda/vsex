using System;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.Shaper;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drive-angle law of the held-feed machines driven off their own cell: each poses its cycle clip from the
/// angle of the run on its drive cell, with the machine placed in every facing.</summary>
[Collection(IiexWorldCollection.Name)]
public class HeldToolDriveLawTests : IClassFixture<IiexWorld> {
  private readonly IiexWorld _shared;
  private readonly TestWorld _world;

  public HeldToolDriveLawTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
  }

  private interface IPosed {
    BlockPos Drive { get; }
    double PosedAngle { get; }
  }

  private sealed class PosedShaper : BlockEntityShaper, IPosed {
    private readonly ToolJobBridge _bridge = new();

    protected override JobRegistry Jobs =>
      _bridge.Of(
        ToolJobBridge.Shipped("iiex:shaper"),
        new TestCuts(),
        Materials,
        Api?.World
      );

    public BlockPos Drive => DriveCell;

    public double PosedAngle => DriveAngleRad;
  }

  private sealed class PosedPress : BlockEntityDrillingPress, IPosed {
    private readonly ToolJobBridge _bridge = new();

    protected override JobRegistry Jobs =>
      _bridge.Of(
        ToolJobBridge.Shipped("iiex:drillpress"),
        new TestCuts(),
        Materials,
        Api?.World
      );

    public BlockPos Drive => DriveCell;

    public double PosedAngle => DriveAngleRad;
  }

  public static TheoryData<string, string> Stations() {
    var rows = new TheoryData<string, string>();
    foreach (string kind in new[] { "shaper", "drillingpress" })
      foreach (string facing in new[] { "n", "e", "s", "w" })
        rows.Add(kind, facing);
    return rows;
  }

  // Fails when the posed angle is not the drive run's angle (mutant: DriveAngleRad returns 0).
  [Theory]
  [MemberData(nameof(Stations))]
  public void The_cycle_is_posed_from_the_angle_of_the_drive_cell(
    string kind,
    string facing
  ) {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 8);
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:forming-{kind}-{facing}")
    );
    BlockEntity station =
      kind == "shaper" ? new PosedShaper() : new PosedPress();
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, station);
    _world.Initialize(station);
    var posed = (IPosed)station;
    Assert.NotEqual(pos, posed.Drive);

    ICoreClientAPI capi = _world.ClientApi;
    station.GetBehavior<BEBehaviorTurningParts>()!.Api = capi;
    const double angle = 1.25d;
    MpRunSeed.Turn(_world, posed.Drive, 5f, angle: angle);
    var net = (MpShaftNetwork)_world.NetworkAt(posed.Drive)!;
    ReflectionHelpers.SetField(net, "_anchorTopology", -1);
    _world.Networks.ListenerTick(_world.Accessor, 0.2f);
    NodeKey run = NodeKey.Centre(posed.Drive);
    MpRunAngles
      .For(capi)
      .Receive(
        new MpRunAnglePacket {
          X = [run.Pos.X],
          Y = [run.Pos.Y],
          Z = [run.Pos.Z],
          Slot = [run.Slot],
          Angle = [(float)angle],
          Speed = [0f],
        },
        0
      );

    Assert.Equal(angle, posed.PosedAngle, 4);
  }
}
