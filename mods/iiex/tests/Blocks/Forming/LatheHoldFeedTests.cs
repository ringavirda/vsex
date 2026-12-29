using System.IO;
using System.Linq;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe draws a mounted piece's feed clip at full weight from the first frame after the mount.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheHoldFeedTests : IClassFixture<IiexWorld> {
  private readonly LatheStationTests _stations;

  public LatheHoldFeedTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared);
  }

  internal static Shape LoadShape(params string[] unkeyed) {
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "lathe.json"
        )
      )
    )!;
    foreach (Animation clip in shape.Animations)
      foreach (AnimationKeyFrame key in clip.KeyFrames)
        foreach (string element in unkeyed)
          key.Elements.Remove(element);
    ILogger logger = new RecordingLogger();
    var elements = shape.CollectAndResolveReferences(logger, "lathe");
    shape.CacheInvTransforms();
    shape.ResolveAndFindJoints(logger, "lathe", elements);
    foreach (Animation clip in shape.Animations)
      clip.GenerateAllFrames(shape.Elements, shape.JointsById);
    return shape;
  }

  // The clip and frame the lathe draws beside its turning train.
  internal static (string Clip, float Frame)? DrawnRest(
    BlockEntityLathe lathe
  ) =>
    lathe.GetBehavior<BEBehaviorMotion>()!.Motion!.Clips is [_, var rest]
      ? (rest.Clip, rest.Frame)
      : null;

  // Fails when the feed clip is left out of what the lathe draws (mutant: DrawnMotion answers the cycle alone).
  [Fact]
  public void A_mounted_pieces_feed_clip_holds_the_turret_at_its_key_after_a_mount() {
    LatheStationTests.Stand s = _stations.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l4")
    );
    s.Lathe.Drawn = true;
    s.Lathe.Shown(LathePose.Idle);
    double key = LoadShape()
      .Animations.Single(a => a.Code == "feed-l4")
      .KeyFrames.Last()
      .Elements["Turret"]
      .OffsetX!.Value;

    _stations.Mount(s);
    s.Lathe.Retarget(s.Lathe.CurrentPose);
    s.Lathe.Shown(s.Lathe.Due()!);
    ReflectionHelpers.SetField(s.Lathe, "_frame", LathePose.FeedLastFrame);

    Assert.Equal(
      key,
      s.Lathe.GetBehavior<BEBehaviorMotion>()!.PoseOf("Turret").Translation.X,
      0.01
    );
  }
}
