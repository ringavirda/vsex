using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The mill's drawn clips: the gap's pose by rung, and the clips composing by addition.</summary>
public class RollingMillPoseTests {
  private static Shape LoadShape() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "rollingmill.json"
        )
      )
    )!;

  private static Animation Clip(Shape shape, string code) =>
    shape.Animations.Single(a => a.Code == code);

  // The elements a clip keys on any of its keyframes.
  private static HashSet<string> Keyed(Animation clip) =>
    [.. clip.KeyFrames.SelectMany(k => k.Elements.Keys)];

  [Fact]
  public void Each_rung_poses_its_drawn_clip() {
    Shape shape = LoadShape();
    foreach (float rung in RollingMillLayout.Rungs) {
      Animation clip = Clip(shape, MillPose.GapClip(rung));
      double lift = clip.KeyFrames[0].Elements["LiftWide"].OffsetY!.Value;
      Assert.Equal(RollingMillLayout.TopRollLift(rung), lift, 3);
    }
    foreach (string family in new[] { "flat", "grooved" }) {
      float gap = RollingMillLayout.DrawGap(family, 2f, raised: false);
      Assert.Equal("gap10", MillPose.GapClip(gap));
      Assert.Equal(
        RollingMillLayout.TopRollLift(gap),
        Clip(shape, MillPose.GapClip(gap))
          .KeyFrames[0]
          .Elements[family == "flat" ? "LiftFlat" : "LiftGrooved"]
          .OffsetY!.Value,
        3
      );
    }
  }

  // Fails when a shaft is turned over a length that bears nothing, or a seat is left as cast.
  [Theory]
  [InlineData("Shaft5", "#cast-iron-turned1")]
  [InlineData("CoreUpW", "#cast-iron-turned1")]
  [InlineData("Shaft13", "#cast-iron-turned1")]
  [InlineData("CoreDownW", "#cast-iron-turned1")]
  [InlineData("Shaft9", "#cast-iron-turned1")]
  [InlineData("Shaft9Bare", "#cast-iron1")]
  [InlineData("Shaft9Out", "#cast-iron1")]
  [InlineData("NeckDown", "#cast-iron-turned1")]
  [InlineData("NeckDownBare", "#cast-iron1")]
  [InlineData("NeckDownW", "#cast-iron1")]
  [InlineData("Shaft7", "#cast-iron-turned1")]
  [InlineData("Shaft7Bare", "#cast-iron1")]
  [InlineData("Shaft03", "#cast-iron1")]
  [InlineData("Shaft03Seat", "#cast-iron-turned1")]
  [InlineData("PinionShaftUp", "#cast-iron1")]
  [InlineData("PinionShaftUpSeat", "#cast-iron-turned1")]
  [InlineData("PinionShaftUpOut", "#cast-iron1")]
  public void A_shaft_is_turned_only_where_it_fits(string name, string texture) {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "rollingmill.json"
        )
      )
    );
    JToken element = shape
      .Descendants()
      .OfType<JObject>()
      .Single(e => e["faces"] != null && (string?)e["name"] == name);

    Assert.All(
      element["faces"]!
        .Values<JProperty>()
        .Select(f => (string?)f.Value["texture"]),
      face => Assert.Equal(texture, face)
    );
  }

  [Fact]
  public void Cycle_and_gap_clips_key_no_element_in_common() {
    Shape shape = LoadShape();
    HashSet<string> turned = Keyed(Clip(shape, MillPose.Cycle));
    Assert.NotEmpty(turned);
    foreach (string code in MillPose.GapClips) {
      HashSet<string> shared = Keyed(Clip(shape, code));
      shared.IntersectWith(turned);
      Assert.True(
        shared.Count == 0,
        $"{code} and cycle both key {string.Join(", ", shared)}"
      );
    }
  }

  [Fact]
  public void The_rolls_stand_when_the_run_stands() {
    float angle = 1.3f;
    float frame = MillPose.CycleFrame(angle);
    MillPose.CycleFrame(2.9f);
    Assert.Equal(frame, MillPose.CycleFrame(angle));
    Assert.Equal(15f, MillPose.CycleFrame(MathF.PI), 3);
    Assert.Equal(22.5f, MillPose.CycleFrame(MathF.PI / 2f), 3);
  }

  internal static BlockEntityRollingMill Mill(TestWorld? standing = null) {
    var world = standing ?? new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("n");
    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    return mill;
  }

  [Fact]
  public void A_running_pass_rumbles() {
    BlockEntityRollingMill mill = Mill();
    Assert.True(mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f));
    mill.AdvancePass(0.25f, speed: 2f);

    Assert.True(mill.IsRolling);
    Assert.True(mill.RumbleOn);
  }

  [Fact]
  public void A_stalled_pass_is_silent() {
    BlockEntityRollingMill mill = Mill();
    Assert.True(mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f));
    mill.AdvancePass(1f, speed: 0f);

    Assert.True(mill.IsStalled);
    Assert.False(mill.RumbleOn);
  }

  [Fact]
  public void An_idle_mill_is_silent() {
    BlockEntityRollingMill mill = Mill();

    Assert.False(mill.IsRolling);
    Assert.False(mill.RumbleOn);
  }
}
