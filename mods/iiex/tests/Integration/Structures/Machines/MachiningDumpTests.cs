using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every cut of the lathe, the drilling press and the shaper as their <c>config/jobs</c> files give it,
/// against a golden.</summary>
/// <remarks>Columns: machine | step | input | output xN | byproducts | diagram | material | removed kg | energy J |
/// length | across | cuts | strokes | teeth | turnAt | wear | tier | clip | input's seat, turn, carrier | output's
/// seat, turn, carrier.</remarks>
[Collection(SharedIiex.Name)]
public class MachiningDumpTests(SharedIiex shared) {
  private static readonly string[] Machines =
  [
    "iiex:lathe",
    "iiex:drillpress",
    "iiex:shaper",
  ];

  // Fails when a job's figure, piece, seat, turn, carrier or clip differs from the golden (mutant: one "removed" in
  // jobs/drillpress).
  [Fact]
  public void The_machine_tools_jobs_match_the_golden() {
    TestWorld world = shared.World;
    string[] rows = [.. Rows(world).OrderBy(r => r, StringComparer.Ordinal)];
    Assert.Equal(39, rows.Length);

    string actual = string.Join("\n", rows) + "\n";
    string file = DefinitionGoldens.SolutionRelative(
      "mods/iiex/tests/Data/goldens/machinejobs.txt"
    );
    if (DefinitionGoldens.WriteRequested) {
      File.WriteAllText(file, actual);
      return;
    }

    Assert.Equal(File.ReadAllText(file).ReplaceLineEndings("\n"), actual);
  }

  private static IEnumerable<string> Rows(TestWorld world) {
    var work = (MachiningWork)
      JobRegistry.Shared.Schema(MachiningWork.SchemaId)!;
    foreach (string machine in Machines) {
      IReadOnlyList<Job> jobs = JobRegistry.Shared.JobsOf(machine);
      Assert.All(
        jobs.Select(j => JobRegistry.Shared.Resolved(j, world.World)),
        r =>
          Assert.All(
            r.Inputs.Concat(r.Outputs).Concat(r.Byproducts),
            i => Assert.NotNull(i.ResolvedItemStack)
          )
      );
      var cuts = new TestCuts();
      cuts.Contribute([.. work.JobsOf(machine)]);
      Assert.Empty(MachiningJobs.Resolve(world.World.Collectibles, cuts.All));
      MachineKind kind = work.KindOf(machine)!;
      foreach ((Job job, MachiningJob cut) in jobs.Zip(cuts.All)) {
        JobShow show = job.Show;
        yield return Row(
          machine,
          kind,
          cut,
          new Pose(show.Seat, null, show.Carrier),
          new Pose(show.OutputSeat ?? show.Seat, show.OutputTurn, show.Carrier)
        );
      }
    }
  }

  private sealed record Pose(string? Seat, float[]? Turn, string? Carrier) {
    public override string ToString() =>
      Seat == null
        ? "-"
        : $"{Seat} {string.Join(",", (Turn ?? [0f, 0f, 0f]).Select(t => Number(t)))} {Carrier ?? "-"}";
  }

  private static string Row(
    string machine,
    MachineKind kind,
    MachiningJob job,
    Pose input,
    Pose output
  ) =>
    string.Join(
      " | ",
      machine,
      job.Step,
      job.Input,
      $"{job.Output} x{job.Count}",
      job.Byproducts.Count == 0
        ? "-"
        : string.Join(", ", job.Byproducts.Select(b => $"{b.Code} x{b.Count}")),
      job.Fixture ?? "-",
      job.ResolvedMaterial,
      Number(job.RemovedKg),
      Number(MachineCut.GameEnergy(job, kind.StepOf(job.Step)!)),
      Number(job.Length),
      Number(job.Across),
      job.Cuts.Count == 0
        ? "-"
        : string.Join(
          " ",
          job.Cuts.Select(c =>
            $"{Number(c.From)},{Number(c.To)},{Number(c.Radius)}"
          )
        ),
      Number(job.Strokes),
      Number(job.Teeth),
      Number(job.TurnAt),
      job.Wear,
      job.MinTier,
      job.Clip ?? "-",
      input,
      output
    );

  private static string Number(double? value) =>
    value?.ToString("0.####", CultureInfo.InvariantCulture) ?? "-";
}
