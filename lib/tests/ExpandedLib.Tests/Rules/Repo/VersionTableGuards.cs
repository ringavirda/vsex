using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><c>versions.json</c> is the one tracked place that names a game version: no code or
/// build file repeats one, and each mod's <c>game</c> dependency is the series floor. Prose,
/// comments, tests, fixtures, assets, package locks and the wiki are not read.</summary>
[Trait("Needs", "checkout")]
public class VersionTableGuards {
  private static readonly Regex GameVersion = new(
    @"(?<![\d.])(1\.22\.\d+|1\.2[01](\.\d+)?)(?![\d])"
  );

  private static readonly HashSet<string> Scanned = new(
    StringComparer.OrdinalIgnoreCase
  )
  {
    "",
    ".cs",
    ".csproj",
    ".json",
    ".props",
    ".ps1",
    ".py",
    ".runsettings",
    ".sh",
    ".slnx",
    ".targets",
    ".yaml",
    ".yml",
  };

  private static readonly string[] UnreadFolders =
  [
    "assets",
    "castings",
    "tests",
    "wiki",
  ];

  // Literals that are not the built version: a released folder, examples.
  private static readonly (string File, string Literal)[] Allowed =
  [
    ("tools/exmod/exmod/provision.ps1", "1.22.3"),
    ("tools/exmod/tools/gen-released-codes.py", "1.22.0"),
    ("tools/exmod/tools/patch-api.cs", "1.22.6"),
  ];

  /// <summary>Whether the guard reads the tracked file at <paramref name="path"/>.</summary>
  /// <param name="path">Repository-relative, with forward slashes.</param>
  public static bool Reads(string path) {
    string[] parts = path.Split('/');
    string name = parts[^1];
    return path != "versions.json"
      && name != "modinfo.json"
      && name != "pnpm-lock.yaml"
      && !name.StartsWith("test_", StringComparison.Ordinal)
      && Scanned.Contains(Path.GetExtension(name))
      && !parts[..^1]
        .Any(p =>
          UnreadFolders.Contains(p)
          || p.EndsWith(".Tests", StringComparison.Ordinal)
        );
  }

  /// <summary>The game version literals <paramref name="text"/> holds outside its comments.
  /// </summary>
  /// <param name="path">Names the comment syntax by its extension.</param>
  /// <param name="text">The file's content.</param>
  /// <returns>The literals in text order, repeats kept.</returns>
  public static IReadOnlyList<string> Literals(string path, string text) {
    string code = Path.GetExtension(path) switch {
      ".cs" => Regex.Replace(
        text,
        @"^\s*(//|/\*|\*).*$",
        "",
        RegexOptions.Multiline
      ),
      ".csproj" or ".props" or ".targets" or ".slnx" or ".runsettings" =>
        Regex.Replace(text, @"<!--.*?-->", "", RegexOptions.Singleline),
      _ => Regex.Replace(text, @"^\s*#.*$", "", RegexOptions.Multiline),
    };
    return [.. GameVersion.Matches(code).Select(m => m.Value)];
  }

  private static IReadOnlyList<string> Tracked() {
    using var git = Process.Start(
      new ProcessStartInfo("git", ["ls-files", "-z"]) {
        WorkingDirectory = RepoPaths.Root,
        RedirectStandardOutput = true,
      }
    )!;
    string listed = git.StandardOutput.ReadToEnd();
    git.WaitForExit();
    Assert.Equal(0, git.ExitCode);
    return Premise.NotEmpty(
      listed.Split('\0', StringSplitOptions.RemoveEmptyEntries),
      "tracked files"
    );
  }

  private static string Read(string path) =>
    File.ReadAllText(Path.Combine(RepoPaths.Root, path));

  [Fact]
  public void No_tracked_file_outside_the_version_table_names_a_game_version() {
    var found = Tracked()
      .Where(Reads)
      .SelectMany(f => Literals(f, Read(f)).Select(l => (File: f, Literal: l)))
      .Distinct()
      .ToList();

    FindingLists.Assert(
      found.Except(Allowed).Select(x => $"{x.File}: {x.Literal}"),
      new Dictionary<string, string>(),
      new Dictionary<string, string>()
    );
    Assert.Empty(Allowed.Except(found));
  }

  [Fact]
  public void Every_mod_depends_on_the_floor_of_the_version_table() {
    using var table = JsonDocument.Parse(Read("versions.json"));
    string floor =
      table.RootElement.GetProperty("game").GetProperty("series")[0].GetString()
      + ".0";

    var mods = Tracked()
      .Where(f =>
        Path.GetFileName(f) == "modinfo.json"
        && !f.Contains("/tests/")
        && !f.Contains(".Tests/")
      )
      .ToList();
    var stale = Premise
      .NotEmpty(mods, "modinfo files")
      .Select(f =>
        (
          File: f,
          Game: Regex
            .Match(Read(f), @"""game""\s*:\s*""([^""]*)""")
            .Groups[1]
            .Value
        )
      )
      .Where(m => m.Game != floor)
      .Select(m => $"{m.File}: game '{m.Game}', the table's floor is {floor}");
    Assert.Empty(stale);
  }

  // Fails when a mod's modinfo and the table disagree, or a mod of exmod.json is no product of the table.
  [Fact]
  public void Every_mod_carries_its_version_of_the_version_table() {
    using var table = JsonDocument.Parse(Read("versions.json"));
    JsonElement products = table.RootElement.GetProperty("products");
    Assert.All(
      Premise.NotEmpty(RepoManifest.Mods.Keys, "mods of exmod.json"),
      id => {
        using var info = JsonDocument.Parse(
          File.ReadAllText(Path.Combine(RepoPaths.Src(id), "modinfo.json"))
        );
        Assert.True(products.TryGetProperty(id, out JsonElement version), id);
        Assert.Equal(
          version.GetString(),
          info.RootElement.GetProperty("version").GetString()
        );
      }
    );
  }

  // Fails when a mod's modinfo asks for a later version of a mod here than that mod's own; a published mod keeps the
  // version it was released with.
  [Fact]
  public void No_mod_depends_on_a_version_above_the_one_beside_it() {
    using var table = JsonDocument.Parse(Read("versions.json"));
    JsonElement products = table.RootElement.GetProperty("products");
    var stale = new List<string>();
    int read = 0;
    foreach (string id in RepoManifest.Mods.Keys) {
      using var info = JsonDocument.Parse(
        File.ReadAllText(Path.Combine(RepoPaths.Src(id), "modinfo.json"))
      );
      foreach (
        JsonProperty needs in info
          .RootElement.GetProperty("dependencies")
          .EnumerateObject()
          .Where(d => RepoManifest.Mods.ContainsKey(d.Name))
      ) {
        read++;
        if (
          ReleasedVersions.Compare(
            needs.Value.GetString()!,
            products.GetProperty(needs.Name).GetString()!
          ) > 0
        )
          stale.Add($"{id}: {needs.Name} {needs.Value.GetString()}");
      }
    }
    Assert.NotEqual(0, read);
    Assert.Empty(stale);
  }

  // Fails when Literals passes a current or older version, reads a comment, or takes another
  // number for a version.
  [Fact]
  [PlantedDefect(typeof(VersionTableGuards), nameof(Literals))]
  public void A_planted_version_is_named() {
    Assert.Equal(
      ["1.22.7", "1.21", "1.20.12"],
      Literals(
        "a.yml",
        "# 1.22.1\nVS: \"1.22.7\"\nx: '1.22'\ny: 1.21\nz: 1.20.12\nw: 11.21 0.1.21 1.219"
      )
    );
    Assert.Equal(["1.21"], Literals("a.props", "<!--\n 1.20 -->\n<A>1.21</A>"));
    Assert.Equal(["1.22.3"], Literals("a.cs", "  /// 1.21\n  V = \"1.22.3\";"));
  }

  // Fails when Reads passes over a workflow or a build file, or takes in the table, a test or
  // prose.
  [Fact]
  public void The_guard_reads_code_and_build_files() {
    Assert.All(
      [
        ".github/workflows/lib.yml",
        "Directory.Build.props",
        "lib/src/A.cs",
        "tools/workspace/lane",
      ],
      p => Assert.True(Reads(p), p)
    );
    Assert.All(
      [
        "versions.json",
        "mods/iiex/src/modinfo.json",
        "lib/tests/A/B.cs",
        "tools/verify/ExlibVerify.Tests/B.cs",
        "tools/exmod/tools/test_a.py",
        "mods/iiex/assets/iiex/a.json",
        "README.md",
        "tools/shapes/viewer/pnpm-lock.yaml",
      ],
      p => Assert.False(Reads(p), p)
    );
  }
}
