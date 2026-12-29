using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.MechanicalPower;

/// <summary>A machine's drive on an mpshaft run: on its own cell, and reading a node on another.</summary>
public sealed class MpDriveTests : System.IDisposable {
  private class Host : BlockEntity {
    public readonly BEBehaviorMpDrive Drive;

    public Host(BlockPos? driveCell = null) {
      Drive = new BEBehaviorMpDrive(
        this,
        driveCell == null ? null : () => driveCell
      );
      Behaviors.Add(Drive);
    }
  }

  private sealed class Source : Host, IMpEnergyProducer, IMpEnergyStorage {
    public float Inertia => 10f;

    public float DriveTorque(float speed) => 1000f * (1f - speed / 20f);

    public float DriveSlope(float speed) => -50f;
  }

  private sealed class ShutBlock : Block, INetworkConnector {
    public string NetworkType => "mpshaft";

    public bool HasConnectorAt(BlockFacing face) => true;

    bool INetworkMember.DrawnConnectorAt(
      IBlockAccessor world,
      BlockPos pos,
      BlockFacing face
    ) => false;
  }

  private static BlockPos Own => new(0, 0, 0);
  private static BlockPos Hub => new(0, 4, 0);

  private readonly TestWorld _w = new();

  public MpDriveTests() =>
    _w.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

  public void Dispose() => _w.Dispose();

  private Host Place(Host host, BlockPos pos, Block? block = null) {
    _w.Place(
      pos,
      block ?? TestNetworkBlock.Create("mpshaft", "we", 820 + pos.Y + pos.X),
      host
    );
    _w.Initialize(host);
    return host;
  }

  private void Turn(BlockPos at) {
    for (int i = 0; i < 5; i++)
      ((MpShaftNetwork)_w.NetworkAt(at)!).OnTick(
        _w.Accessor,
        0.2f,
        _w.Networks
      );
  }

  // Fails when a drive on its own cell joins no node.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_drive_on_its_own_cell_joins_the_run(bool named) {
    Host host = Place(new Host(named ? Own : null), Own);

    Assert.IsType<MpShaftNetwork>(_w.NetworkAt(Own));
    Assert.Equal("mpshaft", host.Drive.NetworkTypeAt(_w.Accessor, Own));
    Assert.True(host.Drive.HasConnectorAt(_w.Accessor, Own, BlockFacing.EAST));
    Assert.True(
      host.Drive.DrawnConnectorAt(_w.Accessor, Own, BlockFacing.EAST)
    );
  }

  // Fails when a drive whose cell is elsewhere joins a node, answers for a port, or reads its own cell.
  [Fact]
  public void A_drive_whose_cell_is_elsewhere_joins_no_node_and_reads_that_run() {
    Host source = Place(new Source(), Hub);
    Host host = Place(new Host(Hub), Own);

    Turn(Hub);

    Assert.Null(_w.NetworkAt(Own));
    Assert.Equal("", host.Drive.NetworkTypeAt(_w.Accessor, Own));
    Assert.False(host.Drive.HasConnectorAt(_w.Accessor, Own, BlockFacing.EAST));
    Assert.False(
      host.Drive.DrawnConnectorAt(_w.Accessor, Own, BlockFacing.EAST)
    );
    Assert.True(host.Drive.Read().SpeedRadS > 0f);
    Assert.Equal(source.Drive.Read(), host.Drive.Read());
  }

  // Fails when a drive whose cell is elsewhere takes its own cell out of the graph as it is removed.
  [Fact]
  public void Removing_a_drive_whose_cell_is_elsewhere_leaves_the_run_standing() {
    BlockPos beside = Own.EastCopy();
    Place(new Source(), beside);
    Host host = Place(new Host(beside), Own);
    _w.Networks.AddNode(_w.Accessor, Own, "mpshaft");
    Assert.Equal(2, _w.NetworkAt(beside)!.Nodes.Count);

    host.OnBlockRemoved();

    Assert.Equal(2, _w.NetworkAt(beside)!.Nodes.Count);
  }

  // Fails when the drive answers a drawn port from its connectors and not from its block.
  [Fact]
  public void A_drive_draws_the_connectors_its_block_draws() {
    ShutBlock block = TestBlocks.Configure(new ShutBlock(), "test:shut", 840);
    Host host = Place(new Host(), Own, block);

    Assert.True(host.Drive.HasConnectorAt(_w.Accessor, Own, BlockFacing.EAST));
    Assert.False(
      host.Drive.DrawnConnectorAt(_w.Accessor, Own, BlockFacing.EAST)
    );
  }
}
