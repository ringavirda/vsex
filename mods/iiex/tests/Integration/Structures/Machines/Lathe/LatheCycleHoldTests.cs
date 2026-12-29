using ExpandedLib.Motion;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.Client;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's turning train is drawn at the frame its drive sets: a standing train must not move by the frame
/// time.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheCycleHoldTests : IClassFixture<IiexWorld> {
  private readonly LatheStationTests _stations;

  public LatheCycleHoldTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared);
  }

  // Fails when the train runs on the frame time (mutant: OnRenderFrame adds dt to _cycleFrame after StepTrain).
  [Theory]
  [InlineData(1f / 144f)]
  [InlineData(1f / 60f)]
  [InlineData(1f / 30f)]
  public void A_standing_drive_leaves_the_cycle_frame_in_place(float dt) {
    LatheStationTests.Stand s = _stations.Stood();
    var motion = s.Lathe.GetBehavior<BEBehaviorMotion>()!;
    ((IRenderer)s.Lathe).OnRenderFrame(dt, EnumRenderStage.Before);
    float held = motion.Motion!.Clips[0].Frame;

    for (int i = 0; i < 30; i++)
      ((IRenderer)s.Lathe).OnRenderFrame(dt, EnumRenderStage.Before);

    Assert.Equal(LathePose.Cycle, motion.Motion!.Clips[0].Clip);
    Assert.Equal(held, motion.Motion!.Clips[0].Frame);
  }
}
