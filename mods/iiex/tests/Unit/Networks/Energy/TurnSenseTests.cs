using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The sense a block's drawn shaft turns in on each of its four sides.</summary>
public class TurnSenseTests {
  // Fails when a side's sign differs from the vanilla axle's on the face that side carries the shape's +Z end to.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_sign_is_the_axle_sense_on_the_face_the_side_turns_the_shape_to(
    string side
  ) {
    int angle = ExOrientation.AngleFromSide(side);

    Assert.Equal(
      MPAnim.FaceSign(ExOrientation.RotateFacing(BlockFacing.SOUTH, angle)),
      RunTurn.Sign(angle)
    );
  }

  // Fails when the take-off draws its main shaft the same way on side 180 as on side 0, or by other than the
  // face's sign times the run's turn.
  [Fact]
  public void A_takeoff_on_side_180_turns_against_one_on_side_0() {
    float onNorth = BlockEntityTakeoff.FrameAt(0.3, 0f);
    float onSouth = BlockEntityTakeoff.FrameAt(0.3, 180f);

    Assert.True(onNorth > 0f);
    Assert.Equal(BlockEntityTakeoff.FrameAt(-0.3, 0f), onSouth, 3);
  }
}
