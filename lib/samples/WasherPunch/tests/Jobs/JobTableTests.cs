using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using Xunit;

namespace WasherPunch.Tests;

/// <summary>
/// The press's jobs after one game load, read from <c>config/jobs/press/</c>.
/// </summary>
[Collection(WorldCollection.Name)]
public class JobTableTests(LoadedWorld loaded) {
  private static IReadOnlyList<StrokeJob> Loaded() =>
    [
      .. JobRegistry
        .Shared.JobsOf(WasherPunchModSystem.Machine)
        .Select(StrokeJob.Of),
    ];

  [Fact]
  public void The_iron_row_comes_from_its_job_file() {
    StrokeJob job = Assert.Single(
      Loaded(),
      j => j.Input == "game:metalplate-iron"
    );

    Assert.Equal("washerpunch:washer-iron", job.Output);
    Assert.Equal(20, job.Count);
    Assert.Equal(20, job.Strokes);
  }

  [Fact]
  public void The_copper_row_comes_from_its_job_file() {
    StrokeJob job = Assert.Single(
      Loaded(),
      j => j.Input == "game:metalplate-copper"
    );

    Assert.Equal("washerpunch:washer-copper", job.Output);
    Assert.Equal(WasherPunchModSystem.WashersPerPlate, job.Count);
    Assert.Equal(WasherPunchModSystem.WashersPerPlate, job.Strokes);
  }

  [Fact]
  public void Only_those_two_rows_are_filed_under_the_press() {
    Assert.Equal(2, Loaded().Count);
  }
}
