using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every placement of an iiex block, by stand and face, in the clear and into a taken cell, against the
/// recorded lines of goldens/placements, one file per blocktype.</summary>
[Collection(HarmonyCollection.Name)]
public class PlacementDumpTests(ITestOutputHelper output) {
  // Fails when a placement lands another variant or cell, is refused with another code, or meets a wall, a player or
  // an animal otherwise (mutant: the north stand moved to the east).
  [Fact]
  public void Every_placement_is_as_recorded() {
    using var fixture = new HarmonyFixture(
      "iiex.placementdump",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare,
      BlockLawGuards.Defs.Value.OfType<ExItemDef>()
    );
    SortedDictionary<string, List<string>> dump = PlacementDump.Run(
      world,
      "iiex"
    );
    string folder = DefinitionGoldens.SolutionRelative(
      "mods/iiex/tests/Data/goldens/placements"
    );

    if (DefinitionGoldens.WriteRequested) {
      Directory.CreateDirectory(folder);
      foreach (string old in Directory.GetFiles(folder, "*.txt"))
        File.Delete(old);
      foreach ((string type, List<string> lines) in dump)
        File.WriteAllText(
          Path.Combine(folder, type + ".txt"),
          string.Join("\n", lines) + "\n"
        );
      return;
    }

    Premise.NotEmpty(dump, "iiex placement dump");
    List<string> moved = Moved(dump, folder);
    foreach (string line in moved.Take(200))
      output.WriteLine(line);
    Assert.Empty(moved);
  }

  /// <summary>How <paramref name="dump"/> differs from the files of <paramref name="folder"/>, one line each:
  /// a line only recorded, a line only dumped, or a file of no dumped blocktype.</summary>
  public static List<string> Moved(
    SortedDictionary<string, List<string>> dump,
    string folder
  ) {
    var moved = new List<string>();
    foreach ((string type, List<string> lines) in dump) {
      string file = Path.Combine(folder, type + ".txt");
      string[] recorded = File.Exists(file) ? File.ReadAllLines(file) : [];
      moved.AddRange(recorded.Except(lines).Select(l => $"{type} - {l}"));
      moved.AddRange(lines.Except(recorded).Select(l => $"{type} + {l}"));
    }
    moved.AddRange(
      Directory
        .GetFiles(folder, "*.txt")
        .Select(f => Path.GetFileNameWithoutExtension(f))
        .Where(type => !dump.ContainsKey(type))
        .Select(type => $"{type}.txt records a blocktype that is not placed")
    );
    return moved;
  }

  // Fails when a changed line or a file of no placed blocktype passes (mutant: the recorded-only lines dropped).
  [Fact]
  [PlantedDefect(typeof(PlacementDumpTests), nameof(Moved))]
  public void A_moved_placement_and_a_stray_record_are_found() {
    string folder = Directory.CreateTempSubdirectory("placements").FullName;
    try {
      File.WriteAllText(Path.Combine(folder, "anvil.txt"), "north\n");
      File.WriteAllText(Path.Combine(folder, "gone.txt"), "north\n");

      List<string> moved = Moved(new() { ["anvil"] = ["east"] }, folder);

      Assert.Equal(
        [
          "anvil - north",
          "anvil + east",
          "gone.txt records a blocktype that is not placed",
        ],
        moved
      );
    } finally {
      Directory.Delete(folder, true);
    }
  }
}
