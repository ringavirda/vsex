using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The own cell of a fitted pulley or line gear collides with the boxes it selects with, in every orientation; a plain shaft keeps
/// its one thin bar.</summary>
[Collection(IiexWorldCollection.Name)]
public class PulleyCollisionTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private Block Get(string fit, string orientation) {
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:mpenergy-shaft-{fit}-{orientation}")
    );
    block.OnLoaded(_world.Api);
    return block;
  }

  private static bool Same(Cuboidf[] a, Cuboidf[] b) =>
    a.Length == b.Length && a.Zip(b).All(p => p.First.Equals(p.Second));

  // Fails when a fit keeps the thin bar of the plain shaft (mutant: the layout applied after the base turned the boxes).
  [Theory]
  [InlineData("pulley1", "ns")]
  [InlineData("pulley1", "we")]
  [InlineData("pulley1", "ud")]
  [InlineData("pulley2", "ns")]
  [InlineData("pulley2", "we")]
  [InlineData("pulley2", "ud")]
  [InlineData("linegear16", "ns")]
  [InlineData("linegear21", "we")]
  [InlineData("linegear11", "ud")]
  public void Fitted_cell_collides_with_its_selection_boxes(
    string fit,
    string orientation
  ) {
    Block block = Get(fit, orientation);
    BlockPos pos = new BlockPos(5, 5, 5);

    Cuboidf[] collision = block.GetCollisionBoxes(_world.Accessor, pos);

    Assert.NotEmpty(collision);
    Assert.True(
      Same(collision, block.GetSelectionBoxes(_world.Accessor, pos)),
      $"{fit}-{orientation} collision differs from its selection boxes"
    );
  }

  // Fails when a collision key reaches the plain shaft, so it stops being the single bar.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void Plain_shaft_keeps_the_single_bar(string orientation) {
    Block block = Get("main", orientation);

    Cuboidf[] collision = block.GetCollisionBoxes(
      _world.Accessor,
      new BlockPos(5, 5, 5)
    );

    Cuboidf bar = Assert.Single(collision);
    float[] sides = [bar.Length, bar.Width, bar.Height];
    Assert.Equal(1f, sides.Max(), 3);
    Assert.Equal(0.25f, sides.Min(), 3);
  }
}
