using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>No tracked file names a path outside the repository or the private one beside it, but for the
/// files <c>lib/tests/tree-boundary-allowlist.txt</c> lists, each of which must still do so. This file, which
/// spells the paths it looks for, is not read.</summary>
[Trait("Needs", "checkout")]
public class TreeBoundaryLaw {
  private const string Self =
    "lib/tests/ExpandedLib.Tests/Rules/Repo/TreeBoundaryLaw.cs";

  private const string Allowlist = "lib/tests/tree-boundary-allowlist.txt";

  private static readonly Regex Outside = new(@"~/src|/home/|vsex-private");

  // The workspace folder by name; a repository address of the same spelling is not a path.
  private static readonly Regex Workspace = new(@"(?<!://\S*)modding-vsex/");

  private static readonly Regex Dotted = new(@"[\w.\-/\\]*\.\.[\w.\-/\\]*");

  [Fact]
  public void No_tracked_file_leaves_the_tree() {
    var offences = new Dictionary<string, IReadOnlyList<string>>();
    foreach (string file in Premise.NotEmpty(Tracked(), "tracked files")) {
      string path = Path.Combine(RepoPaths.Root, file);
      if (file == Self || !File.Exists(path))
        continue;
      byte[] bytes = File.ReadAllBytes(path);
      if (Array.IndexOf(bytes, (byte)0) >= 0)
        continue;
      IReadOnlyList<string> found = Offences(
        file,
        Encoding.UTF8.GetString(bytes)
      );
      if (found.Count > 0)
        offences[file] = found;
    }

    Assert.Empty(
      Findings(
        offences,
        Entries(File.ReadAllLines(Path.Combine(RepoPaths.Root, Allowlist)))
      )
    );
  }

  private static IReadOnlyList<string> Tracked() {
    var start = new ProcessStartInfo("git", ["ls-files", "-z"]) {
      WorkingDirectory = RepoPaths.Root,
      RedirectStandardOutput = true,
      StandardOutputEncoding = Encoding.UTF8,
    };
    using Process git = Process.Start(start)!;
    string listed = git.StandardOutput.ReadToEnd();
    git.WaitForExit();
    Assert.Equal(0, git.ExitCode);
    return listed.Split('\0', StringSplitOptions.RemoveEmptyEntries);
  }

  /// <summary>Each <c>line: text</c> of <paramref name="text"/> that leaves the tree, a relative path
  /// counted from the folder of <paramref name="file"/> ('/'-separated, repo-relative).</summary>
  public static IReadOnlyList<string> Offences(string file, string text) {
    int depth = file.Count(c => c == '/');
    var found = new List<string>();
    string[] lines = text.Split('\n');
    for (int i = 0; i < lines.Length; i++)
      foreach (
        string named in Outside
          .Matches(lines[i])
          .Concat(Workspace.Matches(lines[i]))
          .Select(m => m.Value)
          .Concat(
            Dotted
              .Matches(lines[i])
              .Select(m => m.Value)
              .Where(path => Climbs(path, depth))
          )
      )
        found.Add($"{i + 1}: {named}");
    return found;
  }

  // Whether path, walked from a folder depth levels below the root, ever stands above the root. A bare ".."
  // with no separator is a range or a spread, not a path.
  private static bool Climbs(string path, int depth) {
    string[] segments = path.Split('/', '\\');
    if (segments.Length == 1)
      return false;
    foreach (string segment in segments) {
      if (segment == "..")
        depth--;
      else if (segment is not ("" or "."))
        depth++;
      if (depth < 0)
        return true;
    }
    return false;
  }

  /// <summary>The list's paths: its lines that are neither blank nor a <c>#</c> comment.</summary>
  private static IReadOnlyList<string> Entries(IEnumerable<string> lines) =>
    [
      .. lines
        .Select(l => l.Trim())
        .Where(l => l.Length > 0 && !l.StartsWith('#')),
    ];

  /// <summary>Each offence of a file the list does not name, and each listed path that offends no
  /// longer.</summary>
  public static IReadOnlyList<string> Findings(
    IReadOnlyDictionary<string, IReadOnlyList<string>> offences,
    IReadOnlyList<string> listed
  ) =>
    [
      .. offences
        .Where(f => !listed.Contains(f.Key))
        .SelectMany(f => f.Value.Select(o => $"{f.Key}:{o}")),
      .. listed
        .Where(entry => !offences.ContainsKey(entry))
        .Select(entry => $"{entry}: listed and offends nothing; remove it"),
    ];

  // Each row is caught by one rule alone and fails when that rule is dropped.
  [Theory]
  [PlantedDefect(typeof(TreeBoundaryLaw), nameof(Offences))]
  [InlineData("see ~/src/notes", "~/src")]
  [InlineData("/home/someone/x.json", "/home/")]
  [InlineData("cd vsex-private", "vsex-private")]
  [InlineData("src/modding-vsex/exlib", "modding-vsex/")]
  [InlineData("\"../../../workbench/x.json\"", "../../../workbench/x.json")]
  [InlineData(@"..\..\..\x.json", @"..\..\..\x.json")]
  [InlineData("GetFullPath('$(Here)/../../..')", "/../../..")]
  [InlineData("a/../../../../x", "a/../../../../x")]
  public void A_path_out_of_the_tree_is_named(string line, string named) =>
    Assert.Equal([$"2: {named}"], Offences("lib/tests/f.json", $"\n{line}"));

  // Each row fails when its rule takes more than a way out: a path reaching the root and no higher, a
  // repository address, a range, a spread.
  [Theory]
  [InlineData("../../x.json")]
  [InlineData("../sib/../../x.json")]
  [InlineData("https://github.com/someone/modding-vsex/releases")]
  [InlineData("[.. names]")]
  [InlineData("lines[1..]")]
  [InlineData("and so on...")]
  public void A_path_inside_the_tree_is_accepted(string line) =>
    Assert.Empty(Offences("lib/tests/f.json", line));

  // Fails when a bare ".." is walked as a path, which leaves the tree from a file at its root.
  [Fact]
  public void A_range_or_spread_in_a_root_file_is_accepted() =>
    Assert.Empty(Offences("f.cs", "[.. names] a[..]"));

  // Fails when a listed file's offences are still reported, an unlisted file's are not, a listed path that
  // offends nothing passes, or a comment line is read as a path.
  [Fact]
  [PlantedDefect(typeof(TreeBoundaryLaw), nameof(Findings))]
  public void The_list_excuses_its_files_and_nothing_else() {
    var offences = new Dictionary<string, IReadOnlyList<string>> {
      ["tools/listed"] = ["1: a"],
      ["tools/unlisted"] = ["2: b"],
    };

    Assert.Equal(
      [
        "tools/unlisted:2: b",
        "tools/clean: listed and offends nothing; remove it",
      ],
      Findings(
        offences,
        Entries(["# tools", "", "tools/listed", "  tools/clean  "])
      )
    );
  }
}
