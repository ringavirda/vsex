using System;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.MechanicalPower;

/// <summary>A drive host's join: when it rebuilds the run at its port's cell.</summary>
public sealed class MpDriveJoinTests : IDisposable {
  private sealed class Host : BlockEntity, IMpDriveHost {
    public bool DriveOpen { get; set; }
  }

  private sealed class Plain : BlockEntity;

  private static BlockPos Own => new(0, 0, 0);
  private static BlockPos Port => new(1, 0, 0);

  private readonly TestWorld _w = new();
  private readonly Host _host = new();
  private readonly MpDriveJoin _join;

  public MpDriveJoinTests() {
    _w.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    // Placed and not initialized: the cell is on no run until a rebuild takes it.
    TestMemberBlockEntity port = TestMemberBlockEntity.Carrying("mpshaft");
    _w.Place(Port, TestNetworkBlock.Create("mpshaft", "we", 850), port);
    _w.Place(Own, TestBlocks.Configure(new Block(), "test:host", 851), _host);
    _join = new MpDriveJoin(_host, () => Port);
  }

  public void Dispose() => _w.Dispose();

  private void Leave() => _w.Networks.RemoveNode(_w.Accessor, Port);

  // Fails when Sync never rebuilds, rebuilds a closed port, rebuilds an unchanged one, or ignores a closing one.
  [Fact]
  public void The_run_is_rebuilt_only_when_the_answer_changes() {
    _host.Api = _w.Api;
    _join.Sync();
    Assert.Null(_w.NetworkAt(Port));

    _host.DriveOpen = true;
    _join.Sync();
    Assert.NotNull(_w.NetworkAt(Port));

    Leave();
    _join.Sync();
    Assert.Null(_w.NetworkAt(Port));

    _host.DriveOpen = false;
    _join.Sync();
    Assert.NotNull(_w.NetworkAt(Port));
  }

  // Fails when Sync runs on the client, or takes the answer as given before the host has its api.
  [Fact]
  public void A_client_or_an_unplaced_host_rebuilds_nothing() {
    _host.DriveOpen = true;
    _join.Sync();
    _host.Api = _w.ClientApi;
    _join.Sync();
    Assert.Null(_w.NetworkAt(Port));

    _host.Api = _w.Api;
    _join.Sync();
    Assert.NotNull(_w.NetworkAt(Port));
  }

  // Fails when the constructor takes any block entity.
  [Fact]
  public void A_block_entity_that_is_no_host_is_refused() {
    ArgumentException refused = Assert.Throws<ArgumentException>(() =>
      new MpDriveJoin(new Plain(), () => Port)
    );
    Assert.Contains("Plain is no IMpDriveHost", refused.Message);
  }
}
