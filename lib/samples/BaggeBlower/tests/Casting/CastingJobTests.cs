using System;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The sample's casting jobs at iiex's flasks.</summary>
public class CastingJobTests : LoadedTest {
  // Fails when a pattern has no job, a job names no pattern of the sample, or a job takes another metal than cast
  // iron (mutants: one job's tool, a job in pig iron).
  [Fact]
  public void Every_pattern_has_its_job_in_cast_iron() {
    TestWorld world = World;

    var jobs = CastingDump.Jobs(world, "bbm");

    Assert.Equal(13, jobs.Count);
    Assert.Equal(
      world
        .Api.World.Collectibles.Select(c => c?.Code?.ToString())
        .Where(c => c?.StartsWith("bbm:pattern-") == true)
        .Order(),
      jobs.Select(j => j.Job.Needs.Tool).Order()
    );
    Assert.All(jobs, j => Assert.Equal("castiron", j.Job.Piece.Code));
  }
}
