using System;
using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;

namespace IronIndustryExpanded.Tests;

/// <summary>A domain's casting jobs, in a world loaded as the game loads it.</summary>
public static class CastingDump {
  /// <summary>Each casting job of <paramref name="domain"/> with the spec it builds, refilling the shared registry
  /// from the world's files.</summary>
  public static IReadOnlyList<(Job Job, MoldSpec Spec)> Jobs(
    TestWorld world,
    string domain
  ) {
    Assert(JobLoader.Load(world.Api).Errors);
    var made = new List<(Job, MoldSpec)>();
    foreach (Job job in JobRegistry.Shared.Jobs) {
      JobMachine machine = JobRegistry.Shared.Machine(job.Machine)!;
      if (
        machine.Work != CastingWork.SchemaId
        || !job.Id.StartsWith(domain + ":", StringComparison.Ordinal)
      )
        continue;
      if (
        !CastingWork.TryMold(
          job,
          machine,
          out MoldSpec? spec,
          out string? field,
          out string? error
        )
      )
        Assert([$"{job.Id}: {field}: {error}"]);
      made.Add((job, spec!));
    }
    return made;
  }

  /// <summary>The spec of the one job of <paramref name="pattern"/> at iiex's <paramref name="flask"/>.</summary>
  public static MoldSpec Spec(TestWorld world, string pattern, string flask) =>
    Xunit
      .Assert.Single(
        Jobs(world, pattern.Split(':')[0]),
        j => j.Job.Needs.Tool == pattern && j.Spec.Station == $"iiex:{flask}"
      )
      .Spec;

  private static void Assert(IReadOnlyList<string> errors) =>
    Xunit.Assert.True(errors.Count == 0, string.Join("\n  ", errors));
}
