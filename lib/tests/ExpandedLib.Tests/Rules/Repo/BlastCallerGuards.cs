using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Every mod and sample of the tree whose source blows an air main runs <see cref="BlastGaugeLaw"/> in its
/// tests; the law itself then finds a caller it does not judge.</summary>
public class BlastCallerGuards {
  private static IEnumerable<string> Projects() =>
    new[] { "mods", "lib/samples" }
      .Select(folder => Path.Combine(RepoPaths.Root, folder))
      .Where(Directory.Exists)
      .SelectMany(Directory.EnumerateDirectories);

  private static bool Holds(string project, string folder, string text) =>
    Directory.Exists(Path.Combine(project, folder))
    && Directory
      .EnumerateFiles(
        Path.Combine(project, folder),
        "*.cs",
        SearchOption.AllDirectories
      )
      .Where(file => !file.Contains("/obj/") && !file.Contains(@"\obj\"))
      .Any(file => File.ReadAllText(file).Contains(text));

  /// <summary>The folders of <paramref name="projects"/> whose <c>src</c> blows an air main and whose <c>tests</c>
  /// never run <see cref="BlastGaugeLaw"/>.</summary>
  public static IReadOnlyList<string> Unjudged(IEnumerable<string> projects) =>
    [
      .. projects.Where(project =>
        Holds(project, "src", "BlastMain.Blow(")
        && !Holds(project, "tests", "BlastGaugeLaw.Run(")
      ),
    ];

  [Fact]
  public void Every_blowing_mod_runs_the_blast_gauge_law() {
    IReadOnlyList<string> projects = Premise.NotEmpty(
      [.. Projects()],
      "mods and samples"
    );

    Assert.True(
      projects.Count(p => Holds(p, "src", "BlastMain.Blow(")) >= 3,
      "fewer blowing mods than the tree holds"
    );
    Assert.Empty(Unjudged(projects));
  }

  // Fails when Unjudged passes a mod with no test of the law, or names one that has it.
  [Fact]
  [PlantedDefect(typeof(BlastCallerGuards), nameof(Unjudged))]
  public void A_blowing_mod_without_the_law_is_found() {
    string root = Directory.CreateTempSubdirectory("blast").FullName;
    try {
      foreach (string mod in new[] { "judged", "unjudged" }) {
        string src = Path.Combine(root, mod, "src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "A.cs"), "BlastMain.Blow(main);");
      }
      string tests = Path.Combine(root, "judged", "tests");
      Directory.CreateDirectory(tests);
      File.WriteAllText(Path.Combine(tests, "B.cs"), "BlastGaugeLaw.Run(w);");

      Assert.Equal(
        [Path.Combine(root, "unjudged")],
        Unjudged(Directory.EnumerateDirectories(root))
      );
    } finally {
      Directory.Delete(root, true);
    }
  }
}
