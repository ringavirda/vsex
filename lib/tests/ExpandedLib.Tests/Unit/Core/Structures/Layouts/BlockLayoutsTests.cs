using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A block's cells, boxes, controls and stage elements read from its layout, from its attributes
/// without one, and each refusal of a definition that holds what the layout does.</summary>
[Collection("WorldState")]
public class BlockLayoutsTests {
  private static readonly ConcurrentDictionary<string, string> Files = new();
  private static int _next;

  static BlockLayoutsTests() {
    System.Func<AssetLocation, string?>? repository = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      Files.TryGetValue(at.ToString(), out string? text)
        ? text
        : repository?.Invoke(at);
  }

  // The logger of a world an earlier test loaded would take the refusals these tests cause.
  public BlockLayoutsTests() => LayoutTexts.ResetForWorld();

  // Three cells: the principal, (1, 0, 0) with a staged box and (2, 0, 0) with no box key.
  private const string Fixture = """
    {
      "schema": 1,
      "controls": [
        { "id": "nest", "kind": "slot", "alsoIds": ["work"], "stage": "blade" },
        { "id": "arm", "kind": "slot" }
      ],
      "stages": [
        { "name": "frame", "elements": ["Root/Frame", "Root/Jig"] },
        { "name": "blade", "elements": ["Root/Blade"], "removes": ["Root/Jig"] }
      ],
      "cells": [
        { "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 8, 16] }] },
        { "at": [1, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 4, 16] },
                                         { "box": [0, 4, 0, 16, 8, 16], "stage": "blade" }] },
        { "at": [2, 0, 0] }
      ]
    }
    """;

  // Fixture with letters on the principal and on (1, 0, 0).
  private static readonly string Lettered = Fixture
    .Replace("\"at\": [0, 0, 0],", "\"at\": [0, 0, 0], \"attachFaces\": \"s\",")
    .Replace(
      "\"at\": [1, 0, 0],",
      "\"at\": [1, 0, 0], \"attachFaces\": \"nu\","
    );

  private const string Stages =
    """[{ "name": "frame" }, { "name": "blade" }]""";

  private static string Named(string json) {
    string name = "f" + System.Threading.Interlocked.Increment(ref _next);
    Files[$"layouttest:layouts/{name}.json"] = json;
    return "layouttest:" + name;
  }

  private static BlockFilledMegastructure Stand(
    JObject attributes,
    string? stages
  ) {
    var block = new BlockFilledMegastructure();
    TestBlocks.Configure(block, "layouttest:bench", 1);
    block.Attributes = new JsonObject(attributes);
    if (stages != null)
      block.BlockEntityBehaviors =
      [
        new BlockEntityBehaviorType
        {
          Name = nameof(ExRightClickConstructable),
          properties = new JsonObject(
            new JObject { ["stages"] = JArray.Parse(stages) }
          ),
        },
      ];
    return block;
  }

  private static BlockFilledMegastructure Bench(
    string json = Fixture,
    string rows = "[]",
    string? stages = Stages
  ) =>
    Stand(
      new JObject {
        ["layout"] = Named(json),
        ["fillerOffsets"] = JArray.Parse(rows),
      },
      stages
    );

  #region Layout

  // Fails when the accessor ignores the layout: the block then has its behaviour rows only and no boxes.
  // Fails when ReadFile skips the file or answers a missing one with an empty layout.
  [Fact]
  public void ReadFile_answers_a_file_no_block_names_and_refuses_a_missing_one() {
    LayoutAsset read = BlockLayouts.ReadFile(
      Named(
        """{ "schema": 1, "cells": [{ "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 8, 16] }] }] }"""
      )
    );

    Assert.Equal(
      new Cuboidf(0, 0, 0, 1, 0.5f, 1),
      Assert.Single(read.ToCellBoxes()[(0, 0, 0)].Collision!)
    );
    Assert.Throws<LayoutException>(() =>
      BlockLayouts.ReadFile("layouttest:nosuch")
    );
  }

  [Fact]
  public void Layout_gives_every_cell_box_and_control() {
    BlockFilledMegastructure block = Bench(
      rows: """[{ "x": 2, "y": 0, "z": 0, "portFace": "e", "portNetwork": "steam" }]"""
    );

    List<FillerOffset> cells = StructureFillers.ReadOffsets(
      block.FillerOffsets
    );
    Assert.Equal([1, 2], cells.Select(c => c.Offset.X));
    Assert.Single(cells[0].Boxes!.At(0).Collision!);
    Assert.Equal(2, cells[0].Boxes!.At(1).Collision!.Length);
    Assert.Null(cells[1].Boxes);
    Assert.Equal(("e", "steam"), (cells[1].PortFace, cells[1].PortNetworkType));
    Assert.Equal(0.5f, ControlBoxes.PrincipalRow(block)!.Collision![0].Y2);
    Assert.Null(BlockLayouts.FailureOf(block));
  }

  // Fails when a control's stage is dropped: the nest would then stand from stage 0.
  [Fact]
  public void Layout_control_keeps_its_stage_and_ids() {
    BlockControl nest = BlockControls.Find(Bench(), "nest")!;

    Assert.Equal(1, nest.Stage);
    Assert.Equal("slot", nest.Kind);
    Assert.Equal(["work"], nest.AlsoIds);
  }

  // Fails when a stage's elements are not taken by its name, or its removes are lost.
  [Fact]
  public void Stages_draw_the_elements_of_their_name() {
    ExConstructionStage[] stages =
    [
      new() { Name = "blade" },
      new() { Name = "frame" },
    ];

    Assert.Same(stages, BlockLayouts.FillStages(Bench(), stages));
    Assert.Equal(["Root/Blade"], stages[0].AddElements!);
    Assert.Equal(["Root/Jig"], stages[0].RemoveElements!);
    Assert.Equal(["Root/Frame", "Root/Jig"], stages[1].AddElements!);
  }

  // Fails when the merge loses or swaps a cell, a box, an attach face or a behaviour: the cold blast hearth's
  // 94 rows, split into a layout and the definition's half, must read back as they were.
  [Fact]
  public void Hearth_rows_split_and_merged_read_back() {
    var rows = JArray.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Root,
          "lib",
          "tests/ExpandedLib.Tests/Data/Structures/hearth-fillers.json"
        )
      )
    );
    string[] does = ["x", "y", "z", "attachFaces", "behaviors"];
    var kept = new JArray(
      rows.Select(r => new JObject(
        ((JObject)r).Properties().Where(p => does.Contains(p.Name))
      ))
    );
    string[] stages = [.. Enumerable.Range(0, 13).Select(i => $"s{i}")];
    JObject Box(JToken b) {
      var box = new JObject {
        ["box"] = new JArray(
          new[] { "x1", "y1", "z1", "x2", "y2", "z2" }.Select(k =>
            (float)b[k]! * 16f
          )
        ),
      };
      foreach (string key in new[] { "stage", "until" })
        if (b[key] != null)
          box[key] = stages[(int)b[key]!];
      return box;
    }
    var cells = new JArray(
      rows.Select(r => {
        var cell = new JObject {
          ["at"] = new JArray(r["x"]!, r["y"]!, r["z"]!),
        };
        if (r["collisionBox"] is { } one)
          cell["collision"] = new JArray(Box(one));
        if (r["collisionBoxes"] is JArray many)
          cell["collision"] = new JArray(many.Select(Box));
        if (r["selectionBoxes"] is JArray selection)
          cell["selection"] = new JArray(selection.Select(Box));
        if (r["controls"] is JArray controls)
          cell["controls"] = new JArray(
            controls.Select(c => new JObject {
              ["id"] = c["id"]!,
              ["box"] = Box(c["box"]!),
            })
          );
        return cell;
      })
    );
    var layout = new JObject {
      ["schema"] = 1,
      ["controls"] = JArray.Parse(
        """[{ "id": "irontap" }, { "id": "slagnotch" }]"""
      ),
      ["stages"] = new JArray(
        stages.Select(s => new JObject {
          ["name"] = s,
          ["elements"] = new JArray(),
        })
      ),
      ["cells"] = cells,
    };
    Block block = Bench(
      layout.ToString(),
      kept.ToString(),
      new JArray(stages.Select(s => new JObject { ["name"] = s })).ToString()
    );

    Assert.Equal(94, rows.Count);
    Assert.Null(BlockLayouts.FailureOf(block));
    JToken[] merged = [.. BlockLayouts.FillerOffsets(block)!.Token];
    Assert.Equal(94, merged.Length);
    for (int i = 0; i < merged.Length; i++) {
      // CellBoxes.Read appends a control box that no selection box names.
      var expected = (JObject)rows[i].DeepClone();
      expected.Remove("collisionBox");
      CellBoxes.Read(new JsonObject(rows[i]))!.WriteTo(expected);
      Assert.True(
        DefinitionParity.Equal(expected, merged[i]),
        $"{expected} became {merged[i]}"
      );
    }
  }

  // Fails when a cell's letters do not reach its row (mutant: Merged writes none).
  [Fact]
  public void Layout_face_letters_reach_the_filler_cells() {
    List<FillerOffset> cells = StructureFillers.ReadOffsets(
      BlockLayouts.FillerOffsets(
        Bench(
          json: Lettered,
          rows: """[{ "x": 1, "y": 0, "z": 0, "allowAttach": false }]"""
        )
      )
    );

    Assert.Equal("nu", cells.Single(c => c.Offset.X == 1).AttachFaces);
    Assert.Null(cells.Single(c => c.Offset.X == 2).AttachFaces);
  }

  // Fails when the principal's letters are not taken from cell [0, 0, 0] (mutant: PrincipalFaces null).
  [Fact]
  public void Principal_face_letters_come_from_its_own_cell() {
    Assert.Equal("s", BlockLayouts.PrincipalAttachFaces(Bench(json: Lettered)));
    Assert.Null(BlockLayouts.PrincipalAttachFaces(Bench()));
  }

  #endregion

  #region Attributes only

  // Fails when a block with no layout stops reading its live attributes.
  [Fact]
  public void Block_without_a_layout_reads_its_attributes() {
    JObject attributes = JObject.Parse(
      """
      { "fillerOffsets": [{ "x": 1, "y": 0, "z": 0 }],
        "principalCell": { "collisionBoxes": [] },
        "controls": [{ "id": "nest", "stage": 2 }] }
      """
    );
    var block = Stand(attributes, null);
    ExConstructionStage[] stages = [new() { AddElements = ["Root"] }];

    Assert.Null(BlockLayouts.Of(block));
    Assert.Same(attributes["fillerOffsets"], block.FillerOffsets!.Token);
    Assert.Empty(ControlBoxes.PrincipalRow(block)!.Collision!);
    Assert.Equal(2, BlockControls.Of(block).Single().Stage);
    Assert.Equal(
      ["Root"],
      BlockLayouts.FillStages(block, stages)![0].AddElements!
    );
  }

  #endregion

  #region Load errors

  private static string FieldOf(Block block) =>
    BlockLayouts.FailureOf(block)!.Field;

  // Fails when a table of the old form is let through beside a layout.
  [Theory]
  [InlineData("principalCell", "{ \"collisionBoxes\": [] }")]
  [InlineData("controls", "[]")]
  public void Old_table_beside_a_layout_fails(string key, string value) {
    Block block = Bench();
    block.Attributes.Token[key] = JToken.Parse(value);

    Assert.Equal($"attributes.{key}", FieldOf(block));
    Assert.Null(BlockLayouts.FillerOffsets(block));
    Assert.Null(BlockLayouts.PrincipalCell(block));
    Assert.Empty(BlockLayouts.Controls(block));
  }

  // Each row fails when its check is dropped.
  [Theory]
  [InlineData(
    """[{ "x": 1, "y": 0, "z": 0, "collisionBoxes": [] }]""",
    "attributes.fillerOffsets[0].collisionBoxes"
  )]
  [InlineData("""[{ "x": 7, "allowAttach": true }]""", "cells")]
  [InlineData("""[{ "allowAttach": true }]""", "attributes.fillerOffsets[0]")]
  [InlineData("""[{ "x": 1 }, { "x": 1 }]""", "attributes.fillerOffsets[1]")]
  [InlineData("[1]", "attributes.fillerOffsets[0]")]
  public void Row_the_layout_cannot_take_fails(string rows, string field) =>
    Assert.Equal(field, FieldOf(Bench(rows: rows)));

  // Each row fails when its check is dropped.
  [Theory]
  [InlineData(
    """[{ "name": "frame", "addElements": ["Root"] }, { "name": "blade" }]""",
    "ExRightClickConstructable.stages[0].addElements"
  )]
  [InlineData(
    """[{ "name": "frame" }, { "name": "blade", "removeElements": ["Root"] }]""",
    "ExRightClickConstructable.stages[1].removeElements"
  )]
  [InlineData(
    """[{ "name": "frame" }, {}]""",
    "ExRightClickConstructable.stages[1].name"
  )]
  [InlineData(
    """[{ "name": "frame" }, { "name": "frame" }]""",
    "ExRightClickConstructable.stages[1].name"
  )]
  public void Stage_the_layout_cannot_take_fails(string stages, string field) =>
    Assert.Equal(field, FieldOf(Bench(stages: stages)));

  // Fails when the letters are accepted beside a row's (mutant: no clash check).
  [Theory]
  [InlineData("\"attachFaces\": \"s\"")]
  [InlineData("\"allowAttach\": true")]
  public void Face_letters_beside_a_rows_own_fail(string key) =>
    Assert.Equal(
      "cells (1, 0, 0).attachFaces",
      FieldOf(
        Bench(
          json: Lettered,
          rows: $$"""[{ "x": 1, "y": 0, "z": 0, {{key}} }]"""
        )
      )
    );

  // Fails when a missing file is not a failure that names the reference.
  [Fact]
  public void Missing_file_fails() {
    Block block = Stand(new JObject { ["layout"] = "layouttest:none" }, null);

    Assert.Contains(
      "'layouttest:none'",
      BlockLayouts.FailureOf(block)!.Message
    );
  }

  #endregion

  #region Shape

  private static readonly string[] Paths =
  [
    "Root",
    "Root/Frame",
    "Root/Jig",
    "Root/Blade",
  ];

  private static string? ShapeField(string[] paths, string[]? unbuilt) {
    Block block = Bench();
    block.Shape = new CompositeShape {
      Base = new AssetLocation("layouttest:block/bench"),
      SelectiveElements = unbuilt,
    };
    try {
      BlockLayouts.CheckShape(
        block,
        BlockLayouts.Of(block)!,
        at => at.Path == "shapes/block/bench.json" ? paths : null
      );
      return null;
    } catch (LayoutException failure) {
      return failure.Field;
    }
  }

  // Fails when a layout with no stage skips the elements of its controls.
  [Theory]
  [InlineData("Root/Blade", null)]
  [InlineData("Root/Blad", "controls[0].elements[0]")]
  public void Control_elements_are_checked_without_a_stage(
    string element,
    string? field
  ) {
    Block block = Stand(
      new JObject {
        ["layout"] = Named(
          $$"""{"schema": 1, "controls": [{"id": "nest", "elements": ["{{element}}"]}], "cells": [{"at": [0, 0, 0]}]}"""
        ),
      },
      null
    );
    block.Shape = new CompositeShape {
      Base = new AssetLocation("layouttest:block/bench"),
    };
    string? failed = null;
    try {
      BlockLayouts.CheckShape(block, BlockLayouts.Of(block)!, _ => Paths);
    } catch (LayoutException failure) {
      failed = failure.Field;
    }
    Assert.Equal(field, failed);
  }

  // Fails when the elements are not checked, or the unbuilt shape is not compared with the first stage.
  [Fact]
  public void Shape_must_hold_the_elements_and_draw_the_first_stage() {
    Assert.Null(ShapeField(Paths, null));
    Assert.Null(ShapeField(Paths, ["Root/Jig/*", "Root/Frame/*"]));
    Assert.Equal("stages[1].elements[0]", ShapeField(Paths[..3], null));
    Assert.Equal("stages", ShapeField(Paths, ["Root/Frame/*"]));
  }

  #endregion

  #region World

  // Fails when a second registration replaces the instance the asset manager compares by reference, or the
  // category misses a side.
  [Fact]
  public void Category_is_registered_once_for_both_sides() {
    AssetCategory first = LayoutTexts.Category();

    Assert.Same(first, LayoutTexts.Category());
    Assert.Equal(EnumAppSide.Universal, first.SideType);
    Assert.Same(first, new AssetLocation("a:layouts/b.json").Category);
  }

  // Fails when the files are not read, a failure is logged per variant, or a new world keeps the old files.
  [Fact]
  public void World_reads_the_files_and_logs_a_failure_once() {
    IAsset asset = Substitute.For<IAsset>();
    asset.Location.Returns(new AssetLocation("layoutworld:layouts/one.json"));
    asset.ToText().Returns(Fixture.Replace("\"schema\": 1", "\"schema\": 2"));
    var log = new RecordingLogger();
    log.Expect(EnumLogType.Error, "layoutworld:layouts/one.json");
    var api = Substitute.For<ICoreAPI>();
    api.Assets.GetMany("layouts/").Returns([asset]);
    api.Logger.Returns(log);
    var attributes = new JObject { ["layout"] = "layoutworld:one" };

    LayoutTexts.Load(api);
    try {
      for (int i = 0; i < 2; i++)
        Assert.Equal("schema", FieldOf(Stand(attributes, Stages)));
      string line = Assert.Single(log.Errors, e => e.Contains("layoutworld"));
      Assert.Contains("schema", line);
    } finally {
      LayoutTexts.ResetForWorld();
    }
    Assert.Null(LayoutTexts.Read(new("layoutworld:layouts/one.json")));
  }

  #endregion

  #region Definition

  // Fails when a definition loses its reference or stage names, or the resolved one lacks what the file gives.
  [Fact]
  public void Definition_resolves_with_its_layout() {
    string reference = Named(Fixture);
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "bench")
      .Layout(reference)
      .Construction(c =>
        c.Stage("frame", _ => { }).Stage("blade", s => s.OpensPorts())
      );
    JObject json = def.ToJson();

    Assert.Equal(reference, (string?)json["attributes"]!["layout"]);
    Assert.Equal(
      ["frame", "blade"],
      json.SelectTokens("$.entityBehaviors[*].properties.stages[*].name")
        .Select(n => (string)n!)
    );

    JObject resolved = DefinitionLayouts.Resolved(def);
    var attributes = (JObject)resolved["attributes"]!;
    Assert.Null(attributes["layout"]);
    Assert.Equal(2, ((JArray)attributes["fillerOffsets"]!).Count);
    Assert.NotNull(attributes["principalCell"]);
    Assert.Equal(1, (int)attributes["controls"]![0]!["stage"]!);
    Assert.Equal(
      ["Root/Blade"],
      resolved
        .SelectTokens("$..stages[1].addElements[*]")
        .Select(e => (string)e!)
    );
  }

  // Fails when a refit's elements are looked for among the base's stages, or its cells are written as the base's.
  [Fact]
  public void Definition_resolves_a_layout_with_a_refit() {
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "bench")
      .Layout(
        Named(
          """
          {
            "schema": 1,
            "stages": [
              { "name": "bed", "elements": ["Bed"] },
              { "name": "layouttest:hood/bed", "elements": ["Hood"], "removes": ["Bed"] }
            ],
            "cells": [
              { "at": [1, 0, 0] },
              { "at": [0, 1, 0], "collision": [{ "box": [0, 0, 0, 16, 8, 16], "stage": "layouttest:hood/bed" }] }
            ]
          }
          """
        )
      )
      .Construction(c =>
        c.Stage("bed", _ => { })
          .Refit(
            "layouttest:hood",
            "top",
            "test:diagram",
            r => r.Stage("bed", _ => { })
          )
      );

    JObject resolved = DefinitionLayouts.Resolved(def);

    JToken build = resolved.SelectToken("$.entityBehaviors[0].properties")!;
    Assert.Equal(
      ["Bed"],
      build["stages"]![0]!["addElements"]!.Values<string>()
    );
    JToken hood = build["refits"]![0]!["stages"]![0]!;
    Assert.Equal(["Hood"], hood["addElements"]!.Values<string>());
    Assert.Equal(["Bed"], hood["removeElements"]!.Values<string>());
    Assert.Equal(
      1,
      (int)resolved["attributes"]!["fillerOffsets"]!.Single()["x"]!
    );
  }

  // Fails when an emptied cell is taken for the refit's own, or its boxes cannot be selected; without the mark it is the
  // refit's.
  [Theory]
  [InlineData("", 1)]
  [InlineData("\"emptied\": true, ", 2)]
  public void Emptied_cell_with_a_refits_boxes_is_the_machines(
    string mark,
    int held
  ) {
    var attributes = new JObject {
      ["layout"] = Named(
        $$"""
        { "schema": 1, "stages": [
          { "name": "bed", "elements": ["Bed"] },
          { "name": "layouttest:a/on", "elements": ["A"] }],
          "cells": [{ "at": [1, 0, 0] },
          { "at": [0, 1, 0], {{mark}}"collision": [{ "box": [0, 0, 0, 16, 8, 16], "stage": "layouttest:a/on" }] }] }
        """
      ),
    };

    BlockLayouts.Tables tables = BlockLayouts.Resolve(
      attributes,
      JArray.Parse("""[{ "name": "bed" }]"""),
      JArray.Parse(
        """[{ "name": "layouttest:a", "stages": [{ "name": "on" }] }]"""
      )
    );

    Assert.Equal(held, tables.Fillers!.Count);
    Assert.Equal(2 - held, tables.RefitOwners.Count);
    if (held == 1)
      return;
    JToken row = tables.Fillers.Single(r => (int)r["y"]! == 1);
    Assert.Equal(StagePoint.Of(0, 1), (int)row["collisionBox"]!["stage"]!);
    Assert.Null(row["selectionBoxes"]);
  }

  // Fails when a cell of refits in two slots, or a port named where there is none, is let in.
  [Theory]
  [InlineData("top", null, null, "is taken by")]
  [InlineData("top", "layouttest:a", null, null)]
  [InlineData("side", null, null, null)]
  [InlineData("side", null, 1, null)]
  [InlineData("side", null, 2, "has no port")]
  [InlineData("side", null, 0, "opens unnamed")]
  public void Refit_cells_and_ports_are_checked(
    string slot,
    string? need,
    int? opensAt,
    string? fault
  ) {
    var attributes = new JObject {
      ["layout"] = Named(
        """
        { "schema": 1, "stages": [
          { "name": "bed", "elements": ["Bed"] },
          { "name": "layouttest:a/on", "elements": ["A"] },
          { "name": "layouttest:b/on", "elements": ["B"] }],
          "cells": [
          { "at": [1, 0, 0] }, { "at": [2, 0, 0] },
          { "at": [0, 1, 0], "collision": [
            { "box": [0, 0, 0, 16, 8, 16], "stage": "layouttest:a/on" },
            { "box": [0, 0, 0, 16, 16, 16], "stage": "layouttest:b/on" }] }] }
        """
      ),
      ["fillerOffsets"] = JArray.Parse(
        """[{ "x": 1, "y": 0, "z": 0, "portFace": "e" }, { "x": 0, "y": 1, "z": 0, "portFace": "u" }]"""
      ),
    };
    var second = new JObject {
      ["name"] = "layouttest:b",
      ["slot"] = slot,
      ["need"] = need,
      ["stages"] = JArray.Parse("""[{ "name": "on" }]"""),
    };
    if (opensAt is { } x)
      second["opensPortsAt"] = new JArray(
        new JObject {
          ["x"] = x,
          ["y"] = x == 0 ? 1 : 0,
          ["z"] = 0,
        }
      );
    var refits = new JArray(
      JObject.Parse(
        """{ "name": "layouttest:a", "slot": "side", "stages": [{ "name": "on" }] }"""
      ),
      second
    );
    var stages = JArray.Parse("""[{ "name": "bed" }]""");

    var thrown = Record.Exception(() =>
      BlockLayouts.Resolve(attributes, stages, refits)
    );

    if (fault == null)
      Assert.Null(thrown?.Message);
    else
      Assert.Contains(fault, Assert.IsType<LayoutException>(thrown).Message);
  }

  // Fails when the layout of one type is not read under that type.
  [Fact]
  public void Definition_resolves_a_layout_by_type() {
    string one = """{ "schema": 1, "cells": [{ "at": [0, 1, 0] }] }""";
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "flask")
      .LayoutByType("*-large", Named(one));

    JToken own = DefinitionLayouts.Resolved(def)["attributesByType"]![
      "*-large"
    ]!;
    Assert.Null(own["layout"]);
    Assert.Equal(1, (int)own["fillerOffsets"]!.Single()["y"]!);
  }

  private static JArray BuiltBy(params string[] names) =>
    (JArray)
      ExBlockDef
        .Create("layouttest", "flask")
        .Construction(c => {
          foreach (string name in names)
            c.Stage(name, _ => { });
        })
        .ToJson()["entityBehaviors"]!;

  private static IEnumerable<string> Drawn(JToken behaviors) =>
    behaviors
      .SelectTokens("$..stages[*].addElements[*]")
      .Select(e => (string)e!);

  // Fails when a type's layout is read against the shared construction instead of the one its entityBehaviorsByType
  // row holds, or the shared construction is written to.
  [Fact]
  public void Definition_resolves_a_layout_against_the_construction_of_its_type() {
    string deep =
      """{ "schema": 1, "cells": [{ "at": [0, -1, 0] }], "stages": [{ "name": "bed", "elements": ["Bed", "Deep"] }] }""";
    string flat =
      """{ "schema": 1, "cells": [{ "at": [1, 0, 0] }], "stages": [{ "name": "sand", "elements": ["Bed"] }] }""";
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "flask")
      .LayoutByType("*-deep-*", Named(deep))
      .LayoutByType("*-flat-*", Named(flat))
      .Construction(c => c.Stage("other", _ => { }))
      .RootKeyByType("entityBehaviorsByType", "*-deep-*", BuiltBy("bed"))
      .RootKeyByType("entityBehaviorsByType", "*-flat-*", BuiltBy("sand"));

    JObject resolved = DefinitionLayouts.Resolved(def);

    var byType = (JObject)resolved["entityBehaviorsByType"]!;
    Assert.Equal(["Bed", "Deep"], Drawn(byType["*-deep-*"]!));
    Assert.Equal(["Bed"], Drawn(byType["*-flat-*"]!));
    Assert.Empty(Drawn(resolved["entityBehaviors"]!));
    Assert.Equal(
      -1,
      (int)
        resolved["attributesByType"]!["*-deep-*"]!["fillerOffsets"]!.Single()[
          "y"
        ]!
    );
  }

  // Fails when a layout of the shared attributes leaves a type's own construction without its elements.
  [Fact]
  public void Definition_resolves_a_shared_layout_into_every_construction() {
    string one =
      """{ "schema": 1, "cells": [{ "at": [0, 1, 0] }], "stages": [{ "name": "bed", "elements": ["Bed"] }] }""";
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "flask")
      .Layout(Named(one))
      .RootKeyByType("entityBehaviorsByType", "*-deep-*", BuiltBy("bed"))
      .RootKeyByType("entityBehaviorsByType", "*-flat-*", BuiltBy("bed"));

    JObject resolved = DefinitionLayouts.Resolved(def);

    var byType = (JObject)resolved["entityBehaviorsByType"]!;
    Assert.Equal(["Bed"], Drawn(byType["*-deep-*"]!));
    Assert.Equal(["Bed"], Drawn(byType["*-flat-*"]!));
    Assert.Single((JArray)resolved["attributes"]!["fillerOffsets"]!);
  }

  // Fails when the second type's layout is read against the stages the first one wrote its elements into.
  [Fact]
  public void Definition_resolves_two_layouts_that_draw_a_shared_stage_alike() {
    string low =
      """{ "schema": 1, "cells": [{ "at": [0, 1, 0] }], "stages": [{ "name": "bed", "elements": ["Bed"] }] }""";
    string high =
      """{ "schema": 1, "cells": [{ "at": [0, 2, 0] }], "stages": [{ "name": "bed", "elements": ["Bed"] }] }""";
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "flask")
      .LayoutByType("*-low-*", Named(low))
      .LayoutByType("*-high-*", Named(high))
      .Construction(c => c.Stage("bed", _ => { }));

    JObject resolved = DefinitionLayouts.Resolved(def);

    Assert.Equal(["Bed"], Drawn(resolved["entityBehaviors"]!));
    Assert.Equal(
      2,
      (int)
        resolved["attributesByType"]!["*-high-*"]!["fillerOffsets"]!.Single()[
          "y"
        ]!
    );
  }

  // Fails when Fill overwrites the elements another type's layout gave the stage instead of refusing them.
  [Fact]
  [PlantedDefect(typeof(DefinitionLayouts), nameof(DefinitionLayouts.Resolved))]
  public void Definition_refuses_two_layouts_that_draw_one_stage_differently() {
    string deep =
      """{ "schema": 1, "cells": [{ "at": [0, 1, 0] }], "stages": [{ "name": "bed", "elements": ["Bed", "Deep"] }] }""";
    string flat =
      """{ "schema": 1, "cells": [{ "at": [0, 1, 0] }], "stages": [{ "name": "bed", "elements": ["Bed"] }] }""";
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "flask")
      .LayoutByType("*-deep-*", Named(deep))
      .LayoutByType("*-flat-*", Named(flat))
      .Construction(c => c.Stage("bed", _ => { }));

    var refused = Assert.Throws<InvalidOperationException>(() =>
      DefinitionLayouts.Resolved(def)
    );
    Assert.Equal(
      "The layouts of two types give stage 'bed' different addElements.",
      refused.Message
    );
  }

  // Fails when the JSON of a definition is read without its layout, or is written into.
  [Fact]
  public void Definition_json_resolves_as_its_definition_does() {
    string one = """{ "schema": 1, "cells": [{ "at": [0, 1, 0] }] }""";
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "flask")
      .Layout(Named(one));
    JObject golden = JObject.Parse(def.ToJson().ToString());

    JObject resolved = DefinitionLayouts.Resolved(golden);

    Assert.Single((JArray)resolved["attributes"]!["fillerOffsets"]!);
    Assert.True(JToken.DeepEquals(DefinitionLayouts.Resolved(def), resolved));
    Assert.True(JToken.DeepEquals(def.ToJson(), golden));
  }

  // Fails when the file's moving parts do not reach the definition's JSON.
  [Fact]
  public void Definition_resolves_the_moving_parts_of_its_layout() {
    string one =
      """{ "schema": 1, "cells": [{ "at": [0, 1, 0] }], "moving": { "arm": { "element": "Arm", "source": "clip", "boxes": { "selection": [[1, 2, 3, 4, 5, 6]] } } } }""";
    ExBlockDef def = ExBlockDef
      .Create("layouttest", "flask")
      .Layout(Named(one));

    JObject resolved = DefinitionLayouts.Resolved(def);

    Assert.Equal(
      [1, 2, 3, 4, 5, 6],
      resolved["attributes"]!["moving"]!["arm"]!["boxes"]!["selection"]![
        0
      ]!.Select(v => (int)v)
    );
  }

  // Fails when a reference the loader would refuse is written.
  [Fact]
  public void Definition_refuses_a_bad_reference() {
    var def = ExBlockDef.Create("layouttest", "bench");

    Assert.Throws<LayoutException>(() => def.Layout("bench"));
    Assert.Throws<LayoutException>(() => def.LayoutByType("*", "bench"));
  }

  #endregion
}
