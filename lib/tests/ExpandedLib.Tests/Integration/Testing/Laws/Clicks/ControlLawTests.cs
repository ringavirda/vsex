using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The control law against small machines that each break one rule of a control declaration, and
/// one that declares every awkward shape the law must leave alone.</summary>
public class ControlLawTests {
  private static readonly System.Reflection.Assembly[] Exlib =
  [
    typeof(BlockStructureFiller).Assembly,
  ];

  private static readonly Cuboidf Slab = new(0f, 0f, 0f, 1f, 0.5f, 1f);
  private static readonly Cuboidf HalfSlab = new(0f, 0f, 0f, 0.5f, 0.5f, 1f);
  private static readonly Cuboidf Dial = new(
    0.25f,
    0.5f,
    0.25f,
    0.75f,
    1f,
    0.75f
  );
  private static readonly Cuboidf Gauge = new(0f, 0.5f, 0f, 0.2f, 1f, 0.2f);
  private static readonly Cuboidf Leaf = new(0.2f, 0.5f, 0.2f, 0.8f, 1f, 0.8f);
  private static readonly Cuboidf Ajar = new(0f, 0.5f, 0f, 0.1f, 1f, 1f);

  private static void Prepare(TestWorld world) {
    world.RegisterClass("test-stripsids", typeof(StripsIds));
    world.RegisterClass("test-ownbody", typeof(OwnBody));
    world.RegisterClass("test-rowonly", typeof(RowOnly));
    world.RegisterClass("test-noparts", typeof(NoParts));
    world.RegisterClass("test-bare", typeof(BareCourse));
  }

  private static void PrepareStrippingFillers(TestWorld world) {
    Prepare(world);
    world.RegisterClass(
      EntityRegistry.KeyFor("exlib", typeof(BlockStructureFiller)),
      typeof(StripsFillerIds)
    );
  }

  private static BlockLaws.Law Run(params ExBlockDef[] defs) =>
    ControlLaw.Run(BlockLaws.Stand(defs, Exlib, Prepare), "test");

  private static BlockLaws.Law RunStrippingFillers(params ExBlockDef[] defs) =>
    ControlLaw.Run(
      BlockLaws.Stand(defs, Exlib, PrepareStrippingFillers),
      "test"
    );

  private static JArray Table(
    params (string Id, string Kind, string[] Also)[] rows
  ) =>
    new(
      rows.Select(r => new JObject {
        ["id"] = r.Id,
        ["kind"] = r.Kind,
        ["alsoIds"] = new JArray(r.Also),
        ["stage"] = 0,
      })
    );

  private static ExBlockDef Machine(
    string code,
    CellBoxes? cell = null,
    JArray? table = null,
    CellBoxes? principal = null,
    string cls = "ExFilledMegastructure"
  ) {
    ExBlockDef def = ExBlockDef
      .Create("test", code)
      .Class(cls)
      .SideVariant()
      .FillerOffsets([
        new FillerCellSpec(
          1,
          0,
          0,
          CollisionBoxes: cell?.Collision,
          SelectionBoxes: cell?.Selection,
          Controls: cell?.Controls,
          Doors: cell?.Doors
        ),
      ]);
    if (table != null)
      def.Attribute("controls", table);
    if (principal != null) {
      var row = new JObject();
      principal.WriteTo(row);
      def.Attribute("principalCell", row);
    }
    return def;
  }

  private static CellBoxes DialCell() =>
    new([Slab], [Slab, Dial], [new ControlBox("dial", Dial)]);

  private static DoorLeaf Hatch(string control) =>
    new(control, [Leaf], [Ajar], [], false);

  private static string[] Sides(string code, string message) =>
    [
      .. new[] { "e", "n", "s", "w" }.Select(side =>
        $"test:{code}-{side} {message}"
      ),
    ];

  private static void AssertFindings(string[] expected, BlockLaws.Law law) {
    Assert.Equal(1, law.Blocks);
    Assert.Equal(4, law.Cases);
    Assert.Equal(expected, law.Findings.Order(StringComparer.Ordinal));
  }

  // Fails when a moving part's control is asked for a cell box, or its cell box is held to the reach test.
  [Fact]
  public void A_moving_parts_control_needs_no_cell_box_and_no_reach() {
    ExBlockDef def = Machine("moved");
    def.Attribute("layout", "movedlaw:moved");

    BlockLaws.Law law = Run(def);

    AssertFindings(Sides("moved", "lists controls with no box: dial"), law);
  }

  // The moved machine's layout: the caged control moves and has a cell box, the lever moves and has none, the dial
  // neither.
  static ControlLawTests() {
    LayoutTexts.Fallback = Moving(LayoutTexts.Fallback);
  }

  private static System.Func<AssetLocation, string?> Moving(
    System.Func<AssetLocation, string?>? repository
  ) =>
    at =>
      at.ToString() != "movedlaw:layouts/moved.json"
        ? repository?.Invoke(at)
        : """
          {
            "schema": 1,
            "controls": [
              { "id": "caged", "kind": "hud" },
              { "id": "lever", "kind": "handle" },
              { "id": "dial", "kind": "hud" }
            ],
            "moving": {
              "caged": { "element": "A", "source": "clip", "control": "caged" },
              "lever": { "element": "B", "source": "clip", "control": "lever" }
            },
            "cells": [
              { "at": [0, 0, 0] },
              { "at": [1, 0, 0],
                "collision": [
                  { "box": [0, 0, 0, 16, 4, 16] }, { "box": [0, 12, 0, 16, 16, 16] },
                  { "box": [0, 4, 0, 4, 12, 16] }, { "box": [12, 4, 0, 16, 12, 16] },
                  { "box": [4, 4, 0, 12, 12, 4] }, { "box": [4, 4, 12, 12, 12, 16] }
                ],
                "selection": [
                  { "box": [0, 0, 0, 16, 4, 16] }, { "box": [0, 12, 0, 16, 16, 16] },
                  { "box": [0, 4, 0, 4, 12, 16] }, { "box": [12, 4, 0, 16, 12, 16] },
                  { "box": [4, 4, 0, 12, 12, 4] }, { "box": [4, 4, 12, 12, 12, 16] },
                  { "box": [5, 5, 5, 11, 11, 11] }
                ],
                "controls": [{ "id": "caged", "box": { "box": [5, 5, 5, 11, 11, 11] } }]
              }
            ]
          }
          """;

  // Fails when the law stops reading a cell's control ids, or a door's control, against the controls table.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void A_cell_or_door_naming_a_control_the_table_lacks_is_named() {
    var doored = new CellBoxes([Slab], null, null, [Hatch("hatch")]);

    BlockLaws.Law cell = Run(Machine("unlisted", DialCell()));
    BlockLaws.Law door = Run(
      Machine("doorless", doored, Table(("other", "hud", [])))
    );

    AssertFindings(
      Sides("unlisted", "names controls its table does not list: dial"),
      cell
    );
    Assert.Contains(
      "test:doorless-n names controls its table does not list: hatch",
      door.Findings
    );
  }

  // Fails when the law stops comparing a door's control kind with door.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void A_door_on_a_control_of_another_kind_is_named() {
    var cell = new CellBoxes([Slab], null, null, [Hatch("hatch")]);

    BlockLaws.Law law = Run(
      Machine("hudhatch", cell, Table(("hatch", "hud", [])))
    );

    AssertFindings(
      Sides(
        "hudhatch",
        "has a door on a control whose kind is not door: hatch (hud)"
      ),
      law
    );
  }

  // Fails when the law stops checking that a door's Within names another door of the table.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void A_door_within_a_control_that_is_not_another_door_is_named() {
    var cell = new CellBoxes(
      [Slab],
      [Slab, Dial],
      [new ControlBox("dial", Dial)],
      [
        Hatch("hatch") with
        {
          Within = "dial",
        },
        Hatch("flap") with
        {
          Within = "flap",
        },
        Hatch("wicket") with
        {
          Within = "hatch",
        },
      ]
    );

    BlockLaws.Law law = Run(
      Machine(
        "nested",
        cell,
        Table(
          ("hatch", "door", []),
          ("flap", "door", []),
          ("wicket", "door", []),
          ("dial", "hud", [])
        )
      )
    );

    AssertFindings(
      Sides(
        "nested",
        "has a door within a control that is not another door: hatch within dial, flap within flap"
      ),
      law with {
        Findings = [.. law.Findings.Where(f => f.Contains("has a door"))],
      }
    );
  }

  // Fails when the law stops asking whether a table row has a control box or a door.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void A_table_row_with_no_box_is_named() {
    BlockLaws.Law law = Run(
      Machine(
        "boxless",
        DialCell(),
        Table(("dial", "hud", []), ("ghost", "hud", []))
      )
    );

    AssertFindings(Sides("boxless", "lists controls with no box: ghost"), law);
  }

  // Fails when the law stops comparing alsoIds with the table's ids.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void An_also_id_that_is_a_control_is_named() {
    var cell = new CellBoxes(
      [Slab],
      [Slab, Dial, Gauge],
      [new ControlBox("dial", Dial), new ControlBox("gauge", Gauge)]
    );

    BlockLaws.Law law = Run(
      Machine(
        "aliased",
        cell,
        Table(("dial", "hud", []), ("gauge", "hud", ["dial"]))
      )
    );

    AssertFindings(
      Sides(
        "aliased",
        "has alsoIds that are controls themselves: gauge (dial)"
      ),
      law
    );
  }

  // Fails when the law stops judging a control box against the other control boxes and the body.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void Control_boxes_over_each_other_or_the_body_are_named() {
    Cuboidf under = new(0.25f, 0.25f, 0.25f, 0.75f, 0.75f, 0.75f);
    var overlap = new CellBoxes(
      [Slab],
      [Slab, Dial, Gauge],
      [
        new ControlBox("dial", Dial),
        new ControlBox("gauge", new Cuboidf(0.5f, 0.5f, 0.5f, 0.9f, 1f, 0.9f)),
      ]
    );
    var sunk = new CellBoxes(
      [Slab],
      [Slab, under],
      [new ControlBox("dial", under)]
    );
    var table = Table(("dial", "hud", []), ("gauge", "hud", []));

    BlockLaws.Law pair = Run(Machine("pair", overlap, table));
    BlockLaws.Law body = Run(Machine("sunk", sunk, Table(("dial", "hud", []))));

    AssertFindings(
      Sides(
        "pair",
        "has a control box over another control or the body in cells: (1, 0, 0)"
      ),
      pair
    );
    AssertFindings(
      Sides(
        "sunk",
        "has a control box over another control or the body in cells: (1, 0, 0)"
      ),
      body
    );
  }

  // Fails when the law names two boxes of one control that overlap, a control drawn in several parts.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void Overlapping_boxes_of_one_control_are_left_alone() {
    Cuboidf near = new(
      Dial.X1 + 0.01f,
      Dial.Y1,
      Dial.Z1,
      Dial.X2,
      Dial.Y2,
      Dial.Z2
    );
    var cell = new CellBoxes(
      [Slab],
      [Slab, Dial, near],
      [new ControlBox("dial", Dial), new ControlBox("dial", near)]
    );

    BlockLaws.Law law = Run(Machine("parts", cell, Table(("dial", "hud", []))));

    Assert.Empty(law.Findings);
  }

  // Fails when the law judges a control box against the collision boxes of a cell that declares its
  // selection, so a control inside the drawing's collision is named.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void A_control_box_inside_the_drawings_collision_is_left_alone() {
    Cuboidf column = new(0.2f, 0f, 0.2f, 0.8f, 1f, 0.8f);
    var cell = new CellBoxes(
      [Slab, column],
      [Slab, Dial],
      [new ControlBox("dial", Dial)]
    );

    BlockLaws.Law law = Run(
      Machine("housed", cell, Table(("dial", "hud", [])))
    );

    Assert.Equal(1, law.Blocks);
    Assert.Equal(4, law.Cases);
    Assert.Empty(law.Findings);
  }

  // Fails when the law stops comparing the block's boxes with the default beside a principalCell.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void Top_level_boxes_beside_a_principal_cell_are_named() {
    ExBlockDef def = Machine(
        "twice",
        null,
        Table(("dial", "hud", [])),
        DialCell()
      )
      .CollisionBox(0f, 0f, 0f, 1f, 0.5f, 1f);

    BlockLaws.Law law = Run(def);

    AssertFindings(
      Sides(
        "twice",
        "declares collisionboxes or selectionboxes beside principalCell"
      ),
      law
    );
  }

  // Fails when the law drops the selectionboxes arm of the check beside a principalCell.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void Top_level_selection_boxes_beside_a_principal_cell_are_named() {
    ExBlockDef def = Machine(
        "selected",
        null,
        Table(("dial", "hud", [])),
        DialCell()
      )
      .SelectionBox(0f, 0f, 0f, 1f, 0.5f, 1f);

    BlockLaws.Law law = Run(def);

    AssertFindings(
      Sides(
        "selected",
        "declares collisionboxes or selectionboxes beside principalCell"
      ),
      law
    );
  }

  // Fails when the law skips the cells of the fillers a host raises, or never maps their offsets to
  // the placed positions.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void A_filler_cell_selecting_a_control_without_its_id_is_named() {
    ExBlockDef def = Machine("hollow", DialCell(), Table(("dial", "hud", [])));

    BlockLaws.Law law = RunStrippingFillers(def);

    AssertFindings(
      Sides(
        "hollow",
        "placed selects controls without their id: dial in (1, 0, 0)"
      ),
      law
    );
  }

  // Fails when the law stops reading the placed cell's selection for the control's id.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void A_placed_cell_selecting_a_control_without_its_id_is_named() {
    ExBlockDef def = Machine(
      "idless",
      null,
      Table(("dial", "hud", [])),
      DialCell(),
      "test-stripsids"
    );

    BlockLaws.Law law = Run(def);

    AssertFindings(
      Sides(
        "idless",
        "placed selects controls without their id: dial in principal"
      ),
      law
    );
  }

  // Fails when the overlap check judges body boxes against each other, or a door leaf against a control box.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void Overlapping_body_boxes_and_a_shut_leaf_over_a_control_are_left_alone() {
    var cell = new CellBoxes(
      [Slab, HalfSlab],
      [Slab, HalfSlab, Dial],
      [new ControlBox("dial", Dial)],
      [Hatch("hatch")]
    );

    BlockLaws.Law law = Run(
      Machine("tidy", cell, Table(("dial", "hud", []), ("hatch", "door", [])))
    );

    Assert.Equal(1, law.Blocks);
    Assert.Equal(4, law.Cases);
    Assert.Empty(law.Findings);
  }

  /// <summary>A one-cell block with a rail and a post over one another, held in an entity that has neither yet.</summary>
  private static ExBlockDef Rail(
    string code,
    string kind = "part",
    string cls = "test-ownbody",
    bool entity = true,
    Cuboidf[]? body = null,
    bool selects = false
  ) {
    var row = new JObject();
    new CellBoxes(
      body ?? [],
      selects ? [Slab, Post, RailA, RailB] : null,
      Crossed()
    ).WriteTo(row);
    ExBlockDef def = ExBlockDef
      .Create("test", code)
      .Class(cls)
      .Attribute(
        "controls",
        Table(("post", kind, []), ("raila", "part", []), ("railb", "part", []))
      )
      .Attribute("principalCell", row)
      .CollisionBox(0f, 0f, 0f, 1f, 0.5f, 1f)
      .SelectionBox(0f, 0f, 0f, 1f, 0.5f, 1f);
    return entity ? def.EntityClass("test-noparts") : def;
  }

  private static ControlBox[] Crossed() =>
    [new("post", Post), new("raila", RailA), new("railb", RailB)];

  private static readonly Cuboidf RailA = new(0f, 0.5f, 0.3f, 1f, 1.5f, 0.5f);
  private static readonly Cuboidf RailB = new(0.3f, 0.5f, 0f, 0.5f, 1.5f, 1f);
  private static readonly Cuboidf Post = new(
    0.32f,
    0.5f,
    0.32f,
    0.48f,
    1.4f,
    0.48f
  );

  // Fails when a part the entity hides on placement is judged for overlap, for its id or for reach with every part
  // standing, or when the boxes the placed block answers beside a row with no body are named.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void Parts_a_player_sets_by_hand_on_a_one_cell_block_are_left_alone() {
    BlockLaws.Law law = Run(Rail("rail"));

    Assert.Equal(1, law.Cases);
    Assert.Empty(law.Findings);
  }

  // Fails when the exemption is given to a control that is no part, to parts nothing hides, to a block that does not
  // answer its own boxes, to a row with a collision or selection body of its own, or to a megablock.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void What_is_no_part_set_by_hand_is_still_named() {
    const string Over = "has a control box over another control";
    const string Beside = "declares collisionboxes or selectionboxes beside";

    BlockLaws.Law knob = Run(Rail("knob", kind: "hud"));
    Assert.Contains(knob.Findings, f => f.Contains(Over));
    Assert.Contains(knob.Findings, f => f.EndsWith("id: post in principal"));
    BlockLaws.Law standing = Run(Rail("standing", entity: false));
    Assert.Contains(standing.Findings, f => f.Contains(Over));
    Assert.Contains(standing.Findings, f => f.Contains("post in principal"));
    Assert.Contains(
      Run(Rail("dead", cls: "test-rowonly")).Findings,
      f => f.Contains(Beside)
    );
    Assert.Contains(
      Run(Rail("bodied", body: [Slab])).Findings,
      f => f.Contains(Beside)
    );
    Assert.Contains(
      Run(Rail("selecting", selects: true)).Findings,
      f => f.Contains(Beside)
    );
    Assert.Contains(
      Run(
        Machine(
            "mega",
            null,
            Table(
              ("post", "part", []),
              ("raila", "part", []),
              ("railb", "part", [])
            ),
            new CellBoxes([], null, Crossed())
          )
          .EntityClass("test-noparts")
      ).Findings,
      f => f.Contains(Over)
    );
  }

  /// <summary>A course in one of three finishes: bare inside the coat's box, the wrap a leaf over both.</summary>
  private static ExBlockDef Course(string code, bool entity) {
    ExBlockDef def = Machine(
      code,
      new CellBoxes(
        [Slab],
        [Slab, Core, Coat],
        [new("bare", Core), new("hooped", Coat)],
        [new DoorLeaf("banded", [Wrap], [], [], false)]
      ),
      Table(
        ("bare", "part", []),
        ("hooped", "part", []),
        ("banded", "part", [])
      )
    );
    return entity ? def.EntityClass("test-bare") : def;
  }

  private static readonly Cuboidf Core = new(
    0.4f,
    0.5f,
    0.4f,
    0.6f,
    0.7f,
    0.6f
  );
  private static readonly Cuboidf Coat = new(
    0.2f,
    0.5f,
    0.2f,
    0.8f,
    0.8f,
    0.8f
  );
  private static readonly Cuboidf Wrap = new(
    0.3f,
    0.5f,
    0.3f,
    0.7f,
    0.85f,
    0.7f
  );

  // Fails when a megablock's finishes, of which the entity shows one, are judged for overlap, for the id of one not
  // standing, for reach with all standing or for the leaves they carry, or when parts nothing hides are let off.
  [Fact]
  [PlantedDefect(typeof(ControlLaw), nameof(ControlLaw.Run))]
  public void The_finishes_of_one_place_on_a_megablock_are_left_alone() {
    BlockLaws.Law finished = Run(Course("course", entity: true));

    Assert.Equal(4, finished.Cases);
    Assert.Empty(finished.Findings);

    BlockLaws.Law standing = Run(Course("standing", entity: false));
    Assert.Contains(
      standing.Findings,
      f => f.EndsWith("whose kind is not door: banded (part)")
    );
    Assert.Contains(
      standing.Findings,
      f => f.Contains("has a control box over another control")
    );
    Assert.Contains(
      standing.Findings,
      f => f.Contains("control bare in (1, 0, 0)") && f.Contains("any state")
    );
  }

  private sealed class BareCourse : BlockEntity, IControlStates {
    public ControlState? StateOf(string controlId) =>
      controlId == "bare" ? ControlState.Shown : ControlState.Hidden;
  }

  private sealed class NoParts : BlockEntity, IControlStates {
    public ControlState? StateOf(string controlId) => ControlState.Hidden;
  }

  private sealed class OwnBody : Block { }

  private sealed class RowOnly : Block {
    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => ControlBoxes.Selection(this, blockAccessor, pos) ?? [];

    public override Cuboidf[] GetCollisionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => ControlBoxes.Collision(this, blockAccessor, pos) ?? [];
  }

  private sealed class StripsFillerIds : BlockStructureFiller {
    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) =>
      [
        .. base.GetSelectionBoxes(blockAccessor, pos)
          .Select(b => new Cuboidf(b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2)),
      ];
  }

  private sealed class StripsIds : BlockFilledMegastructure {
    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) =>
      [
        .. base.GetSelectionBoxes(blockAccessor, pos)
          .Select(b => new Cuboidf(b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2)),
      ];
  }
}
