using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The checked-in box sheets (<c>tests/Data/boxsheets</c>) held to what the code gives. Rewrite them with
/// <c>EXMOD_WRITE_BOXSHEETS=1</c>.</summary>
public class BoxSheetsTests {
  public static TheoryData<string> Codes() =>
    [.. BoxSheets.Rows.Select(r => r.Code)];

  public static TheoryData<string> CodesWithControls() =>
    [
      .. BoxSheets
        .Rows.Where(r =>
          BoxSheets
            .ControlsOf(r)
            .Any(c =>
              (string)c["kind"]! != "part"
              && BoxSheets.BoxedIds(r).Contains((string)c["id"]!)
            )
        )
        .Select(r => r.Code),
    ];

  private static BoxSheets.Row RowOf(string code) =>
    BoxSheets.Rows.Single(r => r.Code == code);

  private static JObject Sheet(string code) =>
    JObject.Parse(File.ReadAllText(BoxSheets.FilePath(code)));

  // Fails when a checked-in sheet differs from the text the code gives, or the sheets are not rewritten with
  // EXMOD_WRITE_BOXSHEETS=1.
  [Theory]
  [MemberData(nameof(Codes))]
  public void The_sheet_matches_its_file(string code) {
    string text = BoxSheets.Text(RowOf(code));
    if (Environment.GetEnvironmentVariable("EXMOD_WRITE_BOXSHEETS") == "1")
      BoxSheets.Write(RowOf(code));

    Assert.Equal(
      File.ReadAllText(BoxSheets.FilePath(code)).ReplaceLineEndings("\n"),
      text
    );
  }

  // Fails when a sample below a boxed control's stage holds that control's box, or one at or above it holds none
  // (a door open in the sample has none, nor a door within it, nor a door that has no box while shut).
  [Theory]
  [MemberData(nameof(CodesWithControls))]
  public void Samples_hide_a_control_until_its_stage(string code) {
    BoxSheets.Row row = RowOf(code);
    IReadOnlySet<string> boxed = BoxSheets.BoxedIds(row);
    var controls = BoxSheets
      .ControlsOf(row)
      .Where(c =>
        (string)c["kind"]! != "part" && boxed.Contains((string)c["id"]!)
      )
      .Select(c =>
        ((string)c["id"]!, (int?)c["stage"] ?? 0, (string)c["kind"]!)
      )
      .ToList();
    Assert.NotEmpty(controls);
    IReadOnlyDictionary<string, string> within = BoxSheets.WithinOf(row);
    IReadOnlySet<string> openOnly = BoxSheets.OpenOnlyOf(row);
    var found = new List<string>();
    foreach (JToken sample in JObject.Parse(BoxSheets.Text(row))["samples"]!) {
      int stage = (int)sample["stage"]!;
      var open = sample["open"]!.Select(o => (string)o!).ToHashSet();
      var ids = sample["cells"]!
        .SelectMany(c => c["selection"]!)
        .Select(b => (string?)b["id"])
        .ToHashSet();
      foreach ((string id, int from, string kind) in controls) {
        if (kind == "door" && open.Contains(id))
          continue;
        bool nested =
          within.TryGetValue(id, out string? outer) && open.Contains(outer);
        bool held = stage >= from && !nested && !openOnly.Contains(id);
        if (ids.Contains(id) != held)
          found.Add(
            $"{code} stage {stage} open [{string.Join(",", open)}]: {id} (stage {from}) {(ids.Contains(id) ? "shown" : "hidden")}"
          );
      }
    }
    Assert.Empty(found);
  }

  // Fails when a sheet's frame is a variant of another row, or one whose StructureAngle is not 0, as naming the first
  // variant instead of the one at 0 gives the bolt cutter, the watt engine, the casting blocks and the rolling mill.
  [Theory]
  [MemberData(nameof(Codes))]
  public void The_frame_is_a_variant_of_the_sheet_at_angle_0(string code) {
    BoxSheets.Row row = RowOf(code);
    string? frame = (string?)JObject.Parse(BoxSheets.Text(row))["frame"];

    Assert.NotNull(frame);
    Assert.Contains(frame, BoxSheets.CodesOf(row));
    Assert.Equal(0, BoxSheets.Angles[frame]);
  }

  // Fails when a frame is not the variant the game leaves unturned: the bolt cutter turns its north variant 180, the
  // watt engine and the sand bed add 180 to the side, the rolling mill turns ns 90, the cupola top keeps the side.
  [Theory]
  [InlineData("boltcutter", "iiex:forming-boltcutter-s")]
  [InlineData("watt", "iiex:enginewatt-s")]
  [InlineData("sandbed", "iiex:casting-sandbed-s")]
  [InlineData("rollingmill", "iiex:forming-rollingmill-n")]
  [InlineData("cupolatop", "iiex:furnace-cupolatop-n")]
  public void The_frame_is_the_unturned_variant(string code, string frame) =>
    Assert.Equal(
      frame,
      (string?)JObject.Parse(BoxSheets.Text(RowOf(code)))["frame"]
    );

  // Fails when a sheet's read-only reason or type is not what its row in megablock-boxes.json and its variant
  // name, or its finished stage is not the last stage it draws and samples.
  [Theory]
  [MemberData(nameof(Codes))]
  public void The_sheet_agrees_with_its_row(string code) {
    BoxSheets.Row row = RowOf(code);
    JObject sheet = Sheet(code);

    Assert.Equal(BoxSheets.PendingOf(row.Machine), (string?)sheet["readOnly"]);
    Assert.Equal(row.Variant, (string?)sheet["type"]);
    Assert.Equal(row.FinishedStage, (int)sheet["finishedStage"]!);
    Assert.Equal(
      row.FinishedStage,
      sheet["samples"]!.Max(s => (int)s["stage"]!)
    );
    Assert.Equal(row.FinishedStage + 1, sheet["drawn"]!.Count());
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          ((string)sheet["golden"]!)["mods/iiex/".Length..]
        )
      ),
      $"{code}: the golden {sheet["golden"]} is not on disk"
    );
  }

  // Fails when a golden that sets its attributes by type has no type on its sheet: the floor flask sheets would open
  // on the golden's attributes, which hold no cells.
  [Theory]
  [InlineData("floorflask-floor", "*-floor-*")]
  [InlineData("floorflask-pit", "*-pit-*")]
  public void A_golden_set_by_type_names_its_type(string code, string type) =>
    Assert.Equal(type, (string?)Sheet(code)["type"]);

  private static IEnumerable<string> GoldenFiles() =>
    SelectorCoverage
      .GoldenBlocktypes("iiex")
      .Select(rel => Path.Combine(RepoPaths.Root, rel));

  // Fails when a golden with filler cells and a construction has no row, or its row's sheet is not on disk.
  [Fact]
  public void Every_staged_golden_has_a_sheet() {
    var missing = new List<string>();
    foreach (string file in GoldenFiles()) {
      JObject golden = DefinitionLayouts.Resolved(
        JObject.Parse(File.ReadAllText(file))
      );
      var attributes = golden["attributesByType"] is JObject byType
        ? byType.Properties().Select(p => (JObject)p.Value)
        : [golden["attributes"] as JObject ?? new JObject()];
      int staged = attributes.Count(a =>
        a["fillerOffsets"] is JArray { Count: > 0 }
      );
      if (
        staged == 0
        || !golden.ToString().Contains("\"ExRightClickConstructable\"")
      )
        continue;
      string name = Path.GetFileNameWithoutExtension(file);
      int sheets = BoxSheets.Rows.Count(r =>
        r.Code == name || r.Code.StartsWith(name + "-")
      );
      if (
        sheets != staged
        || !BoxSheets
          .Rows.Where(r => r.Code == name || r.Code.StartsWith(name + "-"))
          .All(r => File.Exists(BoxSheets.FilePath(r.Code)))
      )
        missing.Add($"{name}: {staged} variant(s), {sheets} sheet(s)");
    }
    Assert.Empty(missing);
  }

  // Fails when a golden with filler cells, no construction and a controls attribute has no row, or its sheet is not
  // one stage drawing the shape's selectiveElements.
  [Fact]
  public void An_unstaged_measured_megablock_has_a_sheet() {
    var found = new List<string>();
    var missing = new List<string>();
    foreach (string file in GoldenFiles()) {
      JObject golden = DefinitionLayouts.Resolved(
        JObject.Parse(File.ReadAllText(file))
      );
      if (
        golden.ToString().Contains("\"ExRightClickConstructable\"")
        || golden["attributesByType"] != null
        || golden["attributes"]?["fillerOffsets"] is not JArray { Count: > 0 }
        || golden["attributes"]?["controls"] is not JArray { Count: > 0 }
      )
        continue;
      string name = Path.GetFileNameWithoutExtension(file);
      found.Add(name);
      if (BoxSheets.Rows.SingleOrDefault(r => r.Code == name) is not { } row) {
        missing.Add(name);
        continue;
      }
      JObject sheet = Sheet(name);
      string[] shown =
      [
        .. (golden["shape"]?["selectiveElements"] ?? new JArray()).Select(e =>
          (string)e!
        ),
      ];
      if (
        row.FinishedStage != 0
        || !sheet["drawn"]![0]!.Select(e => (string)e!).SequenceEqual(shown)
      )
        missing.Add(name);
    }
    Assert.Contains("cokechargedoor", found);
    Assert.Empty(missing);
  }

  // Fails when a sheet file in the folder is the Code of no row, as a renamed or unstaged golden leaves it.
  [Fact]
  public void Every_sheet_file_has_a_row() {
    var codes = BoxSheets.Rows.Select(r => r.Code).ToHashSet();
    var orphans = Directory
      .EnumerateFiles(Path.GetDirectoryName(BoxSheets.FilePath("x"))!, "*.json")
      .Select(f => Path.GetFileNameWithoutExtension(f))
      .Where(n => !codes.Contains(n))
      .ToList();
    Assert.Empty(orphans);
  }

  // Fails when an override names no row, or draws at no stage anything other than what the construction's stages
  // cumulate, so that dropping it would leave every sheet as it is.
  [Fact]
  public void Every_override_draws_what_the_construction_does_not() {
    var unused = new List<string>();
    foreach (string name in BoxSheets.Overrides.Keys) {
      BoxSheets.Row row = RowOf(name);
      if (
        Enumerable
          .Range(0, row.FinishedStage + 1)
          .All(s => row.Drawn(s).SequenceEqual(row.Constructed(s)))
      )
        unused.Add(name);
    }
    Assert.Empty(unused);
  }

  // Fails when a stage that removes an element leaves its pattern in the drawn list: the roof's centring is built at
  // stage 0 and struck at stage 4.
  [Fact]
  public void A_removing_stage_drops_its_pattern() {
    BoxSheets.Row row = RowOf("puddlingroof");

    Assert.Contains("Centring/*", row.Drawn(3));
    Assert.DoesNotContain("Centring/*", row.Drawn(4));
    Assert.DoesNotContain(
      "Centring/*",
      Sheet("puddlingroof")["drawn"]![4]!.Select(e => (string)e!)
    );
  }

  // Fails when the shaper's sheet stops following its four stages: the toolhead and ram group is drawn from stage 3
  // only (mutant: the last stage's AddElements dropped).
  [Fact]
  public void The_shaper_sheet_draws_its_toolhead_at_the_last_stage() {
    BoxSheets.Row row = RowOf("shaper");

    Assert.Equal(3, row.FinishedStage);
    Assert.DoesNotContain("WorkPart/*", row.Drawn(2));
    Assert.Contains("WorkPart/*", row.Drawn(3));
    Assert.DoesNotContain(
      "WorkPart/*",
      Sheet("shaper")["drawn"]![2]!.Select(e => (string)e!)
    );
    Assert.Contains(
      "WorkPart/*",
      Sheet("shaper")["drawn"]![3]!.Select(e => (string)e!)
    );
  }

  // Fails when the drilling machine's sheet stops following its ten stages: the spindle group is drawn from stage 8
  // only (mutant: that stage's AddElements dropped), and the belt is no element, it runs as a strap on the entity.
  [Fact]
  public void The_drilling_sheet_draws_its_spindle_at_stage_eight() {
    BoxSheets.Row row = RowOf("drillingpress");

    Assert.Equal(9, row.FinishedStage);
    Assert.DoesNotContain("DrillHousing/Spindle/*", row.Drawn(7));
    Assert.Contains("DrillHousing/Spindle/*", row.Drawn(8));
    Assert.DoesNotContain("Belt/*", row.Drawn(9));
    Assert.DoesNotContain(
      "DrillHousing/Spindle/*",
      Sheet("drillingpress")["drawn"]![7]!.Select(e => (string)e!)
    );
    Assert.Contains(
      "DrillHousing/Spindle/*",
      Sheet("drillingpress")["drawn"]![8]!.Select(e => (string)e!)
    );
  }

  // Fails when a roll family's choice draws another family's rollers (one family's group swapped for another's) or
  // none: each choice holds its own top roller and no other family's.
  [Fact]
  public void Each_roll_family_draws_its_own_rollers() {
    BoxSheets.RefitSlot rolls = Assert.Single(BoxSheets.Refits["rollingmill"]);
    string[] families =
    [
      .. ShippedRollSets
        .Types.Select(t => ShippedRollSets.Specs[t].Family)
        .Distinct(),
    ];
    Assert.Equal(families, rolls.Choices.Select(c => c.Name));
    string[] shape = ShapePaths(RowOf("rollingmill"));
    foreach (BoxSheets.RefitChoice choice in rolls.Choices) {
      string[] drawn = [.. shape.Where(p => Under(p, choice.Elements))];
      Assert.Contains(RollingMillLayout.TopRollPathFor(choice.Name)!, drawn);
      foreach (string other in families.Where(f => f != choice.Name))
        Assert.DoesNotContain(RollingMillLayout.TopRollPathFor(other)!, drawn);
    }
  }

  // Fails when a refit choice names an element its shape does not carry, which the game drops without a word, or a
  // sheet's refits name no row.
  [Fact]
  public void Every_refit_choice_names_elements_of_its_shape() {
    var missing = new List<string>();
    foreach ((string code, BoxSheets.RefitSlot[] slots) in BoxSheets.Refits) {
      string[] shape = ShapePaths(RowOf(code));
      foreach (BoxSheets.RefitSlot slot in slots)
        foreach (BoxSheets.RefitChoice choice in slot.Choices)
          foreach (string element in choice.Elements)
            if (!shape.Contains(element.TrimEnd('*').TrimEnd('/')))
              missing.Add($"{code} {slot.Slot}:{choice.Name} {element}");
    }
    Assert.Empty(missing);
  }

  // A part across the principal cell and the one north of it, ending on the face of a third, and a part with no
  // control.
  private static JObject MovingAttributes() =>
    JObject.Parse(
      """
      {
        "principalCell": { "collisionBoxes": [], "selectionBoxes": [] },
        "fillerOffsets": [
          { "x": 0, "y": 0, "z": -1, "collisionBoxes": [], "selectionBoxes": [] },
          { "x": 0, "y": 0, "z": 1, "collisionBoxes": [], "selectionBoxes": [] }
        ],
        "controls": [{ "id": "lever", "kind": "control", "stage": 1 }],
        "moving": {
          "arm": {
            "control": "lever",
            "boxes": {
              "selection": [[4, 0, -8, 12, 8, 16]],
              "collision": [[4, 0, 2, 12, 4, 6]]
            }
          },
          "ram": { "boxes": { "selection": [[0, 8, 0, 16, 16, 16]] } }
        }
      }
      """
    );

  // Fails when a moving box is not cut to each cell it reaches, one of no volume in a cell is kept, a part with no
  // control gets a control box, or the attributes passed in are written to.
  [Fact]
  public void Moving_boxes_join_the_controls_of_each_cell_they_reach() {
    JObject attributes = MovingAttributes();

    JObject with = BoxSheets.WithMoving(attributes);

    Assert.Equal(
      [("lever", "0.25,0,0,0.75,0.5,1")],
      Controls(with["principalCell"]!)
    );
    Assert.Equal(
      [("lever", "0.25,0,0.5,0.75,0.5,1")],
      Controls(with["fillerOffsets"]![0]!)
    );
    Assert.Null(with["fillerOffsets"]![1]!["controls"]);
    Assert.True(JToken.DeepEquals(MovingAttributes(), attributes));

    static (string, string)[] Controls(JToken cell) =>
      [
        .. cell["controls"]!.Select(c =>
          (
            (string)c["id"]!,
            string.Join(
              ",",
              new[] { "x1", "y1", "z1", "x2", "y2", "z2" }.Select(k =>
                ((float)c["box"]![k]!).ToString(
                  System.Globalization.CultureInfo.InvariantCulture
                )
              )
            )
          )
        ),
      ];
  }

  // Fails when a sample holds a moving box of a control above its stage, lacks one at or above it, or drops the box
  // of a part with no control; or a sheet leaves out a moving part's collision box.
  [Fact]
  public void A_sheet_holds_a_moving_box_from_its_controls_stage() {
    JObject attributes = MovingAttributes();
    var def = ExBlockDef
      .Create("iiex", "movingsheet")
      .RootKey("attributes", attributes);
    var row = new BoxSheets.Row(
      "movingsheet",
      () => def,
      "BlockShaper:shaper",
      null,
      1,
      _ => [],
      _ => []
    );

    JToken samples = JObject.Parse(BoxSheets.Text(row))["samples"]!;

    Assert.Equal([null], Ids(samples[0]!));
    Assert.Equal(["lever", null], Ids(samples[1]!));
    Assert.Empty(samples[0]!["cells"]![0]!["collision"]!);
    Assert.Single(samples[1]!["cells"]![0]!["collision"]!);

    static string?[] Ids(JToken sample) =>
      [.. sample["cells"]![0]!["selection"]!.Select(b => (string?)b["id"])];
  }

  // Fails when a moving part's control does not count as boxed.
  [Fact]
  public void A_moving_parts_control_is_boxed() =>
    Assert.Contains("turret", BoxSheets.BoxedIds(RowOf("lathe")));

  private static bool Under(string path, IEnumerable<string> patterns) =>
    patterns.Any(e =>
      e.EndsWith("/*", StringComparison.Ordinal)
        ? path == e[..^2] || path.StartsWith(e[..^1], StringComparison.Ordinal)
        : path == e
    );

  // The element paths of the shape the row's frame variant draws.
  private static string[] ShapePaths(BoxSheets.Row row) {
    JObject def = row.Def().ToJson();
    string frame = new Vintagestory.API.Common.AssetLocation(
      BoxSheets.FrameOf(row)!
    ).Path;
    JToken? shape =
      (def["shapebytype"] as JObject)
        ?.Properties()
        .FirstOrDefault(p => WildcardUtil.Match(p.Name, frame))
        ?.Value
      ?? def["shape"];
    string location = (string)shape!["base"]!;
    string domain = location[..location.IndexOf(':')];
    string file = Path.Combine(
      RepoPaths.Assets(domain),
      "shapes",
      location[(location.IndexOf(':') + 1)..] + ".json"
    );
    return Paths(JObject.Parse(File.ReadAllText(file))["elements"]!);
  }

  private static string[] Paths(JToken elements, string prefix = "") =>
    [
      .. elements.SelectMany(e =>
      {
        string path = prefix + (string)e["name"]!;
        return new[] { path }.Concat(
          Paths(e["children"] ?? new JArray(), path + "/")
        );
      }),
    ];
}
