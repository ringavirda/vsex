using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every block that stands on a layout file has the cells, boxes, controls and stage elements recorded for it
/// from the box table it had, in <c>layout-proof/</c>.</summary>
public class LayoutProofGuards {
  private static readonly string Recorded = Path.Combine(
    RepoPaths.Root,
    "mods",
    "iiex",
    "tests",
    "Data",
    "layout-proof"
  );

  private static readonly string[] Behaviour =
  [
    "behaviors",
    "allowAttach",
    "attachFaces",
    "portFace",
    "portNetwork",
  ];

  private static readonly string[] LayoutKeys =
  [
    "fillerOffsets",
    "principalCell",
    "controls",
  ];

  private static IEnumerable<ExBlockDef> Defs() =>
    DefinitionGoldens
      .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
      .OfType<ExBlockDef>();

  private static string FileOf(ExBlockDef def) =>
    Path.Combine(Recorded, DefinitionGoldens.RelativePath(def));

  private static bool StandsOnLayout(JObject json) =>
    json["attributes"]?["layout"] != null
    || (json["attributesByType"] as JObject)
      ?.Properties()
      .Any(p => p.Value["layout"] != null) == true;

  /// <summary>What <paramref name="json"/>, a definition with its layout resolved, gives the block: per attribute set
  /// its cells in offset order with each box as <see cref="CellBoxes.Read"/> reads it, its principal and its
  /// controls, then the elements each stage adds and removes. A set by type with none of the three is left out.</summary>
  internal static string Read(JObject json) {
    var sets = new JObject();
    if (json["attributes"] is JObject shared)
      sets["*"] = Set(shared);
    foreach (
      JProperty own in (json["attributesByType"] as JObject)?.Properties() ?? []
    )
      if (LayoutKeys.Any(k => own.Value[k] != null))
        sets[own.Name] = Set((JObject)own.Value);
    var read = new JObject {
      ["sets"] = sets,
      ["stages"] = Stages(json["entityBehaviors"]),
    };
    if (json["entityBehaviorsByType"] is JObject byType)
      read["stagesByType"] = new JObject(
        byType.Properties().Select(p => new JProperty(p.Name, Stages(p.Value)))
      );
    return read.ToString().ReplaceLineEndings("\n") + "\n";
  }

  private static JArray Stages(JToken? behaviors) =>
    new(
      (
        (JArray?)
          behaviors
            ?.FirstOrDefault(b =>
              (string?)b["name"] == "ExRightClickConstructable"
            )
            ?["properties"]?["stages"]
        ?? new JArray()
      ).Select(s => new JObject {
        ["adds"] = s["addElements"] ?? new JArray(),
        ["removes"] = s["removeElements"] ?? new JArray(),
      })
    );

  private static JObject Set(JObject attributes) {
    JObject? principal = attributes["principalCell"] is JObject row
      ? Cell(row)
      : null;
    if (attributes["principalAttachFaces"] is { } faces)
      (principal ??= new JObject())["attachFaces"] = faces;
    return new() {
      ["cells"] = new JArray(
        (attributes["fillerOffsets"] ?? new JArray())
          .Cast<JObject>()
          .OrderBy(r => (int)r["x"]!)
          .ThenBy(r => (int)r["y"]!)
          .ThenBy(r => (int)r["z"]!)
          .Select(Cell)
      ),
      ["principal"] = principal,
      ["controls"] = attributes["controls"] ?? new JArray(),
    };
  }

  private static JObject Cell(JObject row) {
    var cell = new JObject();
    foreach (string key in new[] { "x", "y", "z" }.Concat(Behaviour))
      if (row[key] is { } value)
        cell[key] = value;
    CellBoxes.Read(new JsonObject(row))?.WriteTo(cell);
    return cell;
  }

  /// <summary>The first line at which <paramref name="now"/> is not <paramref name="was"/>, as
  /// <c>name line n: was a, is b</c>; null when they are equal.</summary>
  public static string? Moved(string name, string was, string now) {
    string[] old = was.TrimEnd('\n').Split('\n');
    string[] read = now.TrimEnd('\n').Split('\n');
    int at = old.Zip(read).TakeWhile(p => p.First == p.Second).Count();
    return at < Math.Max(old.Length, read.Length)
      ? $"{name} line {at + 1}: was {old.ElementAtOrDefault(at)?.Trim()}, is {read.ElementAtOrDefault(at)?.Trim()}"
      : null;
  }

  // Fails when a layout file gives another cell, box, control or stage element than the table it replaced, or has no
  // recorded table. EXLIB_WRITE_GOLDENS=<path part>[,...] records a block that has none; no record is written over.
  [Fact]
  public void Every_layout_gives_its_block_what_its_table_gave() {
    string[] asked =
    [
      .. (
        Environment.GetEnvironmentVariable("EXLIB_WRITE_GOLDENS") ?? ""
      ).Split(
        ',',
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
      ),
    ];
    var wrong = new List<string>();
    var held = new List<string>();
    foreach (ExBlockDef def in Defs()) {
      string file = FileOf(def);
      string name = DefinitionGoldens.RelativePath(def);
      if (!File.Exists(file)) {
        if (asked.Any(name.Contains)) {
          Directory.CreateDirectory(Path.GetDirectoryName(file)!);
          File.WriteAllText(file, Read(DefinitionLayouts.Resolved(def)));
        } else if (StandsOnLayout(def.ToJson()))
          wrong.Add($"{name}: stands on a layout and has no recorded table");
        continue;
      }
      held.Add(name);
      if (
        Moved(
          name,
          File.ReadAllText(file),
          Read(DefinitionLayouts.Resolved(def))
        ) is { } moved
      )
        wrong.Add(moved);
    }

    Premise.NotEmpty(held, "recorded box tables");
    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  // Fails when a construction held by type is left out of the record, or a definition with none gains a key.
  [Fact]
  public void The_record_holds_the_stages_of_a_construction_by_type() {
    var stages = new JArray(
      new JObject {
        ["name"] = "ExRightClickConstructable",
        ["properties"] = new JObject {
          ["stages"] = new JArray(
            new JObject { ["addElements"] = new JArray("Bed", "Rim") }
          ),
        },
      }
    );

    JObject plain = JObject.Parse(Read(new JObject()));
    JObject byType = JObject.Parse(
      Read(
        new JObject {
          ["entityBehaviorsByType"] = new JObject { ["*-a-*"] = stages },
        }
      )
    );

    Assert.Null(plain["stagesByType"]);
    Assert.Equal(
      ["Bed", "Rim"],
      byType["stagesByType"]!["*-a-*"]![0]!["adds"]!.Select(e => (string)e!)
    );
  }

  // Fails when the principal's face letters are left out of the record.
  [Fact]
  public void The_record_holds_the_principals_face_letters() {
    JObject read = JObject.Parse(
      Read(
        new JObject {
          ["attributes"] = new JObject { ["principalAttachFaces"] = "nu" },
        }
      )
    );

    Assert.Equal(
      "nu",
      (string?)read["sets"]!["*"]!["principal"]!["attachFaces"]
    );
  }

  // Fails when Moved passes a changed line, or a line only one side has.
  [Fact]
  [PlantedDefect(typeof(LayoutProofGuards), nameof(Moved))]
  public void A_moved_box_is_a_finding() {
    Assert.Null(Moved("m", "a\nb\n", "a\nb\n"));
    Assert.Equal("m line 2: was b, is c", Moved("m", "a\nb\n", "a\nc\n"));
    Assert.Equal("m line 2: was b, is ", Moved("m", "a\nb\n", "a\n"));
    Assert.Equal("m line 3: was , is c", Moved("m", "a\nb\n", "a\nb\nc\n"));
  }
}
