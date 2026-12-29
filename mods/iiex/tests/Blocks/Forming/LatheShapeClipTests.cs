using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's clips never key stretch, and every feed clip starts at the idle pose.</summary>
public class LatheShapeClipTests {
  // Voxels or degrees, as the channel is.
  private const double Tolerance = 0.01;

  private static readonly string[] Channels =
  [
    "OffsetX",
    "OffsetY",
    "OffsetZ",
    "RotationX",
    "RotationY",
    "RotationZ",
    "StretchX",
    "StretchY",
    "StretchZ",
  ];

  private static Shape LoadShape() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "lathe.json"
        )
      )
    )!;

  private static double? Value(AnimationKeyFrameElement e, string channel) =>
    (double?)typeof(AnimationKeyFrameElement).GetField(channel)!.GetValue(e);

  // Fails while a clip keys stretch (mutant: stretchX 1 on the Carrier entry of idle's frame 0).
  [Fact]
  public void No_clip_keys_stretch() {
    var faults = new List<string>();
    foreach (Animation clip in LoadShape().Animations)
      foreach (AnimationKeyFrame key in clip.KeyFrames)
        foreach ((string element, AnimationKeyFrameElement e) in key.Elements)
          foreach (string channel in Channels.Where(c => c.StartsWith("Stretch")))
            if (Value(e, channel) != null)
              faults.Add($"{clip.Code} f{key.Frame}: {element} keys {channel}");
    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  // Fails while a feed clip's frame 0 differs from idle on a channel idle keys (mutant: a feed clip's frame 0
  // moved off idle on one channel).
  [Fact]
  public void Every_feed_clip_starts_at_idle() {
    Shape shape = LoadShape();
    AnimationKeyFrame rest = shape
      .Animations.Single(a => a.Code == "idle")
      .KeyFrames.Single(k => k.Frame == 0);
    List<Animation> feeds = shape
      .Animations.Where(a => a.Code.StartsWith("feed-"))
      .ToList();
    Assert.NotEmpty(feeds);

    var faults = new List<string>();
    foreach (Animation clip in feeds) {
      AnimationKeyFrame first = clip.KeyFrames.Single(k => k.Frame == 0);
      foreach ((string element, AnimationKeyFrameElement idle) in rest.Elements)
        foreach (string channel in Channels) {
          double? want = Value(idle, channel);
          if (want == null)
            continue;
          double got = first.Elements.TryGetValue(
            element,
            out AnimationKeyFrameElement? e
          )
            ? Value(e, channel) ?? 0
            : 0;
          if (Math.Abs(got - want.Value) > Tolerance)
            faults.Add(
              $"{clip.Code} f0: {element} {channel} is {got:0.###}, idle {want.Value:0.###}"
            );
        }
    }
    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  // Fails while two clips of one input differ on a channel in frames 0..20 or on the carriage at frame 119 (mutant: a
  // grooved clip's StaticSpindle -30.35 key restored in the exported lathe.json).
  [Fact]
  public void Clips_of_one_input_share_their_wind_in_and_far_end() {
    Shape shape = LoadShape();
    var byInput = MachiningJobFiles
      .Of("lathe")
      .Select(j => (j.Input, Clip: (string)j.Show["clip"]!))
      .GroupBy(j => j.Input)
      .Where(g => g.Select(j => j.Clip).Distinct().Count() > 1)
      .ToList();
    Assert.NotEmpty(byInput);

    var faults = new List<string>();
    foreach (var group in byInput) {
      List<string> clips = group.Select(j => j.Clip).Distinct().ToList();
      Animation first = shape.Animations.Single(a => a.Code == clips[0]);
      foreach (string code in clips.Skip(1)) {
        Animation other = shape.Animations.Single(a => a.Code == code);
        foreach (int frame in Enumerable.Range(0, 21).Append(119)) {
          var a = Pose(first, frame);
          var b = Pose(other, frame);
          foreach (string element in a.Keys.Union(b.Keys))
            foreach (string channel in Channels) {
              bool carriage = frame == 119;
              if (carriage && element != "Turret" && element != "Handle")
                continue;
              double x = Channel(a, element, channel);
              double y = Channel(b, element, channel);
              if (Math.Abs(x - y) > Tolerance)
                faults.Add(
                  $"{group.Key} f{frame}: {clips[0]} and {code} differ on {element} {channel} ({x:0.###}, {y:0.###})"
                );
            }
        }
      }
    }
    Assert.True(faults.Count == 0, string.Join("\n", faults.Distinct()));
  }

  private static Dictionary<string, AnimationKeyFrameElement> Pose(
    Animation clip,
    int frame
  ) {
    AnimationKeyFrame? key = clip.KeyFrames.FirstOrDefault(k =>
      k.Frame == frame
    );
    return key == null
      ? []
      : new Dictionary<string, AnimationKeyFrameElement>(key.Elements);
  }

  private static double Channel(
    Dictionary<string, AnimationKeyFrameElement> pose,
    string element,
    string channel
  ) =>
    pose.TryGetValue(element, out AnimationKeyFrameElement? e)
      ? Value(e, channel) ?? 0
      : 0;
}
