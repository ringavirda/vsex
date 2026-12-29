using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's pose and pass end reach a client through the sync packet.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMountPassTwinTests : IClassFixture<IiexWorld> {
  private const string Blank = "test:blank";

  private readonly LatheStationTests _lathe;

  public LatheMountPassTwinTests(IiexWorld shared) {
    _lathe = new LatheStationTests(shared);
  }

  // Fails when the client does not read the pose and end (mutant: latheSetFor or latheFar omitted from DeclareState).
  [Fact]
  public void The_pose_and_far_end_reach_the_client() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(Blank, "test:turned", clip: "feed-l1")
    );
    s.Lathe.SetPose(_lathe.Stack(Blank));
    ReflectionHelpers.SetField(s.Lathe, "_far", true);
    s.Lathe.MarkDirty();
    ClientTwin twin = ClientTwin.Stand(_lathe.World, s.Lathe)[0];
    var lathe = (BlockEntityLathe)twin.Twin;
    LatheConstructionTests.Plant(lathe, LatheConstructionTests.Stages - 1);

    Assert.True(twin.Sync());

    Assert.Equal(Blank, lathe.SetFor);
    Assert.True(lathe.Far);
  }
}
