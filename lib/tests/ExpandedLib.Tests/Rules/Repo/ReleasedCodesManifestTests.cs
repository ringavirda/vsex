using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>exlib's release seed (<see cref="ReleasedHistorySeed"/>) reaches the newest release
/// tag: a release that goes out without its row leaves the migration contract a release behind.
/// </summary>
[Trait("Needs", "checkout")]
public class ReleasedCodesManifestTests {
  private static readonly Regex ReleaseTag = new(
    @"^(?:lib/)?v(\d+\.\d+\.\d+)$"
  );

  /// <summary>The newest exlib release whose tag a checkout of this repository need not have.
  /// </summary>
  private const string LastReleaseBeforeThisRepository = "0.8.4";

  /// <summary>How <paramref name="seeded"/> falls short of the newest release among
  /// <paramref name="tags"/>, or null when it is that release or a later one not tagged yet. With no
  /// release among the tags, only <see cref="LastReleaseBeforeThisRepository"/> passes.</summary>
  /// <param name="seeded">The newest version the seed registers, or null when it registers none.
  /// </param>
  /// <param name="tags">Git tag names; only <c>lib/v&lt;major.minor.patch&gt;</c> and
  /// <c>v&lt;major.minor.patch&gt;</c> without a pre-release suffix count as a release.</param>
  public static string? NewestReleaseMismatch(
    string? seeded,
    IEnumerable<string> tags
  ) {
    var newest = tags.Select(t => ReleaseTag.Match(t))
      .Where(m => m.Success)
      .Select(m => (Tag: m.Value, Version: m.Groups[1].Value))
      .OrderBy(
        r => r.Version,
        Comparer<string>.Create(ReleasedVersions.Compare)
      )
      .LastOrDefault();
    if (newest.Tag == null)
      return seeded == LastReleaseBeforeThisRepository
        ? null
        : "no release tag lib/v<major.minor.patch> or v<major.minor.patch> among the tags, and the "
          + $"seed's newest release is {seeded ?? "(none)"}, not {LastReleaseBeforeThisRepository}; "
          + "a shallow or tagless clone has no tags: run `git fetch --tags`, or check out with "
          + "actions/checkout's fetch-depth: 0";
    if (seeded != null && ReleasedVersions.Compare(seeded, newest.Version) >= 0)
      return null;
    return $"the newest release tag is {newest.Tag} but the seed's newest release is "
      + $"{seeded ?? "(none)"}; add a ReleasedHistory row per release in between, read from its tag";
  }

  /// <summary>The <c>v*</c> and <c>lib/v*</c> tags of the git checkout at <paramref name="root"/>;
  /// empty when it carries none.</summary>
  internal static IReadOnlyList<string> Tags(string root) {
    var git = new ProcessStartInfo("git", "tag --list v* lib/v*") {
      WorkingDirectory = root,
      RedirectStandardOutput = true,
      UseShellExecute = false,
    };
    using Process process = Process.Start(git)!;
    string output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    Assert.Equal(0, process.ExitCode);
    return output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
  }

  // Fails when a release is tagged and the seed gains no row for it.
  [Fact]
  public void The_seed_reaches_the_newest_release_tag() {
    IReadOnlyList<string> tags = Tags(RepoPaths.Root);
    Premise.NotEmpty(ReleasedVersions.HighestPublished, "seeded release");
    ReleasedVersions.HighestPublished.TryGetValue("exlib", out string? seeded);

    string? mismatch = NewestReleaseMismatch(seeded, tags);

    Assert.True(mismatch == null, mismatch);
  }

  // Fails when NewestReleaseMismatch takes a pre-release or the first tag listed for the newest,
  // orders versions as text, or passes a seed behind the newest release.
  [Fact]
  [PlantedDefect(
    typeof(ReleasedCodesManifestTests),
    nameof(NewestReleaseMismatch)
  )]
  public void A_seed_behind_the_newest_release_is_named() {
    string[] tags = ["v0.9.0", "v0.10.0", "v0.10.1-preview.1", "v0.9.1"];

    string? behind = NewestReleaseMismatch("0.9.1", tags);

    Assert.NotNull(behind);
    Assert.Contains("v0.10.0", behind);
    Assert.Contains("0.9.1", behind);
    Assert.Null(NewestReleaseMismatch("0.10.0", tags));
    Assert.Null(NewestReleaseMismatch("0.11.0", tags));
    Assert.NotNull(NewestReleaseMismatch(null, tags));
    Assert.NotNull(NewestReleaseMismatch("0.10.0", ["v0.10.0-preview.1"]));
  }

  // Fails when a lib/v* tag is not listed or not read, or another product's tag counts for exlib.
  [Fact]
  public void The_seed_rule_reads_the_lib_tags_beside_the_old_ones() {
    string repo = Path.Combine(
      Path.GetTempPath(),
      "exlib_tagged_" + Guid.NewGuid().ToString("N")
    );
    Directory.CreateDirectory(repo);
    try {
      Git(repo, "init -q");
      Git(
        repo,
        "-c user.name=t -c user.email=t@t commit -q --no-gpg-sign --allow-empty -m t"
      );
      foreach (string tag in new[] { "v0.8.4", "lib/v0.9.0", "iiex/v1.0.0" })
        Git(repo, $"-c tag.gpgSign=false tag {tag}");

      IReadOnlyList<string> tags = Tags(repo);

      Assert.Contains("lib/v0.9.0", NewestReleaseMismatch("0.8.4", tags));
      Assert.Null(NewestReleaseMismatch("0.9.0", tags));
    } finally {
      // git writes its objects read-only, which Windows will not delete.
      foreach (
        string file in Directory.EnumerateFiles(
          repo,
          "*",
          SearchOption.AllDirectories
        )
      )
        File.SetAttributes(file, FileAttributes.Normal);
      Directory.Delete(repo, recursive: true);
    }
  }

  private static void Git(string root, string arguments) {
    using Process process = Process.Start(
      new ProcessStartInfo("git", arguments) { WorkingDirectory = root }
    )!;
    process.WaitForExit();
    Assert.Equal(0, process.ExitCode);
  }

  // Fails when a checkout without tags fails the seed rule before a release is made from this
  // repository, or passes a later one, or does not say how to fetch the tags.
  [Fact]
  public void A_checkout_without_tags_passes_only_the_release_made_before_it() {
    string repo = Path.Combine(
      Path.GetTempPath(),
      "exlib_tagless_" + Guid.NewGuid().ToString("N")
    );
    Directory.CreateDirectory(repo);
    try {
      using (Process init = Process.Start("git", $"init -q \"{repo}\"")!)
        init.WaitForExit();

      IReadOnlyList<string> tags = Tags(repo);

      Assert.Null(NewestReleaseMismatch("0.8.4", tags));
      string? later = NewestReleaseMismatch("0.9.0", tags);
      Assert.Contains("git fetch --tags", later);
      Assert.Contains("fetch-depth: 0", later);
    } finally {
      Directory.Delete(repo, recursive: true);
    }
  }
}
