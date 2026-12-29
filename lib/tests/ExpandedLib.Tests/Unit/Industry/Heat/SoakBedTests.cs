using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The heats of the places of a soaking bed.</summary>
public class SoakBedTests {
  private const float Cold = 20f;

  // 1000 - 980 / e
  private const float OneConstantUp = 639.47816f;

  private readonly bool[] _lies = [true, true, false];

  private SoakBed Bed() {
    var bed = new SoakBed(_lies.Length, i => _lies[i], Cold);
    bed.Lay(0, Cold);
    bed.Lay(1, 1500f);
    bed.Lay(2, 300f);
    return bed;
  }

  [Fact]
  public void SoakingBothWaysMovesWhatLiesTowardTheChamber() {
    SoakBed bed = Bed();

    float moved = bed.Soak(1000f, ratePerHour: 2f, hours: 0.5f, bothWays: true);

    Assert.Equal(OneConstantUp, bed.HeatAt(0), 3);
    // 1000 + 500 / e
    Assert.Equal(1183.9397f, bed.HeatAt(1), 3);
    Assert.Equal(300f, bed.HeatAt(2));
    Assert.Equal(OneConstantUp - Cold, moved, 3);
  }

  [Fact]
  public void SoakingUpOnlyLeavesAHotterPiece() {
    SoakBed bed = Bed();

    bed.Soak(1000f, ratePerHour: 2f, hours: 0.5f, bothWays: false);

    Assert.Equal(OneConstantUp, bed.HeatAt(0), 3);
    Assert.Equal(1500f, bed.HeatAt(1));
  }

  [Fact]
  public void TheCapacitySlowsTheSoak() {
    SoakBed bed = Bed();

    bed.Soak(1000f, ratePerHour: 2f, hours: 1f, bothWays: true, capacity: 2f);

    Assert.Equal(OneConstantUp, bed.HeatAt(0), 3);
  }

  [Fact]
  public void AnEmptiedPlaceReadsCold() {
    SoakBed bed = Bed();

    Assert.Equal(1500f, bed.Take(1));
    Assert.Equal(Cold, bed.HeatAt(1));
  }

  [Fact]
  public void EachPlaceIsSavedUnderItsKey() {
    var tree = new TreeAttribute();
    var state = new ExBlockState();
    Bed().Declare(state, "heats", "a", "b", "c");
    state.ToTree(tree);

    Assert.Equal(1500f, tree.GetFloat("b"));
    Assert.False(tree.HasAttribute("heats"));

    tree.RemoveAttribute("c");
    var loaded = new SoakBed(3, _ => false, Cold);
    var into = new ExBlockState();
    loaded.Declare(into, "heats", "a", "b", "c");
    into.FromTree(tree, null!);

    Assert.Equal(1500f, loaded.HeatAt(1));
    Assert.Equal(Cold, loaded.HeatAt(2));
  }

  [Theory]
  [InlineData(1500f, 2f, 0.5f)]
  [InlineData(1000f, 2f, 0.5f)]
  [InlineData(400f, 0f, 0.5f)]
  [InlineData(400f, 2f, 0f)]
  public void TowardTakesNoHeatOutAndStandsStillWithoutRateOrTime(
    float heat,
    float rate,
    float hours
  ) => Assert.Equal(heat, SoakBed.Toward(heat, 1000f, rate, hours));

  [Fact]
  public void TowardClosesTheGapExponentially() =>
    Assert.Equal(OneConstantUp, SoakBed.Toward(Cold, 1000f, 2f, 0.5f), 3);
}
