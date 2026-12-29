using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>The pit a sunk station stands in: which cells of a footprint it holds and which blocks beside it
/// are a molten canal.</summary>
public class PitCheckTests {
  private static readonly BlockPos Origin = new(8, 8, 8, 0);
  private static readonly Vec3i[] OneCell = [new(0, 0, 0)];

  private sealed class Launder(string network) : BlockNetworkNode {
    public override string NetworkType => network;
  }

  // Fails when a layer that differs from the floor is counted, or a layer above it is.
  [Fact]
  public void A_pit_holds_the_layers_that_repeat_the_lowest() {
    Vec3i[] footprint =
    [
      new(0, 0, 0),
      new(1, 0, 0),
      new(0, -1, 0),
      new(1, -1, 0),
      new(0, 1, 0),
      new(0, 2, 0),
      new(1, 2, 0),
    ];

    Assert.Equal(footprint.Take(4), PitCheck.CellsOf(footprint));
  }

  // Fails when IsCanal reads the code path alone, or takes a node of any network.
  [Theory]
  [InlineData("molten", true)]
  [InlineData("pipe", false)]
  public void A_node_of_the_molten_network_is_a_canal_under_any_code(
    string network,
    bool holds
  ) {
    TestWorld world = DugCell();
    var node = TestBlocks.Configure(new Launder(network), "test:launder", 92);
    node.SideSolid = new SmallBoolArray(0);
    world.Place(Origin.NorthCopy(), node);
    IReadOnlyList<LaunderFace> north =
    [
      new(new Vec3i(0, 0, 0), BlockFacing.NORTH),
    ];

    Assert.Equal(
      holds,
      PitCheck.Fits(world.Accessor, Origin, OneCell, 0, true, north)
    );
  }

  private static TestWorld DugCell() {
    var world = new TestWorld();
    Block stone = TestBlocks.Configure(new Block(), "game:rock-granite", 91);
    stone.SideSolid = new SmallBoolArray(SmallBoolArray.OnAllSides);
    world.Place(Origin.DownCopy(), stone);
    foreach (BlockFacing face in BlockFacing.HORIZONTALS)
      world.Place(Origin.AddCopy(face), stone);
    return world;
  }
}
