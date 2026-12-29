using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The held-feed machines' pure pose: the cycle frame from the run angle, flipped by facing and sense, and the
/// job clip held at the cut's progress.</summary>
public class HeldToolPoseTests {
  private const int Frames = 60;

  // Fails when the frame is advanced by elapsed time instead of read from the angle (mutant: frame += dt * rate).
  [Theory]
  [InlineData(0f, 0f)]
  [InlineData(System.MathF.PI / 2f, 15f)]
  [InlineData(System.MathF.PI, 30f)]
  [InlineData(System.MathF.PI * 2.5f, 15f)]
  public void Cycle_frame_follows_the_run_angle(float angle, float frame) =>
    Assert.Equal(
      frame,
      HeldToolPose.CycleFrame(angle, 1, 90f, EnumAxis.X, Frames, Frames),
      0.001f
    );

  // Fails when the sense is dropped (mutant: sense not multiplied in).
  [Fact]
  public void Reversed_drive_runs_the_cycle_back() {
    float angle = System.MathF.PI / 2f;
    Assert.Equal(
      15f,
      HeldToolPose.CycleFrame(angle, 1, 90f, EnumAxis.X, Frames, Frames),
      0.001f
    );
    Assert.Equal(
      45f,
      HeldToolPose.CycleFrame(angle, -1, 90f, EnumAxis.X, Frames, Frames),
      0.001f
    );
  }

  // Fails when the cycle's sense departs from the lathe's (mutant: SideSign returns 1, or the old north/east split).
  [Theory]
  [InlineData(0f, 45f)]
  [InlineData(90f, 15f)]
  [InlineData(180f, 15f)]
  [InlineData(270f, 45f)]
  [InlineData(-90f, 45f)]
  public void South_and_west_facings_flip(float structureAngle, float frame) =>
    Assert.Equal(
      frame,
      HeldToolPose.CycleFrame(
        System.MathF.PI / 2f,
        1,
        structureAngle,
        EnumAxis.X,
        Frames,
        Frames
      ),
      0.001f
    );

  // Fails when a port on the drawing's z axis takes the sense of one on its x axis (mutant: SideSign ignores port).
  [Theory]
  [InlineData(0f, 15f)]
  [InlineData(90f, 15f)]
  [InlineData(180f, 45f)]
  [InlineData(270f, 45f)]
  [InlineData(-90f, 45f)]
  public void A_north_port_flips_at_south_and_west(
    float structureAngle,
    float frame
  ) =>
    Assert.Equal(
      frame,
      HeldToolPose.CycleFrame(
        System.MathF.PI / 2f,
        1,
        structureAngle,
        EnumAxis.Z,
        Frames,
        Frames
      ),
      0.001f
    );

  // Fails when the job clip stays on frame 0 (mutant: JobFrame returns 0).
  [Theory]
  [InlineData(0d, 0f)]
  [InlineData(0.5d, 59.5f)]
  [InlineData(1d, 119f)]
  [InlineData(2d, 119f)]
  public void Job_clip_stands_at_progress(double progress, float frame) {
    HeldToolPose pose = HeldToolPose.Of("plane", progress, 120);
    Assert.Equal("plane", pose.Rest);
    Assert.Equal(frame, pose.Frame, 0.001f);
  }

  // Fails when a job clip stays after the piece goes (mutant: Of returns the clip whatever jobClip is).
  [Fact]
  public void Idle_with_nothing_mounted() {
    HeldToolPose pose = HeldToolPose.Of(null, 0.7d, 120);
    Assert.Equal(HeldToolPose.Idle, pose.Rest);
    Assert.Equal(0f, pose.Frame);
  }
}
