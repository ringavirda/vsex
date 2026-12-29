using System;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The strap a fitted pulley draws runs at its drawn rim's speed, the way its shaft's drawn part turns.</summary>
[Collection(IiexWorldCollection.Name)]
public class PulleyTravelTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Fails when the shaft's rotation is left out (ud reds: its drawn part turns about -Y) or the strap's rate is
  // taken from the nominal rims instead of the drawn ones (every row reds).
  [Theory]
  [InlineData("ns", EnumAxis.Z, 1, 3, 0, 0)]
  [InlineData("we", EnumAxis.X, 1, 0, 3, 0)]
  [InlineData("ud", EnumAxis.Y, -1, 3, 0, 0)]
  public void Strap_runs_at_the_drawn_rim_the_way_the_shaft_turns(
    string orientation,
    EnumAxis axis,
    int sign,
    int x,
    int y,
    int z
  ) {
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:mpenergy-shaft-pulley1-{orientation}")
    );
    BlockPos at = new(5, 5, 5);
    BeltPulley from = new(at, axis, 1);
    BeltPulley to = new(at.AddCopy(x, y, z), axis, 1);
    float rim = PulleyItemDefinitions.DrawnRimRadius(1);
    Vec3i offset = new(x, y, z);

    float travel = BEBehaviorPulley.StrapTravelPerRad(block, from, to, false);

    Assert.Equal(
      sign * BeltMesh.TravelPerRad(axis, offset, rim, rim),
      travel,
      1e-5f
    );
  }

  // Fails when the strap's travel is taken from the open loop for a crossed belt (mutant: crossed: false at
  // BeltMesh.TravelPerRad).
  [Fact]
  public void A_crossed_strap_travels_by_the_crossed_loop() {
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:mpenergy-shaft-pulley1-we")
    );
    BlockPos at = new(5, 5, 5);
    BeltPulley from = new(at, EnumAxis.X, 1);
    BeltPulley to = new(at.AddCopy(0, 3, 0), EnumAxis.X, 1);
    float rim = PulleyItemDefinitions.DrawnRimRadius(1);
    Vec3i offset = new(0, 3, 0);

    float travel = BEBehaviorPulley.StrapTravelPerRad(block, from, to, true);

    Assert.Equal(
      BeltMesh.TravelPerRad(EnumAxis.X, offset, rim, rim, true)
        * Math.Sign(travel),
      travel,
      1e-5f
    );
    Assert.True(
      Math.Abs(
        travel
          - BeltMesh.TravelPerRad(EnumAxis.X, offset, rim, rim)
            * Math.Sign(travel)
      ) > 1e-4f
    );
  }
}
