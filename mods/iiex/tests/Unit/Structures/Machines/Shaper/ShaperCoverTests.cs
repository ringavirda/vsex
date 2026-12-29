using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The clips of the shaper's west cover: the shutting one retraces the opening one and ends where the cover
/// rests.</summary>
public class ShaperCoverTests {
  private static JToken Keys(string clip) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "shaper.json"
        )
      )
    )["animations"]!.Single(a => (string?)a["code"] == clip)["keyframes"]!;

  private static JToken Cover(string clip, int frame) =>
    Keys(clip).Single(k => (int)k["frame"]! == frame)["elements"]![
      "WestCover"
    ]!;

  // Fails when the shutting clip does not end on the cover's rest, where its play is dropped, or does not retrace the
  // opening clip (mutant: the last key of coverclosed offset 1 on X).
  [Theory]
  [InlineData(0, 20)]
  [InlineData(10, 10)]
  [InlineData(20, 0)]
  public void The_shutting_clip_is_the_opening_clip_backwards(
    int open,
    int shut
  ) {
    Assert.True(
      JToken.DeepEquals(Cover("coveropen", open), Cover("coverclosed", shut))
    );
    Assert.Equal(0f, (float)Cover("coverclosed", 20)["offsetX"]!);
    Assert.Equal(0f, (float)Cover("coverclosed", 20)["offsetY"]!);
    Assert.Equal(0f, (float)Cover("coverclosed", 20)["offsetZ"]!);
  }
}
