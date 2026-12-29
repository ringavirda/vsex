using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every colliding cell of a layout file or a generated box table offers a selection box with every control shown, so a
/// drawn part the player looks at outlines; a cell the drawing hides under a selected neighbour is listed.</summary>
public class SelectableCellGuards {
  /// <summary>Colliding cells with no selection box that are right as they are, keyed as <see cref="Findings"/>
  /// names them, with the reason: a cell whose drawing no player sees from outside, or one that only a moving
  /// part without a box draws or sweeps, which collides over its sweep.</summary>
  private static readonly Dictionary<string, string> Hidden = new() {
    ["forming/bellyhelve (0, 2, -3)"] =
      "the helve's gudgeon end, collision only in the pins (12-08); it moves and carries no box (11-23, 11-30 Every megablock); its sweep collides (10-08 Q3)",
    ["forming/bellyhelve (0, 2, -1)"] =
      "the helve beam alone, collision only in the pins (12-08); it moves and carries no box (11-23, 11-30 Every megablock); its sweep collides (10-08 Q3)",
    ["forming/bellyhelve (0, 2, -2)"] =
      "the helve beam alone; it moves and carries no box (11-23, 11-30 Every megablock); its sweep collides (10-08 Q3)",
    ["forming/bellyhelve (0, 2, 0)"] =
      "the helve head and hammer face; they move and carry no box (11-23, 11-30 Every megablock); their sweep collides (10-08 Q3)",
    ["forming/lathe (-2, 1, -1)"] =
      "nothing drawn at rest; the turret and cutter sweep it in feed and their moving boxes select it while there; the sweep collides (10-08 Q3)",
    ["forming/lathe (-1, 1, -1)"] =
      "nothing drawn at rest; the turret and cutter sweep it in feed and their moving boxes select it while there; the sweep collides (10-08 Q3)",
    ["forming/lathe (-3, 1, 0)"] =
      "nothing drawn at rest; the tailstock slides into it and its moving box selects it while there; the sweep collides (10-08 Q3)",
    ["forming/lathe (-4, 0, -1)"] =
      "the bed's lower rail, collision only in the pins (12-08); it carries no box, as the helve beam does",
    ["forming/lathe (-3, 0, -1)"] =
      "the bed's lower rail, collision only in the pins (12-08); it carries no box, as the helve beam does",
    ["forming/lathe (-2, 0, -1)"] =
      "the bed's lower rail, collision only in the pins (12-08); it carries no box, as the helve beam does",
    ["forming/lathe (-1, 0, -1)"] =
      "the bed's lower rail, collision only in the pins (12-08); it carries no box, as the helve beam does",
    ["forming/lathemirror (2, 1, -1)"] =
      "nothing drawn at rest; the turret and cutter sweep it in feed and their moving boxes select it while there; the sweep collides (10-08 Q3)",
    ["forming/lathemirror (1, 1, -1)"] =
      "nothing drawn at rest; the turret and cutter sweep it in feed and their moving boxes select it while there; the sweep collides (10-08 Q3)",
    ["forming/lathemirror (3, 1, 0)"] =
      "nothing drawn at rest; the tailstock slides into it and its moving box selects it while there; the sweep collides (10-08 Q3)",
    ["forming/lathemirror (4, 0, -1)"] =
      "the bed's lower rail, collision only in the pins (12-08); it carries no box, as the helve beam does",
    ["forming/lathemirror (3, 0, -1)"] =
      "the bed's lower rail, collision only in the pins (12-08); it carries no box, as the helve beam does",
    ["forming/lathemirror (2, 0, -1)"] =
      "the bed's lower rail, collision only in the pins (12-08); it carries no box, as the helve beam does",
    ["forming/lathemirror (1, 0, -1)"] =
      "the bed's lower rail, collision only in the pins (12-08); it carries no box, as the helve beam does",
    ["forming/shear (-2, 1, 0)"] =
      "the raised cutter, collision only in the pins (12-08); it moves and carries no box, as the helve beam does",
    ["forming/shear (-1, 1, 0)"] =
      "the raised cutter, collision only in the pins (12-08); it moves and carries no box, as the helve beam does",
    ["forming/shear (0, 1, 0)"] =
      "the raised cutter, collision only in the pins (12-08); it moves and carries no box, as the helve beam does",
    ["forming/shearmirror (2, 1, 0)"] =
      "the raised cutter, collision only in the pins (12-08); it moves and carries no box, as the helve beam does",
    ["forming/shearmirror (1, 1, 0)"] =
      "the raised cutter, collision only in the pins (12-08); it moves and carries no box, as the helve beam does",
    ["forming/shearmirror (0, 1, 0)"] =
      "the raised cutter, collision only in the pins (12-08); it moves and carries no box, as the helve beam does",
  };

  /// <summary>One line per cell of <paramref name="cells"/>, and the principal when given, that collides and composes
  /// no selection box with every control shown, as <c>table (x, y, z): ...</c>; empty when every colliding cell
  /// selects. A cell with an empty collision is skipped. A box of <paramref name="moving"/> (voxels, a moving part
  /// at rest) selects the cells it reaches into with positive volume.</summary>
  public static List<string> Findings(
    string table,
    IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> cells,
    CellBoxes? principal,
    IReadOnlyList<Cuboidf>? moving = null
  ) {
    var rows = cells.Select(c => (At: c.Key, Boxes: c.Value)).ToList();
    if (principal != null)
      rows.Add(((0, 0, 0), principal));

    var found = new List<string>();
    foreach (var (at, boxes) in rows.OrderBy(r => r.At)) {
      var (collision, selection) = ControlBoxes.Compose(
        boxes,
        _ => ControlState.Shown
      );
      if (
        collision.Length > 0
        && selection.Length == 0
        && !(moving ?? []).Any(box => Reaches(box, at))
      )
        found.Add($"{table} {at}: collides and selects nothing");
    }
    return found;
  }

  private static bool Reaches(Cuboidf rest, (int X, int Y, int Z) at) =>
    Math.Min(rest.X2 / 16f, at.X + 1) > Math.Max(rest.X1 / 16f, at.X)
    && Math.Min(rest.Y2 / 16f, at.Y + 1) > Math.Max(rest.Y1 / 16f, at.Y)
    && Math.Min(rest.Z2 / 16f, at.Z + 1) > Math.Max(rest.Z1 / 16f, at.Z);

  private static IEnumerable<(
    string Table,
    IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> Cells,
    CellBoxes? Principal,
    IReadOnlyList<Cuboidf> Moving
  )> Tables() {
    const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;
    foreach (System.Type type in typeof(BlockLathe).Assembly.GetTypes())
      if (
        type.GetField("Cells", Static)?.GetValue(null)
        is IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> cells
      )
        yield return (
          type.Name,
          cells,
          type.GetField("Principal", Static)?.GetValue(null) as CellBoxes,
          []
        );
    foreach (ExBlockDef def in BlockLawGuards.Defs.Value.OfType<ExBlockDef>()) {
      JObject named = def.ToJson();
      JObject read = DefinitionLayouts.Resolved(def);
      foreach (
        JToken reference in named
          .SelectTokens("$.attributes.layout")
          .Concat(named.SelectTokens("$.attributesByType.*.layout"))
      ) {
        var owner = (JProperty)reference.Parent!.Parent!.Parent!;
        JToken attributes =
          owner.Name == "attributes"
            ? read["attributes"]!
            : read["attributesByType"]![owner.Name]!;
        yield return (
          ((string)reference!).Split(':')[1],
          (attributes["fillerOffsets"] ?? new JArray())
            .Select(r =>
              (
                At: ((int)r["x"]!, (int)r["y"]!, (int)r["z"]!),
                Boxes: CellBoxes.Read(new JsonObject(r))
              )
            )
            .Where(c => c.Boxes != null)
            .ToDictionary(c => c.At, c => c.Boxes!),
          attributes["principalCell"] is { } principal
            ? CellBoxes.Read(new JsonObject(principal))
            : null,
          MovingAtRest((string)reference!)
        );
      }
    }
  }

  // The selection boxes of the moving parts of an iiex layout, in voxels.
  private static List<Cuboidf> MovingAtRest(string reference) {
    string[] parts = reference.Split(':');
    var layout = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets(parts[0]), "layouts", $"{parts[1]}.json")
      )
    );
    return
    [
      .. ((JObject?)layout["moving"])
        ?.Properties()
        .SelectMany(p => p.Value["boxes"]?["selection"] ?? new JArray())
        .Select(b => new Cuboidf(
          (float)b[0]!,
          (float)b[1]!,
          (float)b[2]!,
          (float)b[3]!,
          (float)b[4]!,
          (float)b[5]!
        ))
        ?? [],
    ];
  }

  // Fails when a generated table has a colliding cell that selects nothing and is not listed in Hidden, or when a
  // listed cell selects or is gone.
  [Fact]
  public void Every_colliding_cell_of_a_box_table_offers_a_selection_box() {
    var tables = Tables().ToList();
    Premise.NotEmpty(tables, "generated box tables");

    var found = tables
      .SelectMany(t => Findings(t.Table, t.Cells, t.Principal, t.Moving))
      .ToList();
    var listed = found
      .Select(line => line[..line.IndexOf(':')])
      .Where(Hidden.ContainsKey)
      .ToHashSet();

    List<string> wrong =
    [
      .. found.Where(line => !listed.Contains(line[..line.IndexOf(':')])),
      .. Hidden
        .Keys.Where(key => !listed.Contains(key))
        .Select(key => $"{key}: listed as hidden and selects or is gone"),
    ];
    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  // Fails when Findings passes a colliding cell whose selection list is empty, flags one that a control box or a
  // body selection serves, flags a cell with no collision, or stops reading the principal.
  [Fact]
  [PlantedDefect(typeof(SelectableCellGuards), nameof(Findings))]
  public void A_colliding_cell_with_no_selection_box_is_refused() {
    var box = new Cuboidf(0f, 0f, 0f, 1f, 0.5f, 1f);
    var cells = new Dictionary<(int X, int Y, int Z), CellBoxes> {
      [(1, 0, 0)] = new CellBoxes(null, []),
      [(2, 0, 0)] = new CellBoxes([box], [box], [new ControlBox("lever", box)]),
      [(3, 0, 0)] = new CellBoxes([box], null),
      [(4, 0, 0)] = new CellBoxes([], []),
      [(5, 0, 0)] = new CellBoxes([box], []),
    };

    Assert.Equal(
      [
        "T (0, 0, 0): collides and selects nothing",
        "T (1, 0, 0): collides and selects nothing",
        "T (5, 0, 0): collides and selects nothing",
      ],
      Findings("T", cells, new CellBoxes([box], []))
    );
  }

  // Fails when a moving part's box is not counted, or is counted by a cell it does not reach into.
  [Fact]
  public void A_moving_part_selects_the_cells_its_rest_box_reaches() {
    var box = new Cuboidf(0f, 0f, 0f, 1f, 0.5f, 1f);
    var cells = new Dictionary<(int X, int Y, int Z), CellBoxes> {
      [(2, 0, 0)] = new CellBoxes([box], []),
    };
    var principal = new CellBoxes([box], [box]);

    Assert.Empty(
      Findings("T", cells, principal, [new Cuboidf(0f, 0f, 0f, 33f, 8f, 16f)])
    );
    Assert.Equal(
      ["T (2, 0, 0): collides and selects nothing"],
      Findings("T", cells, principal, [new Cuboidf(0f, 0f, 0f, 31f, 8f, 16f)])
    );
  }
}
