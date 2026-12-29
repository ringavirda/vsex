using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shank ladle's held clips: iiex's patch adds them to the player, the ladle names them, and its left grip
/// lies on the left hand.</summary>
[Collection(SharedIiex.Name)]
public class ShankLadleClipTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private ViewGroup Ladle() =>
    ViewGates.GroupOf(
      _world,
      _world.World.GetBlock(
        new AssetLocation("iiex:molten-shankladle-riveted-dried-n")
      )
    )!;

  // Fails when a clip key in the ladle or in the patch is misspelt: the player's shape then lacks the named clip, or the
  // ladle names one the shape does not hold.
  [Fact]
  public void The_ladle_names_clips_the_player_holds() {
    var clips = SeraphPose.Clips(_world.Api);
    Assert.Contains("iiex-ladlehold", clips);
    Assert.Contains("iiex-ladlehold-fp", clips);
    Assert.Contains("iiex-ladlepour", clips);
    Assert.Contains("iiex-ladlepour-fp", clips);

    foreach (
      string code in new[]
      {
        "iiex:molten-shankladle-riveted-dried-n",
        "iiex:molten-shankladle-cast-wet-e",
      }
    ) {
      Block block = _world.World.GetBlock(new AssetLocation(code));
      Assert.Equal("iiex-ladlehold", block.HeldRightTpIdleAnimation);
      Assert.Equal("iiex-ladlehold", block.HeldRightReadyAnimation);
      Assert.Equal("iiex-ladlehold", block.HeldTpHitAnimation);
      Assert.Equal("iiex-ladlepour", block.HeldTpUseAnimation);
      Assert.Contains(block.HeldRightTpIdleAnimation, clips);
      Assert.Contains(block.HeldTpUseAnimation, clips);
    }
  }

  // Fails when a grip is moved off the cross-bar's left arm or G17 is not read on the ladle: the left grip then misses the
  // left hand by more than half a voxel, or the rule is absent.
  [Fact]
  public void The_ladles_left_grip_lies_on_its_left_hand() {
    GateReading g = ViewGates
      .Rules(_world, Ladle())
      .Single(r => r.Gate == "G17");
    Assert.Equal("hand.left", g.Name);
    Assert.True(g.Pass, g.Detail);
    Assert.True(g.Value < 0.1, g.Detail);
  }
}
