using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the chunk tesselator keeps of a placed, complete lathe: the motion layer draws the shape, so
/// the block's own mesh stays out of the chunk, standing and turning.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheDrawTests : IClassFixture<IiexWorld> {
  private readonly LatheStationTests _stations;
  private readonly TestWorld _world;

  public LatheDrawTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared);
    _world = shared.World;
    _world.ClientTesselates = true;
  }

  private BlockPos _at = null!;

  private DrawnCell Drawn(bool turning) {
    LatheStationTests.Stand s = _stations.Stood();
    _stations.Mount(s);
    if (turning)
      _stations.Turn(s);
    _at = s.Pos;
    return DrawnCell.Of(_world, s.Pos);
  }

  // Fails when the machine tool's OnTesselation drops the behaviours' skip answer (mutant: the base call removed, false returned).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_motion_layer_draws_the_lathe_and_the_chunk_keeps_no_block_mesh(
    bool turning
  ) {
    DrawnCell cell = Drawn(turning);

    Assert.True(
      _world.StandingTwin(_at)!.GetBehavior<BEBehaviorMotion>()!.Draws
    );
    Assert.True(cell.SkipsBlockMesh);
    Assert.DoesNotContain(cell.Meshes, m => m.FromBlock);
  }
}
