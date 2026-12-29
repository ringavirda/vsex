using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drilling machine's thirteen jobs as shipped: each resolves against the items and blocks it names and plays
/// the clip the drawing keys for it.</summary>
[Collection(IiexWorldCollection.Name)]
public class DrillPressJobTests : IClassFixture<IiexWorld> {
  private readonly IiexWorld _shared;

  public DrillPressJobTests(IiexWorld shared) {
    _shared = shared;
  }

  private static IReadOnlyList<MachiningJobFiles.Row> Listed() =>
    MachiningJobFiles.Of("drillpress");

  private MachiningJob Loaded(MachiningJobFiles.Row listed) =>
    Loaded(listed.Input);

  private MachiningJob Loaded(string input) =>
    MachiningJobFiles.Resolved(
      TestCuts.Shipped.All.Single(j => j.Matches("drill", input)),
      _shared.World.World
    );

  // Fails when a job's output is misspelt: its output names no item or block and the job is left unresolved
  // (mutant: one output code misspelt).
  [Fact]
  public void Every_listed_job_resolves() {
    IReadOnlyList<MachiningJobFiles.Row> listed = Listed();
    Assert.Equal(12, listed.Count);

    foreach (MachiningJobFiles.Row row in listed) {
      MachiningJob job = Loaded(row);
      Assert.NotNull(job.ResolvedMaterial);
      Assert.True(job.RemovedKg > 0f);
      var output = new AssetLocation(row.Output);
      Assert.True(
        _shared.World.World.GetItem(output) is not null
          || _shared.World.World.GetBlock(output) is not null,
        $"{output} names no item or block"
      );
    }
  }

  private const int UnitsPerCutting = 25;
  private const float UnitsPerCubicMetre = 4096f * 2.5f;

  private int Units(string code) {
    var at = new AssetLocation(code);
    CollectibleObject? found =
      _shared.World.World.GetItem(at)
      ?? (CollectibleObject?)_shared.World.World.GetBlock(at);
    return found?.Attributes?[MachiningJob.UnitsAttribute].AsInt(0) ?? 0;
  }

  // Fails when a job sheds other cuttings than the metal it removes gives, 25 u a cutting: a drilled item that keeps the casting's
  // units sheds none (mutant: a spur job's byproduct count edited, or a byproduct added to a job whose output keeps the units).
  [Fact]
  public void Each_job_sheds_the_cuttings_the_metal_it_removes_gives() {
    foreach (MachiningJobFiles.Row row in Listed()) {
      MachiningJob job = Loaded(row);
      Assert.True(
        CuttingMaterialRegistry.Shared.TryGet(
          job.ResolvedMaterial,
          out CuttingMaterial? material
        )
      );
      int ruled = (int)
        System.Math.Floor(
          job.RemovedKg / material!.Density * UnitsPerCubicMetre
        );
      int given = System.Math.Max(
        0,
        Units(job.Input) - job.Count * Units(job.Output)
      );
      int expected = System.Math.Min(ruled, given) / UnitsPerCutting;

      if (expected == 0)
        Assert.Empty(job.Byproducts);
      else
        Assert.Equal(
          [new MachiningByproduct("iiex:cuttings-castiron", expected)],
          job.Byproducts
        );
    }
  }

  private static readonly Dictionary<string, string> Clips = new() {
    ["iiex:cast-bellyhelve-propstand"] = "feed-d6",
    ["iiex:castgearblankbevel"] = "feed-bevel",
    ["iiex:castpulley-1"] = "feed-pulley1",
    ["iiex:castpulley-2"] = "feed-pulley2",
    ["iiex:castgearblankspur"] = "feed-spur",
    ["iiex:castlinegearblank-11"] = "feed-line11",
    ["iiex:castlinegearblank-16"] = "feed-line16",
  };

  // Fails when a second shipped job stops for a turn-over (mutant: a turnAt on another drill, lathe or shaper job), or
  // the 16 line gear blank's turn leaves the half (mutant: its turnAt edited).
  [Fact]
  public void Only_the_16_line_gear_blank_turns_over_at_the_half() {
    var turned = MachiningJobFiles
      .All.Where(j => j.Work["turnAt"] is not null)
      .Select(j => (j.Input, (float)j.Work["turnAt"]!))
      .ToList();

    Assert.Equal([("iiex:castlinegearblank-16", 0.5f)], turned);
    Assert.Equal(
      0.5f,
      TestCuts
        .Shipped.All.Single(j =>
          j.Matches("drill", "iiex:castlinegearblank-16")
        )
        .TurnAt
    );
    Assert.Single(TestCuts.Shipped.All, j => j.TurnAt is not null);
  }

  // Fails when a job plays another clip than its drawing keys (mutant: the prop stand given drilldown, or a line gear
  // given another line gear's clip) or a clip the shape does not have.
  [Fact]
  public void Each_job_plays_its_clip() {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "drillingpress.json"
        )
      )
    );
    string[] drawn = [.. shape["animations"]!.Select(a => (string)a["code"]!)];

    foreach (MachiningJobFiles.Row row in Listed()) {
      string input = row.Input;
      string expected = Clips.GetValueOrDefault(input, "drilldown");
      Assert.Equal(expected, Loaded(row).Clip);
      Assert.Contains(expected, drawn);
    }
  }

  private double Seconds(string input) {
    MachineKindStep step = LatheStationTests
      .Kind("iiex:drillpress")
      .StepOf("drill")!;
    MachiningJob job = Loaded(input);
    return MachineCut.JobSeconds(
      MachineCut.Energy(job, step.Motion),
      step.Power
    );
  }

  // Fails when the pinion blank's eye takes another time than the job rule gives its drawn hole (mutant: one row's removed edited).
  [Fact]
  public void Pinion_blank_eye_takes_2_2_s() =>
    Assert.Equal(2.2, Seconds("iiex:castgearblankpinion"), 0.1);

  // Fails when the cam ring's eye takes another time than the job rule gives its drawn hole (mutant: one row's removed edited).
  [Fact]
  public void Cam_ring_eye_takes_1_3_s() =>
    Assert.Equal(1.3, Seconds("iiex:cast-bellyhelve-camring"), 0.1);

  // Fails when a job takes another time than the job rule gives its drawn hole (mutant: one new row's removed edited).
  [Theory]
  [InlineData("iiex:castgearblankbevel", 4.06)]
  [InlineData("iiex:castpulley-1", 4.37)]
  [InlineData("iiex:castpulley-2", 1.70)]
  [InlineData("iiex:castgearblankspur", 3.97)]
  [InlineData("iiex:castlinegearblank-11", 5.39)]
  [InlineData("iiex:castlinegearblank-16", 5.88)]
  public void Each_new_job_takes_the_time_its_hole_gives(
    string input,
    double seconds
  ) => Assert.Equal(seconds, Seconds(input), 0.02);

  // Fails when the press cannot mount a piece of a job, input or output: the kind has no mount for it (mutant: the
  // "seat" of one job dropped).
  [Fact]
  public void Every_job_piece_has_a_mount() {
    MachineKind kind = LatheStationTests.Kind("iiex:drillpress");
    foreach (MachiningJobFiles.Row row in Listed()) {
      if (row.Input is "iiex:castshaft-faced")
        continue;
      Assert.Contains(kind.Mounts, m => m.Item == row.Input);
      Assert.Contains(kind.Mounts, m => m.Item == row.Output);
    }
  }

  // Fails when a job removes other metal than its drawn hole's volume, voxels at 1/4096 m3 and the metal's density
  // (mutant: one row's removed edited).
  [Theory]
  [InlineData("iiex:castshaft-faced", 2.33, 7200)]
  [InlineData("iiex:castgearblankpinion", 16.50, 7200)]
  [InlineData("iiex:cast-bellyhelve-camring", 5.41, 7200)]
  [InlineData("iiex:cast-bellyhelve-propstand", 1.60, 7200)]
  [InlineData("iiex:cast-flywheel-boss", 2.98, 7200)]
  [InlineData("iiex:rollingmill-nutplateblank", 2.0, 7810)]
  [InlineData("iiex:castgearblankbevel", 54.6, 7200)]
  [InlineData("iiex:castpulley-1", 63.1984, 7200)]
  [InlineData("iiex:castpulley-2", 9.5744, 7200)]
  [InlineData("iiex:castgearblankspur", 52.1, 7200)]
  [InlineData("iiex:castlinegearblank-11", 96.0, 7200)]
  [InlineData("iiex:castlinegearblank-16", 114.5, 7200)]
  public void Each_job_removes_its_drawn_hole(
    string input,
    double voxels,
    double density
  ) => Assert.Equal(voxels / 4096 * density, Loaded(input).RemovedKg, 3);

  // Fails when the faced shaft yields another output than the main shaft block (mutant: output castshaft).
  [Fact]
  public void Faced_shaft_gives_the_main_shaft_block() =>
    Assert.Equal(
      "iiex:mpenergy-shaft-main-ns",
      TestCuts
        .Shipped.All.Single(j => j.Matches("drill", "iiex:castshaft-faced"))
        .Output
    );
}
