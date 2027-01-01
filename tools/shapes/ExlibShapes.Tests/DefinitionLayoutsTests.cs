using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>A block definition that names a layout file reads as the definition that writes the layout out.</summary>
public class DefinitionLayoutsTests : IDisposable {
  private static readonly string Mod = FixturePath.Of("layoutmod");

  private readonly string root = Path.Combine(
    Path.GetTempPath(),
    "layouts-" + Guid.NewGuid().ToString("N")
  );

  public void Dispose() {
    try {
      Directory.Delete(root, true);
    } catch (IOException) { }
  }

  private static string Block(string code) =>
    Path.Combine(Mod, "mods/demo/assets/demo/blocktypes", code + ".json");

  private static JObject Read(string code) =>
    JObject.Parse(File.ReadAllText(Block(code)));

  private static JObject Resolved(string code, string? type = null) =>
    DefinitionLayouts.Resolved(Read(code), Block(code), type);

  private static JToken[] Stages(JObject definition) =>
    [.. definition["entityBehaviors"]![0]!["properties"]!["stages"]!];

  // Fails when the layout's cells are not written as fillerOffsets, or its boxes as fractions of the cell.
  [Fact]
  public void A_layout_block_reads_as_the_rows_the_layout_stands_for() {
    JObject plain = Read("plain");
    JObject got = DefinitionLayouts.Resolved(plain, Block("plain"));
    JObject attributes = (JObject)got["attributes"]!;
    Assert.Null(attributes["layout"]);
    JToken row = Assert.Single(attributes["fillerOffsets"]!);
    Assert.Equal(1, (int)row["x"]!);
    Assert.Equal(0, (int)row["y"]!);
    Assert.Equal(1, (double)row["collisionBoxes"]![0]!["y2"]!);
    Assert.Equal(1, (int)row["collisionBoxes"]![0]!["stage"]!);
    Assert.Equal("lid", (string?)row["controls"]![0]!["id"]);
    Assert.Equal(
      0.5,
      (double)attributes["principalCell"]!["collisionBoxes"]![0]!["y2"]!
    );
    Assert.Equal("part", (string?)attributes["controls"]![0]!["kind"]);
    Assert.Equal(1, (int)attributes["controls"]![0]!["stage"]!);
    Assert.True(JToken.DeepEquals(plain, Read("plain")));
  }

  // Fails when a stage's drawn elements are not written from the layout by the stage's name.
  [Fact]
  public void Each_stage_gets_the_elements_its_name_draws() {
    JToken[] stages = Stages(Resolved("plain"));
    Assert.Equal(["Base"], stages[0]["addElements"]!.Values<string>());
    Assert.Equal(["Top"], stages[1]["addElements"]!.Values<string>());
    Assert.Equal(["Base/Cap"], stages[1]["removeElements"]!.Values<string>());
    Assert.Null(stages[0]["removeElements"]);
  }

  // Fails when a refit's stage is not known by its full name, is numbered as a stage of the base, or its elements are
  // written into one.
  [Fact]
  public void A_refits_stages_are_read_with_the_games_numbers() {
    string mod = Path.Combine(root, "mods", "demo", "assets", "demo");
    Directory.CreateDirectory(Path.Combine(mod, "layouts"));
    File.WriteAllText(
      Path.Combine(mod, "layouts", "hearth.json"),
      """
      {"schema": 1, "stages": [
        {"name": "bed", "elements": ["Bed"]},
        {"name": "demo:a/on", "elements": ["A"]},
        {"name": "demo:b/bed", "elements": ["B"], "removes": ["Bed"]},
        {"name": "demo:b/top", "elements": ["Top"]}],
       "cells": [{"at": [0, 1, 0], "emptied": true, "collision": [
        {"box": [0, 0, 0, 16, 8, 16], "stage": "demo:b/top"}]}]}
      """
    );
    JObject definition = JObject.Parse(
      """
      {"attributes": {"layout": "demo:hearth"}, "entityBehaviors": [{"name": "ExRightClickConstructable", "properties": {
        "stages": [{"name": "bed"}],
        "refits": [{"name": "demo:a", "stages": [{"name": "on"}]},
          {"name": "demo:b", "stages": [{"name": "bed"}, {"name": "top"}]}]}}]}
      """
    );

    JObject got = DefinitionLayouts.Resolved(
      definition,
      Path.Combine(mod, "blocktypes", "hearth.json")
    );

    JToken row = Assert.Single(got["attributes"]!["fillerOffsets"]!);
    Assert.Equal(514, (int)row["collisionBoxes"]![0]!["stage"]!);
    Assert.Null(row["selectionBoxes"]);
    Assert.Equal(["Bed"], Stages(got)[0]["addElements"]!.Values<string>());
    JToken second = got["entityBehaviors"]![0]!["properties"]!["refits"]![1]![
      "stages"
    ]![0]!;
    Assert.Equal(["B"], second["addElements"]!.Values<string>());
    Assert.Equal(["Bed"], second["removeElements"]!.Values<string>());
  }

  // Fails when the definition's row for a cell replaces the layout's boxes or is dropped.
  [Fact]
  public void A_row_beside_the_layout_keeps_its_behaviour_and_takes_the_boxes() {
    JToken row = Assert.Single(
      Resolved("rowed")["attributes"]!["fillerOffsets"]!
    );
    Assert.Equal("ExPort", (string?)row["behaviors"]![0]!["name"]);
    Assert.Equal(1, (double)row["collisionBoxes"]![0]!["y2"]!);
  }

  private static JObject Faced(string row) =>
    DefinitionLayouts.Resolved(
      JObject.Parse(
        $$$"""{"code": "faced", "attributes": {"layout": "demo:faces", "fillerOffsets": [{{{row}}}]}}"""
      ),
      Block("plain")
    );

  // Fails when a cell's face letters are not written to its row, or the principal's not beside its boxes.
  [Fact]
  public void Face_letters_read_as_the_rows_and_the_principals() {
    JToken attributes = Faced(
      """{"x": 2, "y": 0, "z": 0, "attachFaces": "e"}"""
    )["attributes"]!;
    Assert.Equal("sn", (string?)attributes["principalAttachFaces"]);
    Assert.Equal(
      ["u", "e"],
      attributes["fillerOffsets"]!.Select(r => (string?)r["attachFaces"])
    );
  }

  // Fails when the letters are accepted beside a row's own.
  [Theory]
  [InlineData("\"attachFaces\": \"s\"")]
  [InlineData("\"allowAttach\": true")]
  public void Face_letters_beside_a_rows_own_are_refused(string key) {
    LayoutFileException e = Assert.Throws<LayoutFileException>(() =>
      Faced($$"""{"x": 1, "y": 0, "z": 0, {{key}}}""")
    );
    Assert.Equal("cells (1, 0, 0).attachFaces", e.Field);
  }

  // Fails when a missing file resolves to an empty drawing, or the error does not name the file.
  [Fact]
  public void A_layout_that_is_not_there_names_the_file() {
    LayoutFileException e = Assert.Throws<LayoutFileException>(() =>
      Resolved("missing")
    );
    Assert.Equal("demo:layouts/nowhere.json", e.File);
    Assert.Contains("no such file", e.Message);
    Assert.Contains("demo:nowhere", e.Message);
  }

  // Fails when a layout that breaks a rule is read as it stands, or the error names another file or field.
  [Fact]
  public void An_invalid_layout_names_its_file_and_field() {
    LayoutFileException e = Assert.Throws<LayoutFileException>(() =>
      Resolved("broken")
    );
    Assert.EndsWith("layouts/broken.json", e.File.Replace('\\', '/'));
    Assert.Equal("cells[1].collision[0].box", e.Field);
    Assert.Contains("corner", e.Message);
  }

  // Fails when the definition's own principalCell is kept beside a layout.
  [Fact]
  public void A_definition_that_holds_what_the_layout_holds_is_refused() {
    LayoutFileException e = Assert.Throws<LayoutFileException>(() =>
      Resolved("stray")
    );
    Assert.Equal("attributes.principalCell", e.Field);
  }

  // Fails when the type's entry is not laid over the shared attributes, or a type with no layout is rewritten.
  [Fact]
  public void The_attributesByType_entry_that_names_a_layout_is_the_one_read() {
    JObject boxed = Resolved("typed", "*-boxed");
    JObject entry = (JObject)boxed["attributesByType"]!["*-boxed"]!;
    Assert.Null(entry["layout"]);
    Assert.Single(entry["fillerOffsets"]!);
    Assert.Equal("base", (string?)Stages(boxed)[0]["name"]);
    Assert.Equal(["Base"], Stages(boxed)[0]["addElements"]!.Values<string>());

    JObject typed = Read("typed");
    Assert.Same(
      typed,
      DefinitionLayouts.Resolved(typed, Block("typed"), "*-bare")
    );
    Assert.Null(DefinitionLayouts.FileOf(typed, Block("typed"), "*-bare"));
    Assert.EndsWith(
      "layouts/box.json",
      DefinitionLayouts.FileOf(typed, Block("typed"), "*-boxed")!
    );
  }

  // Fails when a layout of the principal cell alone writes no fillerOffsets array or drops the principal's boxes.
  [Fact]
  public void A_layout_of_the_principal_alone_has_no_fillers_and_a_principal() {
    JObject attributes = (JObject)Resolved("lone")["attributes"]!;
    Assert.Empty(attributes["fillerOffsets"]!);
    Assert.Equal(
      0.25,
      (double)attributes["principalCell"]!["collisionBoxes"]![0]!["y2"]!
    );
    Assert.Null(attributes["controls"]);
  }

  // Fails when a definition with no layout is changed.
  [Fact]
  public void A_definition_with_no_layout_is_returned_as_it_is() {
    JObject old = Read("oldstyle");
    Assert.Same(old, DefinitionLayouts.Resolved(old, Block("oldstyle")));
    Assert.Null(DefinitionLayouts.FileOf(old, Block("oldstyle")));
  }

  // Fails when the golden's path is not what the layout is looked for from.
  [Fact]
  public void A_layout_is_looked_for_in_the_assets_of_the_block_s_mod_only() {
    JObject plain = Read("plain");
    Assert.Throws<LayoutFileException>(() =>
      DefinitionLayouts.Resolved(plain, null)
    );
    string alone = Path.Combine(root, "mods", "other", "blocktypes");
    Directory.CreateDirectory(alone);
    string file = Path.Combine(alone, "plain.json");
    File.WriteAllText(file, plain.ToString());
    Assert.Throws<LayoutFileException>(() =>
      DefinitionLayouts.Resolved(plain, file)
    );
  }

  // Fails when Footsweep reads a golden's fillerOffsets and not the cells of its layout.
  [Fact]
  public void Footsweep_reads_the_cells_of_the_layout_the_golden_names() {
    FootCell cell = Assert.Single(
      Footsweep.GoldenCells(
        File.ReadAllText(Block("plain")),
        file: Block("plain")
      )
    );
    Assert.Equal((1, 0, 0), (cell.X, cell.Y, cell.Z));
    Assert.Equal([0, 0, 0, 1, 1, 1], cell.Box);
    Assert.Throws<LayoutFileException>(() =>
      Footsweep.GoldenCells(File.ReadAllText(Block("plain")))
    );
  }

  private const string Sheet =
    """{"code": "blk", "golden": "mods/m/g.json", "finishedStage": 1, "readOnly": null, "drawn": [["Base/*"], ["Top/*"]], "samples": []}""";

  private BoxProject Editor() {
    string mod = Path.Combine(root, "mods", "m");
    string sheets = Path.Combine(mod, "tests", "boxsheets");
    Directory.CreateDirectory(sheets);
    File.WriteAllText(Path.Combine(sheets, "blk.json"), Sheet);
    File.Copy(Block("plain"), Path.Combine(mod, "g.json"));
    string layouts = Path.Combine(mod, "assets", "demo", "layouts");
    Directory.CreateDirectory(layouts);
    File.Copy(
      Path.Combine(Mod, "mods/demo/assets/demo/layouts/box.json"),
      Path.Combine(layouts, "box.json")
    );
    return new BoxProject(root);
  }

  // Fails when the editor opens the golden's own keys, which hold no cells.
  [Fact]
  public void The_box_editor_opens_the_cells_of_the_layout() {
    BoxSession s = Editor().Open("blk")!;
    Assert.Equal(2, s.Doc.Cells.Count);
    Assert.NotEqual(-1, s.Doc.IndexOf(1, 0, 0));
  }

  // Fails when a clean session is kept after its layout file changed on disk.
  [Fact]
  public void The_box_editor_reopens_when_the_layout_changes() {
    BoxProject project = Editor();
    BoxSession first = project.Open("blk")!;
    Assert.Same(first, project.Open("blk"));
    string layout = Path.Combine(root, "mods/m/assets/demo/layouts/box.json");
    File.WriteAllText(
      layout,
      File.ReadAllText(layout)
        .Replace("[0, 0, 0, 16, 8, 16]", "[0, 0, 0, 16, 6, 16]")
    );
    BoxSession second = project.Open("blk")!;
    Assert.NotSame(first, second);
    Assert.Equal(8, first.Doc.Cells[0].Boxes[0].Box[4]);
    Assert.Equal(6, second.Doc.Cells[0].Boxes[0].Box[4]);
  }

  private static JObject Shape() =>
    JObject.Parse(
      """{"elements": [{"name": "Base", "children": [{"name": "Cap"}]}, {"name": "Top"}]}"""
    );

  private static void Check(JObject definition, params string[] placed) =>
    DefinitionLayouts.CheckElements(definition, "box.json", Shape(), placed);

  // Fails when a control's elements are not written into its row, or not looked up in the shape.
  [Fact]
  public void CheckElements_names_a_control_element_not_in_the_shape() {
    Directory.CreateDirectory(Path.Combine(root, "mods/m/assets/demo/layouts"));
    File.WriteAllText(
      Path.Combine(root, "mods/m/assets/demo/layouts/box.json"),
      """{"schema": 1, "controls": [{"id": "lid", "elements": ["Top", "-Base/Lid"]}], "cells": [{"at": [0, 0, 0]}]}"""
    );
    JObject definition = DefinitionLayouts.Resolved(
      new JObject { ["attributes"] = new JObject { ["layout"] = "demo:box" } },
      Path.Combine(root, "mods/m/assets/demo/blocktypes/box.json")
    );
    Assert.Equal(
      ["Top", "-Base/Lid"],
      definition["attributes"]!["controls"]![0]!["elements"]!.Values<string>()
    );

    LayoutFileException e = Assert.Throws<LayoutFileException>(() =>
      Check(definition)
    );
    Assert.Equal("controls[0].elements[1]", e.Field);
  }

  // Fails when a layout whose elements all stand in the shape is refused.
  [Fact]
  public void CheckElements_passes_a_layout_whose_elements_are_in_the_shape() {
    Check(Resolved("plain"), "Base/*");
  }

  // Fails when an added element the shape lacks is not reported, or not with its stage.
  [Fact]
  public void CheckElements_names_the_stage_of_an_added_element_not_in_the_shape() {
    JObject definition = Resolved("plain");
    Stages(definition)[1]["addElements"] = new JArray("Roof");
    LayoutFileException e = Assert.Throws<LayoutFileException>(() =>
      Check(definition, "Base/*")
    );
    Assert.Equal("stages 'top'", e.Field);
    Assert.Contains("'Roof'", e.Message);
  }

  // Fails when a removed element the shape lacks is not reported.
  [Fact]
  public void CheckElements_names_a_removed_element_not_in_the_shape() {
    JObject definition = Resolved("plain");
    Stages(definition)[1]["removeElements"] = new JArray("Base/Lid");
    LayoutFileException e = Assert.Throws<LayoutFileException>(() =>
      Check(definition, "Base/*")
    );
    Assert.Contains("'Base/Lid'", e.Message);
  }

  // Fails when a path ending in * matches by anything but a prefix of the element's name.
  [Fact]
  public void CheckElements_matches_a_trailing_star_by_prefix() {
    JObject definition = Resolved("plain");
    Stages(definition)[1]["addElements"] = new JArray("To*");
    Check(definition, "Base/*");
    Stages(definition)[1]["addElements"] = new JArray("Xo*");
    Assert.Throws<LayoutFileException>(() => Check(definition, "Base/*"));
  }

  // Fails when the placed block's selectiveElements may differ from the first stage's drawing.
  [Fact]
  public void CheckElements_refuses_a_placed_block_that_is_not_the_first_stage() {
    LayoutFileException e = Assert.Throws<LayoutFileException>(() =>
      Check(Resolved("plain"), "Top/*")
    );
    Assert.Equal("stages", e.Field);
    Assert.Contains("stage 'base' draws Base/*", e.Message);
  }

  // Fails when a block with no selectiveElements is held to the first stage.
  [Fact]
  public void CheckElements_asks_nothing_of_a_block_with_no_selective_elements() {
    Check(Resolved("plain"));
  }

  // Fails when a block with no construction is refused or read as having a first stage.
  [Fact]
  public void CheckElements_has_nothing_to_check_without_stages() {
    Check(Resolved("lone"), "Top/*");
  }
}
