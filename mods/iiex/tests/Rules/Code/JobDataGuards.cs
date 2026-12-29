using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The jobs of a machine live in its <c>config/jobs</c> files alone: no iiex source builds a job or a step of
/// one, or names one, and no craft-sequence file or grid recipe repeats one.</summary>
public class JobDataGuards {
  private static readonly Regex Built = new(
    @"\bnew\s+(Job|JobStack|JobPose|JobShow|JobNeeds|CraftStep|CraftSequence|CraftSequenceSet)\s*[({]"
  );

  private static string Config(string folder) =>
    Path.Combine(RepoPaths.Assets("iiex"), "config", folder);

  private static IReadOnlyList<JObject> Files(string folder) =>
    Premise.NotEmpty(
      Directory
        .EnumerateFiles(Config(folder), "*.json", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(f => JObject.Parse(File.ReadAllText(f))),
      folder + " files"
    );

  // Every id and alias of the job files, without its domain.
  private static string[] Names() =>
    [
      .. Files("jobs")
        .SelectMany(j =>
          new[] { (string)j["id"]! }.Concat(
            j["aliases"]?.Select(a => (string)a!) ?? []
          )
        )
        .Select(n => n[(n.IndexOf(':') + 1)..]),
    ];

  /// <summary>What <paramref name="source"/> holds of a job: each type of one it builds, then each of
  /// <paramref name="names"/> it writes, ignoring case.</summary>
  public static IEnumerable<string> Findings(
    string file,
    string source,
    string[] names
  ) =>
    Built
      .Matches(source)
      .Select(m => $"{file}: builds a {m.Groups[1].Value}")
      .Concat(
        names
          .Where(n => source.Contains(n, StringComparison.OrdinalIgnoreCase))
          .Select(n => $"{file}: names the job {n}")
      );

  // Fails when a pose, a step or a whole job is built in an iiex source, or one job is told apart there by its name.
  [Fact]
  public void No_source_holds_a_job() {
    string src = Path.Combine(RepoPaths.Mod("iiex"), "src");
    string[] names = Names();

    Assert.Empty(
      Premise
        .NotEmpty(
          Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories),
          "iiex sources"
        )
        .SelectMany(f =>
          Findings(Path.GetRelativePath(src, f), File.ReadAllText(f), names)
        )
    );
  }

  // Fails when a source that builds a pose or names a job by its id or its older name is not found.
  [Theory]
  [InlineData(
    "new JobPose([1, 2, 3], [0, 0, 0], null)",
    "a.cs: builds a JobPose"
  )]
  [InlineData("new CraftStep(\"game:chisel-*\")", "a.cs: builds a CraftStep")]
  [InlineData("key == \"iiex:t/boss\"", "a.cs: names the job t/boss")]
  [InlineData(
    "r.Name(\"Boss (at the Vice)\")",
    "a.cs: names the job boss (at the vice)"
  )]
  [InlineData("JobPose pose = route.Job.Show.Pose;", null)]
  [PlantedDefect(typeof(JobDataGuards), nameof(Findings))]
  public void A_planted_job_is_found(string source, string? finding) =>
    Assert.Equal(
      finding == null ? [] : [finding],
      Findings("a.cs", source, ["t/boss", "boss (at the vice)"])
    );

  // Fails when a craft-sequence file declares routes for a machine that works jobs, so its routes stand in two formats.
  [Fact]
  public void No_craft_sequence_file_names_a_job_machine() {
    string[] machines =
    [
      .. Files("jobmachines").Select(m => (string)m["machine"]!),
    ];

    Assert.DoesNotContain(
      Files("craftsequences"),
      s =>
        machines.Any(m =>
          (string)s["machine"]! == m
          || (string)s["machine"]! == m[(m.IndexOf(':') + 1)..]
        )
    );
  }
}
