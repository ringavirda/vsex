using System;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>An iiex pipe segment pins the network <see cref="IiexConfig.FlowPipes"/> chose when it was placed, and a flow
/// segment beside a lumped one stays a separate run.</summary>
[Collection(IiexWorldCollection.Name)]
public class PipeSegmentFlowTests(IiexWorld shared)
  : IClassFixture<IiexWorld>,
    IDisposable {
  private readonly TestWorld _world = shared.World;
  private readonly BlockPos _cell = shared.Cell(8);
  private readonly bool _flowPipes = IiexValues.FlowPipes;

  public void Dispose() {
    IiexValues.Edit(c => c.FlowPipes = _flowPipes);
  }

  private BlockEntityPipeSegment Place(
    int x,
    bool flow,
    string orientation = "we",
    int z = 0
  ) {
    IiexValues.Edit(c => c.FlowPipes = flow);
    IronIndustryExpandedModSystem.RegisterPipeTiers();
    foreach (string token in new[] { "we", "ns", "ud" }) {
      Block variant = _world.World.GetBlock(
        new AssetLocation($"iiex:pipe-cast-straight-{token}")
      );
      Assert.NotNull(variant);
      ReflectionHelpers.SetField(variant, "api", _world.Api);
      variant.OnLoaded(_world.Api);
    }
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:pipe-cast-straight-{orientation}")
    );
    var be = new BlockEntityPipeSegment();
    _world.Place(new BlockPos(_cell.X + x, 0, _cell.Z + z), block, be);
    _world.Initialize(be);
    return be;
  }

  private void Wrench(BlockPos pos) {
    var holder = Substitute.For<EntityAgent>();
    holder.World = _world.World;
    ((BlockNetworkNode)_world.GetBlock(pos)).Rotate(
      holder,
      new BlockSelection { Position = pos.Copy(), Face = BlockFacing.UP },
      1
    );
  }

  // Fails when NetworkType reads the setting live instead of the value pinned at placement.
  [Fact]
  public void Segment_PinsItsNetworkAtPlacement() {
    BlockEntityPipeSegment placed = Place(0, flow: true);
    IiexValues.Edit(c => c.FlowPipes = false);

    var tree = new TreeAttribute();
    placed.ToTreeAttributes(tree);
    var reloaded = new BlockEntityPipeSegment();
    _world.Place(new BlockPos(_cell.X + 5, 0, _cell.Z), placed.Block, reloaded);
    reloaded.FromTreeAttributes(tree, _world.World);

    Assert.Equal("pipeflow", reloaded.NetworkType);
    Assert.Equal("pipeflow", placed.NetworkType);
  }

  // Fails when NetworkTypeAt answers the block's live type: the flow cells would then pull the lumped cell into their run.
  [Fact]
  public void Segment_BesideLumpedStaysApart() {
    BlockEntityPipeSegment lumped = Place(0, flow: false);
    BlockEntityPipeSegment first = Place(1, flow: true);
    BlockEntityPipeSegment second = Place(2, flow: true);

    BlockNetwork lumpedRun = _world.NetworkAt(lumped.Pos)!;
    BlockNetwork flowRun = _world.NetworkAt(first.Pos)!;
    Assert.Equal("pipeflow", flowRun.NetworkType);
    Assert.NotSame(lumpedRun, flowRun);
    Assert.Same(flowRun, _world.NetworkAt(second.Pos));
    Assert.Equal("pipe", lumpedRun.NetworkType);
    Assert.Single(lumpedRun.Nodes);

    flowRun.OnTick(_world.Accessor, 1e-12f, _world.Networks);

    Assert.True(
      new FlowPort(_world.Networks, NodeKey.Centre(first.Pos)).IsJoined
    );
    Assert.True(
      new FlowPort(_world.Networks, NodeKey.Centre(second.Pos)).IsJoined
    );
  }

  // Fails when a wrench turn rejoins the cell under the setting's live value instead of the network it is on.
  [Fact]
  public void Segment_WrenchKeepsItsNetwork() {
    BlockEntityPipeSegment lumped = Place(0, flow: false);
    IiexValues.Edit(c => c.FlowPipes = true);

    Wrench(lumped.Pos);

    Assert.NotEqual(
      "iiex:pipe-cast-straight-we",
      _world.GetBlock(lumped.Pos).Code.ToString()
    );
    Assert.Equal("pipe", _world.NetworkAt(lumped.Pos)?.NetworkType);
  }

  // Fails when the neighbour scan judges a placed segment's neighbours under the setting's live value.
  [Fact]
  public void Segment_NeighbourScanKeepsItsOrientation() {
    BlockEntityPipeSegment lumped = Place(0, flow: false);
    Place(0, flow: true, orientation: "ns", z: 1);

    (
      (BlockNetworkNode)_world.GetBlock(lumped.Pos)
    ).RecalculateAndSyncOrientations(_world.World, lumped.Pos);

    Assert.Equal(
      "iiex:pipe-cast-straight-we",
      _world.GetBlock(lumped.Pos).Code.ToString()
    );
  }

  // Reads source's tree into copy, which already stands, as a schematic paste does.
  private void Paste(BlockEntityPipeSegment source, BlockEntityPipeSegment copy) {
    var tree = new TreeAttribute();
    source.ToTreeAttributes(tree);
    tree.SetInt("posx", copy.Pos.X);
    tree.SetInt("posy", copy.Pos.InternalY);
    tree.SetInt("posz", copy.Pos.Z);
    copy.FromTreeAttributes(tree, _world.World);
    copy.OnPlacementBySchematic(
      (ICoreServerAPI)_world.Api,
      _world.Accessor,
      copy.Pos,
      null,
      0,
      null,
      true
    );
  }

  private PipeNetwork Run(BlockEntityPipeSegment be) =>
    (PipeNetwork)_world.NetworkAt(be.Pos)!;

  private void Fill(BlockEntityPipeSegment be, float litres) {
    Run(be)
      .RestoreState(
        new PipeNetworkState {
          Volume = litres,
          MaxVolume = 100f,
          MediumType = "steam",
        }
      );
    Run(be).BroadcastUpdate(_world.Accessor);
  }

  // Fails when a pasted pipe's saved gas never reaches its run.
  [Fact]
  public void APastedRun_TakesItsSavedGasOnce() {
    BlockEntityPipeSegment first = Place(0, flow: false);
    BlockEntityPipeSegment second = Place(1, flow: false);
    Fill(first, 7f);

    BlockEntityPipeSegment copy = Place(0, flow: false, z: 4);
    BlockEntityPipeSegment other = Place(1, flow: false, z: 4);
    Assert.Same(Run(copy), Run(other));
    Assert.Null(Run(copy).State);
    Paste(first, copy);
    Paste(second, other);

    Assert.Equal(7f, Run(copy).State?.Volume);
  }

  // Fails when a pasted pipe's saved gas replaces what the run it joins holds.
  [Fact]
  public void APipePastedOntoAFilledRun_LeavesItsGas() {
    BlockEntityPipeSegment source = Place(0, flow: false, z: 4);
    Fill(source, 7f);
    BlockEntityPipeSegment standing = Place(0, flow: false);
    Fill(standing, 3f);

    BlockEntityPipeSegment copy = Place(1, flow: false);
    Assert.Same(Run(standing), Run(copy));
    Paste(source, copy);

    Assert.Equal(3f, Run(standing).State!.Volume);
  }
}
