using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex machine's answers to a click against the dumps under
/// <c>goldens/clicks</c>, one file per blocktype.</summary>
[Collection(HarmonyCollection.Name)]
public class ClickDumpTests(ITestOutputHelper output) {
  private const string Folder = "mods/iiex/tests/Data/goldens/clicks";

  // These answer by the cell clicked, not by its block or boxes.
  private static readonly string[] EveryCell =
  [
    "boilercornish",
    "storage-rack",
  ];

  // Its forty cells differ in box size alone beyond their controls; all of them take two minutes.
  private static readonly string[] ByControls = ["furnace-twintubblower"];

  // Worked at an open door; a cold, bare bed names none of them in its help.
  private static readonly string[] AtAnOpenDoor =
  [
    "iiex:metalchunk-pigiron",
    "iiex:pig",
    "iiex:tool-paddle",
    "iiex:tool-rabble",
  ];

  // Each item that acts on a machine when the block passes its click, on one block it acts on and one
  // it does not.
  private static readonly Dictionary<string, string[]> HeldItems = new() {
    ["bandedbrick"] = ["iiex:band", "iiex:hoop"],
    ["hoopedbrick"] = ["iiex:band", "iiex:hoop"],
    ["castiron-railing"] = ["iiex:castrailing-raking"],
    ["castiron-stairs"] = ["iiex:castnewel", "iiex:castrailing-raking"],
    ["mpenergy-shaft-fit"] = ["iiex:belt"],
    // The cast newel is spent on any keys and the shank ladle is set down on Shift. The screw plate is refused
    // for want of a blank. The rest do nothing, the charging box among them: it stands only on a solid top.
    ["mpenergy-shaft-size"] =
    [
      "iiex:belt",
      "iiex:castbuckstay",
      "iiex:castnewel",
      "iiex:chargingbox",
      "iiex:diagram-item-plate",
      "iiex:molten-shankladle-riveted-dried-n",
      "iiex:screwplate-iron",
    ],
  };

  // Fails when a machine answers a click otherwise than recorded (mutant: BlockPuddlingHearth's board control answers true).
  [Fact]
  public void Every_machine_answers_a_click_as_its_dump_records() {
    var unread = new SortedSet<string>(StringComparer.Ordinal);
    SortedDictionary<string, string[]> dump = ClickDump.Run(
      () =>
        BlockLaws.Stand(
          BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
          BlockLawGuards.Assemblies,
          BlockLawGuards.Prepare,
          BlockLawGuards.Defs.Value.OfType<ExItemDef>()
        ),
      "iiex",
      EveryCell,
      ByControls,
      AtAnOpenDoor,
      unread,
      HeldItems
    );
    output.WriteLine($"client side unread: {string.Join(", ", unread)}");

    string folder = DefinitionGoldens.SolutionRelative(Folder);
    string[] only = ClickDump.Only;
    if (DefinitionGoldens.WriteRequested) {
      if (only.Length == 0 && Directory.Exists(folder))
        Directory.Delete(folder, recursive: true);
      Directory.CreateDirectory(folder);
      foreach ((string name, string[] lines) in dump)
        File.WriteAllText(
          Path.Combine(folder, $"{name}.txt"),
          string.Join('\n', lines) + "\n"
        );
    }

    List<string> moved = Moved(dump, folder, only);
    Assert.True(moved.Count == 0, string.Join('\n', moved.Take(40)));
    Premise.NotEmpty(dump, "iiex click dump");
  }

  /// <summary>How <paramref name="dump"/> differs from the files of <paramref name="folder"/>, one line each:
  /// a machine with no file, a row only recorded, a row only dumped, rows in another order, or a file of no
  /// dumped machine.</summary>
  /// <param name="dump">The rows of each walked machine, by name.</param>
  /// <param name="folder">The folder of the recorded files, one per name.</param>
  /// <param name="only">The name parts the walk was limited to, empty for a full walk. A limited walk
  /// reports an undumped file only when its name holds a part, and also reports each part that no dumped
  /// name holds.</param>
  public static List<string> Moved(
    SortedDictionary<string, string[]> dump,
    string folder,
    string[] only
  ) {
    var moved = new List<string>();
    foreach ((string name, string[] lines) in dump) {
      string file = Path.Combine(folder, $"{name}.txt");
      if (!File.Exists(file)) {
        moved.Add($"{name}: not recorded");
        continue;
      }
      string[] recorded = File.ReadAllLines(file);
      string[] turned =
      [
        .. recorded.Except(lines).Select(l => $"{name}: - {l}"),
        .. lines.Except(recorded).Select(l => $"{name}: + {l}"),
      ];
      moved.AddRange(turned);
      if (turned.Length == 0 && !recorded.SequenceEqual(lines))
        moved.Add($"{name}: the same rows in another order");
    }
    moved.AddRange(
      Directory
        .GetFiles(folder, "*.txt")
        .Select(f => Path.GetFileNameWithoutExtension(f))
        .Where(n =>
          !dump.ContainsKey(n) && (only.Length == 0 || only.Any(n.Contains))
        )
        .Order(StringComparer.Ordinal)
        .Select(n => $"{n}.txt records a machine that is not walked")
    );
    moved.AddRange(
      only.Where(p => !dump.Keys.Any(n => n.Contains(p)))
        .Select(p => $"{ClickDump.OnlyVariable}: {p} names no walked machine")
    );
    return moved;
  }
}

/// <summary>What <see cref="ClickDumpTests.Moved"/> finds between a dump and its recorded files.</summary>
public class ClickDumpRecordTests {
  // Fails when a turned row, a new order, a machine with no file or a file of no machine passes.
  [Fact]
  [PlantedDefect(typeof(ClickDumpTests), nameof(ClickDumpTests.Moved))]
  public void A_turned_answer_and_a_stray_record_are_found() {
    string folder = Directory.CreateTempSubdirectory("clicks").FullName;
    try {
      File.WriteAllText(Path.Combine(folder, "anvil.txt"), "takes\n");
      File.WriteAllText(Path.Combine(folder, "gone.txt"), "takes\n");
      File.WriteAllText(Path.Combine(folder, "press.txt"), "one\ntwo\n");
      var dump = new SortedDictionary<string, string[]> {
        ["anvil"] = ["passes"],
        ["mill"] = ["takes"],
        ["press"] = ["two", "one"],
      };
      string[] found =
      [
        "anvil: - takes",
        "anvil: + passes",
        "mill: not recorded",
        "press: the same rows in another order",
      ];

      Assert.Equal(
        found,
        ClickDumpTests.Moved(dump, folder, ["anvil", "mill", "press"])
      );
      Assert.Equal(
        [.. found, "gone.txt records a machine that is not walked"],
        ClickDumpTests.Moved(dump, folder, [])
      );
    } finally {
      Directory.Delete(folder, true);
    }
  }

  // Fails when a limited walk passes a recorded file of its parts that it did not walk (mutant: only a full
  // walk reads the undumped files), or a part that names nothing walked (mutant: that report removed).
  [Fact]
  public void A_limited_walk_finds_a_lost_machine_and_a_part_that_names_none() {
    string folder = Directory.CreateTempSubdirectory("clicks").FullName;
    try {
      File.WriteAllText(Path.Combine(folder, "anvil.txt"), "takes\n");
      File.WriteAllText(Path.Combine(folder, "anvil-top.txt"), "takes\n");
      File.WriteAllText(Path.Combine(folder, "press.txt"), "takes\n");

      Assert.Equal(
        [
          "anvil-top.txt records a machine that is not walked",
          "EXLIB_CLICK_DUMP_ONLY: lathe names no walked machine",
        ],
        ClickDumpTests.Moved(
          new() { ["anvil"] = ["takes"] },
          folder,
          ["anvil", "lathe"]
        )
      );
    } finally {
      Directory.Delete(folder, true);
    }
  }
}
