using ExpandedLib.Testing;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A driven machine tool cut off from a turning line loads it by its standing torque, so the line stops.</summary>
[Collection(IiexWorldCollection.Name)]
public class StandingLoadTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Fails when an idle press carries no standing torque (mutant: StandingNm back to the engaged state): a press cut
  // off from its line keeps the speed it had.
  [Fact]
  public void A_press_cut_off_from_a_turning_line_stands_still() {
    var tests = new DrillPressStationTests(shared);
    var s = tests.Stood();
    tests.Turn(s);

    Assert.Equal(0f, MpRunSeed.Coast(_world, s.Press.Drive), 3);
  }

  // Fails when an idle lathe carries no standing torque (mutant: StandingNm back to the engaged state): a lathe cut
  // off from its line keeps the speed it had.
  [Fact]
  public void A_lathe_cut_off_from_a_turning_line_stands_still() {
    var tests = new LatheStationTests(shared);
    var s = tests.Stood();
    tests.Turn(s);

    Assert.Equal(0f, MpRunSeed.Coast(_world, s.Lathe.Drive), 3);
  }

  // Fails when an idle shaper carries no standing torque (mutant: StandingNm back to the engaged state): a shaper cut
  // off from its line keeps the speed it had.
  [Fact]
  public void A_shaper_cut_off_from_a_turning_line_stands_still() {
    var tests = new ShaperStationTests(shared);
    var s = tests.Stood();
    tests.Spin(s, 5f);

    Assert.Equal(
      0f,
      MpRunSeed.Coast(_world, new BlockPos(s.Pos.X, s.Pos.Y, s.Pos.Z - 1)),
      3
    );
  }
}
