using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's jobs as shipped: each resolves to its output and plays the clip of its own travel.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShaperJobTests : IClassFixture<IiexWorld> {
  private readonly IiexWorld _shared;

  public ShaperJobTests(IiexWorld shared) {
    _shared = shared;
  }

  private static readonly (
    string Step,
    string Input,
    string Output,
    string Clip
  )[] Jobs =
  [
    ("slot", "iiex:gearblanksmall-drilled", "iiex:pinion", "feed-arbor-pinion"),
    ("slot", "iiex:gearblankspur-drilled", "iiex:spurgear", "feed-arbor-spur"),
    (
      "slot",
      "iiex:gearblankbevel-turned",
      "iiex:bevelgear",
      "feed-arbor-bevel"
    ),
    (
      "slot",
      "iiex:linegearblank-11-drilled",
      "iiex:linegear-11-main",
      "feed-arbor-l11"
    ),
    (
      "slot",
      "iiex:linegearblank-16-drilled",
      "iiex:linegear-16-main",
      "feed-arbor-l16"
    ),
    (
      "slot",
      "iiex:linegearblank-21-drilled",
      "iiex:linegear-21-main",
      "feed-arbor-l21"
    ),
    ("plane", "iiex:castshaft", "iiex:castshaft-faced", "feed-lapfaces"),
    (
      "plane",
      "iiex:cast-bellyhelve-standard",
      "iiex:bellyhelve-standard",
      "feed-joints"
    ),
    (
      "slot",
      "iiex:bored-bellyhelve-camring",
      "iiex:bellyhelve-camring",
      "feed-camring"
    ),
    ("slot", "iiex:bored-flywheel-boss", "iiex:flywheel-boss", "feed-boss"),
    ("slot", "iiex:bored-pulley-1", "iiex:pulley-1-main", "feed-pulley1"),
    ("slot", "iiex:bored-pulley-2", "iiex:pulley-2-main", "feed-pulley2"),
    (
      "slot",
      "iiex:bored-flywheellarge-boss",
      "iiex:flywheellarge-boss",
      "feed-bosslarge"
    ),
    (
      "plane",
      "iiex:rollingmill-screwboxblank-threaded",
      "iiex:rollingmill-screwbox",
      "feed-screwbox"
    ),
    (
      "plane",
      "iiex:cast-rollingmill-chock",
      "iiex:shaped-rollingmill-chock",
      "feed-chock"
    ),
  ];

  private MachiningJob JobOf(string step, string input) =>
    MachiningJobFiles.Resolved(
      TestCuts.Shipped.All.Single(j => j.Matches(step, input)),
      _shared.World.World
    );

  // Fails when a listed job names an output the world does not have: it resolves to no removed mass or material (mutant: an output code misspelt in shaper.json).
  [Fact]
  public void Every_listed_job_resolves() {
    foreach (var (step, input, output, _) in Jobs) {
      MachiningJob job = JobOf(step, input);
      Assert.Equal(output, job.Output);
      Assert.True(job.RemovedKg > 0f, input);
      Assert.NotNull(job.ResolvedMaterial);
    }
  }

  // Fails when a gear job strokes another number of times than the gear has teeth, counted from its item shape (mutant: the pinion's strokes 8).
  [Theory]
  [InlineData("iiex:pinion", "gearpinion", "Teeth")]
  [InlineData("iiex:spurgear", "gearspur", "Teeth")]
  [InlineData("iiex:bevelgear", "gearbevel", "Teeth")]
  [InlineData("iiex:linegear-11-main", "linegear-11-main", "Wheel/Teeth")]
  [InlineData("iiex:linegear-16-main", "linegear-16-main", "Wheel/Teeth")]
  [InlineData("iiex:linegear-21-main", "linegear-21-main", "Wheel/Teeth")]
  public void Each_gear_job_strokes_once_a_tooth(
    string output,
    string shapeFile,
    string group
  ) {
    var shape = JObject.Parse(
      _shared
        .World.Api.Assets.Get(
          new AssetLocation($"iiex:shapes/item/{shapeFile}.json")
        )
        .ToText()
    );
    JToken teeth = null!;
    JToken level = shape;
    foreach (string name in group.Split('/')) {
      teeth = level[level == shape ? "elements" : "children"]!.Single(e =>
        (string)e["name"]! == name
      );
      level = teeth;
    }

    MachiningJob job = TestCuts.Shipped.All.Single(j =>
      j.Output == output && j.Step == "slot"
    );

    Assert.Equal(teeth["children"]!.Count(), job.Strokes);
  }

  // Fails when a keyway job removes another mass than its drawn slot: depth 0.15 and width 0.5 per unit of bore radius,
  // along the eye (mutant: a removed value edited in shaper.json).
  [Theory]
  [InlineData("iiex:bored-flywheel-boss", 0.3 * 1.0 * 5.0)]
  [InlineData("iiex:bored-pulley-1", 0.3 * 1.0 * 5.0)]
  [InlineData("iiex:bored-pulley-2", 0.15 * 0.5 * 3.0)]
  [InlineData("iiex:bored-flywheellarge-boss", 0.3 * 1.0 * 11.0)]
  public void Each_keyway_removes_its_drawn_slot(string input, double voxels) =>
    Assert.Equal(voxels / 4096 * 7200, JobOf("slot", input).RemovedKg, 3);

  // Fails when a job's input or output has no mount on the shaper, so the piece cannot be clicked in or shown cut (mutant: the "seat" of a bored piece's job dropped).
  [Fact]
  public void Every_job_piece_mounts_on_an_anchor() {
    MachineKind kind = LatheStationTests.Kind("iiex:shaper");
    foreach (var (_, input, output, _) in Jobs) {
      Assert.Contains(kind.Mounts, m => m.Item == input);
      Assert.Contains(kind.Mounts, m => m.Item == output);
    }
  }

  // Fails when a job plays another clip than its own travel: the shaper's idle or drive clip, or one the shape lacks (mutant: S5 given cycle).
  [Fact]
  public void Each_job_plays_its_clip() {
    var shape = JObject.Parse(
      _shared
        .World.Api.Assets.Get(
          new AssetLocation("iiex:shapes/forming/shaper.json")
        )
        .ToText()
    );
    string[] clips = [.. shape["animations"]!.Select(a => (string)a["code"]!)];
    foreach (var (step, input, _, clip) in Jobs) {
      string? played = JobOf(step, input).Clip;
      Assert.Equal(clip, played);
      Assert.Contains(played, clips);
    }
  }
}
