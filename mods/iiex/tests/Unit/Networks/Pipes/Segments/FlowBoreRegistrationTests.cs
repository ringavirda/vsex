using ExpandedLib.Industry.Pipes;
using IronIndustryExpanded;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flow bores iiex registers beside its lumped pipe tiers.</summary>
public class FlowBoreRegistrationTests {
  // Fails when a class registers another working pressure, or a burst pressure off the 1.25 rule on the gauge value.
  [Theory]
  [InlineData(BlockPipe.RivetedTier, "main", 2.5, 2.875)]
  [InlineData(BlockPipe.CastTier, "main", 5, 6)]
  [InlineData(BlockPipe.CastTier, "small", 8, 9.75)]
  public void Bores_carry_their_working_and_burst_pressure(
    string tier,
    string boreClass,
    double working,
    double burst
  ) {
    IronIndustryExpandedModSystem.RegisterPipeTiers();

    Assert.True(FlowBores.TryGet(tier, boreClass, out var bore));
    Assert.Equal(working, bore.WorkingAtm, 9);
    Assert.Equal(burst, bore.BurstAtm, 9);
  }

  // Fails when a class registers another wall mass or thickness, which sets its cell's wall capacity.
  [Theory]
  [InlineData(BlockPipe.RivetedTier, "main", 25, 0.004)]
  [InlineData(BlockPipe.CastTier, "main", 90, 0.015)]
  [InlineData(BlockPipe.CastTier, "small", 19.5, 0.010)]
  public void Bores_carry_their_walls(
    string tier,
    string boreClass,
    double kgPerMetre,
    double metres
  ) {
    IronIndustryExpandedModSystem.RegisterPipeTiers();

    Assert.True(FlowBores.TryGet(tier, boreClass, out var bore));
    Assert.Equal(kgPerMetre, bore.WallKgPerMetre, 9);
    Assert.Equal(metres, bore.WallMetres, 9);
  }
}
