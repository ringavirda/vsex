using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Xunit;

namespace WasherPunch.Tests;

/// <summary>
/// The drilling machine's table after one game load: the iron row from <c>config/jobs/drill</c>, the
/// meteoric row from the mod system's contributor, and the kind from <c>config/jobmachines</c>.
/// </summary>
[Collection(WorldCollection.Name)]
public class MachiningJobTests(LoadedWorld loaded) {
  private static MachiningWork Work() =>
    (MachiningWork)JobRegistry.Shared.Schema(MachiningWork.SchemaId)!;

  private static IReadOnlyList<MachiningJob> Drill() =>
    Work().JobsOf(WasherPunchModSystem.Drill);

  [Fact]
  public void The_iron_row_comes_from_the_json_table() {
    MachiningJob job = Assert.Single(
      Drill(),
      j => j.Input == "game:metalplate-iron"
    );

    Assert.Equal("washerpunch:drilledplate-iron", job.Output);
    Assert.Equal(0, job.MinTier);
    Assert.Equal(WasherPunchModSystem.DrilledKg, job.Removed);
    Assert.Equal("wroughtiron", job.Material);
  }

  [Fact]
  public void The_meteoric_row_comes_from_the_csharp_contributor() {
    MachiningJob job = Assert.Single(
      Drill(),
      j => j.Input == "game:metalplate-meteoriciron"
    );

    Assert.Equal("washerpunch:drilledplate-meteoriciron", job.Output);
    Assert.Equal(WasherPunchModSystem.MeteoricMinTier, job.MinTier);
    Assert.Equal(WasherPunchModSystem.DrilledKg, job.Removed);
  }

  [Fact]
  public void Only_those_two_rows_are_filed_under_drill() {
    Assert.Equal(2, Drill().Count);
  }

  [Fact]
  public void Every_job_resolves_against_the_loaded_world() {
    Assert.Empty(
      MachiningJobs.Resolve(loaded.World.World.Collectibles, Drill())
    );
  }

  [Fact]
  public void The_drill_kind_declares_its_step_at_the_rated_power() {
    MachineKind? kind = Work().KindOf(WasherPunchModSystem.Drill);

    MachineKindStep step = Assert.Single(kind!.Steps);
    Assert.Equal("drill", step.Step);
    Assert.Equal(360f, step.Power);
    Assert.Equal(10.7f, kind.RatedSpeed);
    Assert.Equal("bit", step.Tooling);
  }

  [Fact]
  public void The_drill_machine_cuts_from_the_file_job_and_the_contributed_one() {
    Assert.Equal(
      [
        ("game:metalplate-iron", "washerpunch:drilledplate-iron", 0),
        (
          "game:metalplate-meteoriciron",
          "washerpunch:drilledplate-meteoriciron",
          WasherPunchModSystem.MeteoricMinTier
        ),
      ],
      Drill().Select(j => (j.Input, j.Output, j.MinTier))
    );
  }

  [Fact]
  public void The_sample_passes_the_machining_checks_that_apply() {
    TestWorld world = loaded.World;

    Assert.Empty(MachiningChecks.Offered());
    Assert.Empty(MachiningChecks.Envelopes(world));
  }
}
