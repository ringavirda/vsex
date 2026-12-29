using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>Covers the per-cell facing of a facing-wildcard legend row on the crucible golden's
/// hearth and on small layouts of its own, and the pipe stub a faced tuyere cell carries.</summary>
public class CellFacingsTests {
  private const string Hearth = "iiex:furnace-cruciblehearth-*-*";
  private static readonly Offset HearthCell = new(0, 3, -2);

  private static string Golden() {
    return FixturePath.Tree(
      "mods/iiex/assets/iiex/blocktypes/furnace/cruciblecore.json"
    );
  }

  private static BlockIndex IndexOf(string golden) =>
    BlockIndex.Build(BlockIndex.DefaultRoots(golden));

  private static int IndexAt(Layout layout, Offset at) =>
    layout
      .Cells.ToList()
      .FindIndex(c => c.X == at.X && c.Y == at.Y && c.Z == at.Z);

  private static Layout Small(
    string selector,
    IEnumerable<Cell> cells,
    Dictionary<string, IReadOnlyList<int>>? facings = null,
    IReadOnlyList<Offset>? tuyereCells = null
  ) =>
    new(
      [.. cells],
      new Dictionary<int, string> { [1] = selector, [2] = "game:air" },
      [],
      facings ?? new Dictionary<string, IReadOnlyList<int>>(),
      new Dictionary<string, IReadOnlyList<Offset>>(),
      new Dictionary<string, IReadOnlyList<Offset>> {
        ["Tuyere"] = tuyereCells ?? [],
      }
    );

  private static List<JObject> Stubs(JObject raw) =>
    [
      .. ((JArray)raw["elements"]!)
        .Cast<JObject>()
        .Where(e => ((string)e["name"]!).Contains("stub")),
    ];

  [Fact]
  public void The_crucible_hearth_faces_away_from_the_open_shaft() {
    string golden = Golden();
    Layout layout = Layout.Load(golden);

    CellFacings facings = CellFacings.Of(layout, IndexOf(golden));

    Assert.Equal(
      "iiex:furnace-cruciblehearth-tier1-n",
      Assert.Single(facings.Codes).Value
    );
    Assert.Equal(IndexAt(layout, HearthCell), facings.Codes.Keys.Single());
  }

  [Fact]
  public void A_turned_layout_turns_the_hearth_facing() {
    string golden = Golden();
    BlockIndex index = IndexOf(golden);
    Layout turned = Layout.Load(golden).Rotated(90);

    CellFacings facings = CellFacings.Of(turned, index);

    Offset moved = Layout.RotateOffset(HearthCell, 90);
    Assert.Equal(
      Layout.RotateSideWord("n", 90),
      facings.Sides[IndexAt(turned, moved)].ToString()
    );
  }

  [Fact]
  public void The_manifest_names_the_faced_codes_of_the_wildcard_row() {
    string golden = Golden();
    Layout layout = Layout.Load(golden);
    BlockIndex index = IndexOf(golden);

    JObject m = Schematic.Manifest(
      layout,
      Schematic.LegendColors(layout),
      [],
      index: index
    );

    JToken row = m["legend"]!.Single(r => (string)r["selector"]! == Hearth);
    Assert.Equal(1, (int)row["faced"]!["iiex:furnace-cruciblehearth-tier1-n"]!);
    Assert.Single(m["legend"]!.Where(r => r["faced"] != null));
  }

  [Fact]
  public void A_cell_with_no_open_neighbour_keeps_its_pick_and_is_warned() {
    string golden = Golden();
    Layout layout = Small(Hearth, [new Cell(0, 0, 0, 1)]);

    CellFacings facings = CellFacings.Of(layout, IndexOf(golden));

    Assert.Empty(facings.Codes);
    Assert.Contains("0 open neighbours", Assert.Single(facings.Warnings));
    JObject m = Schematic.Manifest(
      layout,
      Schematic.LegendColors(layout),
      [],
      index: IndexOf(golden)
    );
    Assert.Contains(
      m["warnings"]!,
      w => ((string)w!).Contains("0 open neighbours")
    );
    Assert.All(m["legend"]!, row => Assert.Null(row["faced"]));
  }

  [Fact]
  public void A_cell_between_two_open_neighbours_keeps_its_pick_and_is_warned() {
    string golden = Golden();
    Layout layout = Small(
      Hearth,
      [new Cell(0, 0, 0, 1), new Cell(0, 0, -1, 2), new Cell(0, 0, 1, 2)]
    );

    CellFacings facings = CellFacings.Of(layout, IndexOf(golden));

    Assert.Empty(facings.Codes);
    Assert.Contains("2 open neighbours", Assert.Single(facings.Warnings));
  }

  [Fact]
  public void A_wildcard_that_is_not_the_side_group_is_left_alone() {
    string golden = Golden();
    Layout layout = Small(
      "iiex:bandedbrick-*",
      [new Cell(0, 0, 0, 1), new Cell(0, 0, 1, 2)]
    );

    CellFacings facings = CellFacings.Of(layout, IndexOf(golden));

    Assert.Empty(facings.Codes);
    Assert.Empty(facings.Warnings);
  }

  [Fact]
  public void An_oriented_selector_is_left_alone() {
    string golden = Golden();
    Layout oriented = Small(
      Hearth,
      [new Cell(0, 0, 0, 1), new Cell(0, 0, 1, 2)],
      new Dictionary<string, IReadOnlyList<int>> { [Hearth] = [2] }
    );

    Assert.Empty(CellFacings.Of(oriented, IndexOf(golden)).Codes);
  }

  [Fact]
  public void An_as_built_cell_is_left_alone() {
    string golden = Golden();
    Layout finished = Small(
      Hearth,
      [
        new Cell(0, 0, 0, 1, "iiex:furnace-cruciblehearth-tier1-e", 2),
        new Cell(0, 0, 1, 2),
      ]
    );

    Assert.Empty(CellFacings.Of(finished, IndexOf(golden)).Codes);
  }

  [Fact]
  public void An_east_facing_tuyere_cell_stub_lies_beyond_its_east_face() {
    string golden = Golden();
    Layout layout = Small(
      Hearth,
      [new Cell(0, 0, 0, 1), new Cell(-1, 0, 0, 2)],
      tuyereCells: [new Offset(0, 0, 0)]
    );

    (JObject raw, _) = Schematic.Compose(layout, IndexOf(golden));

    List<JObject> stubs = Stubs(raw);
    Assert.Equal(4, stubs.Count);
    Assert.All(
      stubs,
      e => {
        Assert.Equal(16, (double)e["from"]![0]!);
        Assert.Equal(24, (double)e["to"]![0]!);
      }
    );
  }

  [Fact]
  public void A_faced_cell_outside_the_tuyere_role_carries_no_stub() {
    string golden = Golden();
    Layout layout = Small(Hearth, [new Cell(0, 0, 0, 1), new Cell(0, 0, 1, 2)]);

    (JObject raw, _) = Schematic.Compose(layout, IndexOf(golden));

    Assert.Empty(Stubs(raw));
  }
}
