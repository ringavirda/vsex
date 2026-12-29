using System;
using System.Text;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Strain, parting and the sheared state of the cast-iron main shaft on the "mpshaft" run.</summary>
public class CastIronShaftFailureTests {
  private sealed class DrivenShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float Torque { get; set; }

    public float DriveTorque(float speed) => Torque;
  }

  private sealed class LoadedShaft : BlockEntityCastIronShaft, IMpEnergyConsumer {
    public float Torque { get; set; }

    public float LoadTorque(float speed) => Torque;
  }

  private static BlockCastIronShaft ShaftBlock(int id) {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-we{id}",
      id,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", "we")
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest("we");
    return block;
  }

  /// <summary>Two joined main shafts held at rest by a drive of <paramref name="torque"/> N*m against an equal load.</summary>
  private static (
    TestWorld World,
    MpShaftNetwork Net,
    DrivenShaft Drive,
    LoadedShaft Load
  ) Pair(float torque, bool failure = true) {
    var w = new TestWorld();
    var drive = new DrivenShaft { Torque = torque };
    var load = new LoadedShaft { Torque = torque };
    var net = new MpShaftNetwork(w.Networks) { FailureOverride = failure };
    var cells = new (int X, BlockEntityCastIronShaft Be)[]
    {
      (0, drive),
      (1, load),
    };
    foreach (var (x, be) in cells) {
      var pos = new BlockPos(x, 0, 0);
      w.Place(pos, ShaftBlock(300 + x), be);
      net.Nodes.Add(pos);
      net.NodeKeys.Add(NodeKey.Centre(pos));
    }
    net.OnTick(w.Accessor, 0.2f, w.Networks);
    Assert.True(
      net.Store.TryAddEdge(
        net.Store.IndexOf(NodeKey.Centre(new BlockPos(0, 0, 0))),
        net.Store.IndexOf(NodeKey.Centre(new BlockPos(1, 0, 0))),
        1f,
        1
      )
    );
    return (w, net, drive, load);
  }

  private static void Tick(TestWorld w, MpShaftNetwork net, double hours) {
    w.AdvanceHours(hours);
    net.OnTick(w.Accessor, 0.2f, w.Networks);
  }

  private static BlockEntityCastIronShaft SeenByClient(
    TestWorld w,
    BlockEntityCastIronShaft server
  ) {
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    var client = new BlockEntityCastIronShaft();
    w.Place(new BlockPos(9, 0, 0), ShaftBlock(330), client);
    client.FromTreeAttributes(tree, w.World);
    return client;
  }

  private static string Info(BlockEntityCastIronShaft shaft) {
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();
    var text = new StringBuilder();
    shaft.GetBlockInfo(null!, text);
    return text.ToString();
  }

  // Fails when the shaft drops the reading, leaves it out of the tree, or shows no torque line or two strain lines.
  [Fact]
  public void A_loaded_shaft_shows_its_torque_rating_and_one_strain_line() {
    float torque = IiexValues.ShaftRatingNm * 0.5f;
    var (w, net, drive, _) = Pair(torque);
    drive.Strain = 0.3f;
    for (int step = 0; step < 20; step++)
      Tick(w, net, 0.0001);

    string text = Info(SeenByClient(w, drive));

    TestLang
      .Service.Received()
      .Get(
        "iiex:shaft-torque",
        Arg.Is<object[]>(a =>
          MathF.Abs((float)a[0] - torque) <= IiexValues.ShaftStandingNm
          && (float)a[1] == IiexValues.ShaftRatingNm
        )
      );
    Assert.Contains("shaft-torque", text);
    Assert.Equal(2, text.Split("shaft-strain").Length);
  }

  // Fails when a sheared cell shows the torque it carried before it parted.
  [Fact]
  public void A_sheared_shaft_shows_no_torque() {
    var (w, net, drive, _) = Pair(IiexValues.ShaftRatingNm * 0.5f);
    for (int step = 0; step < 20; step++)
      Tick(w, net, 0.0001);
    drive.Strain = 1f;
    drive.Part();

    string text = Info(SeenByClient(w, drive));

    Assert.DoesNotContain("shaft-torque", text);
    Assert.Contains("castshaft-sheared", text);
    Assert.Equal(2, text.Split("shaft-strain").Length);
  }

  // Fails when UltimateNm is 0, so only the hour-long strain parts the cell.
  [Fact]
  public void A_load_over_the_ultimate_parts_the_cell_at_once() {
    var (w, net, drive, load) = Pair(IiexValues.ShaftUltimateNm * 1.1f);

    Tick(w, net, 0.001);

    Assert.True(drive.Sheared);
    Assert.True(load.Sheared);
  }

  // Fails when strain never accrues to the parting point, or the cell parts below strain 1.
  [Fact]
  public void A_load_between_rating_and_ultimate_parts_only_at_strain_one() {
    var (w, net, drive, _) = Pair(IiexValues.ShaftRatingNm * 2f);

    Tick(w, net, 0.5);

    Assert.InRange(drive.Strain, 0.3f, 0.7f);
    Assert.False(drive.Sheared);

    Tick(w, net, 1);

    Assert.Equal(1f, drive.Strain);
    Assert.True(drive.Sheared);
  }

  // Fails when a parted cell still joins its neighbours, so the run stays one network.
  [Fact]
  public void A_parted_cell_carries_nothing_and_splits_the_run() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var cells = new BlockEntityCastIronShaft[3];
    for (int x = 0; x < 3; x++) {
      cells[x] = new BlockEntityCastIronShaft();
      var pos = new BlockPos(x, 0, 0);
      world.Place(pos, ShaftBlock(310 + x), cells[x]);
      world.Initialize(cells[x]);
      world.AddNode(pos, "mpshaft");
    }
    Assert.Same(world.NetworkAt(cells[0].Pos), world.NetworkAt(cells[2].Pos));

    cells[1].Part();

    Assert.True(cells[1].IsConnectionBroken());
    Assert.NotSame(
      world.NetworkAt(cells[0].Pos),
      world.NetworkAt(cells[2].Pos)
    );
    Assert.Equal(1, world.NetworkAt(cells[0].Pos)!.Nodes.Count);
    Assert.Equal(1, world.NetworkAt(cells[2].Pos)!.Nodes.Count);
    Assert.False(cells[0].IsConnectionBroken());
  }

  // Fails when a cell parts although the server switch is off (the cell breaks on strain alone).
  [Fact]
  public void With_shaft_failure_off_nothing_parts() {
    var (w, net, drive, load) = Pair(
      IiexValues.ShaftUltimateNm * 1.1f,
      failure: false
    );

    Tick(w, net, 2);

    Assert.Equal(1f, drive.Strain);
    Assert.False(drive.Sheared);
    Assert.False(drive.IsConnectionBroken());
    Assert.False(load.Sheared);
  }

  // Fails when the sheared flag is left out of the saved tree.
  [Fact]
  public void The_sheared_state_survives_a_save_and_load() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var pos = new BlockPos(0, 0, 0);
    var parted = new BlockEntityCastIronShaft();
    world.Place(pos, ShaftBlock(320), parted);
    world.Initialize(parted);
    parted.Part();

    var loaded = (BlockEntityCastIronShaft)world.Reload(pos)!;

    Assert.NotSame(parted, loaded);
    Assert.True(loaded.Sheared);
    Assert.True(loaded.IsConnectionBroken());
  }
}
