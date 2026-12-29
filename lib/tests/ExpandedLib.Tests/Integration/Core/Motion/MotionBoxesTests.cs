using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The boxes of a layout's moving parts, one part of each pose source, and the load check of their
/// names against the block and its shape.</summary>
[Collection("WorldState")]
public class MotionBoxesTests {
  private static readonly ConcurrentDictionary<string, string> Files = new();
  private static readonly BlockPos At = new(10, 5, 10);
  private static int _next;

  static MotionBoxesTests() {
    System.Func<AssetLocation, string?>? repository = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      Files.TryGetValue(at.ToString(), out string? text)
        ? text
        : repository?.Invoke(at);
  }

  // Three cells along north x; every moving box is in voxels of the principal cell.
  private const string Layout = """
    {
      "schema": 1,
      "controls": [
        { "id": "turret", "kind": "handle" },
        { "id": "needle", "kind": "hud" },
        { "id": "ram", "kind": "handle" },
        { "id": "shaft", "kind": "hud" },
        { "id": "work", "kind": "slot" }
      ],
      "moving": {
        "turret": { "element": "Turret", "source": "clip", "control": "turret", "sweeps": true,
          "boxes": { "selection": [[0, 2, 4, 4, 6, 12]], "collision": [[0, 2, 4, 4, 5, 12]] } },
        "needle": { "element": "Needle", "source": "value", "value": "pressure", "control": "needle",
          "from": [0, 0], "to": [8, 90], "axis": "y",
          "boxes": { "selection": [[8, 8, 7, 12, 9, 9]] } },
        "ram": { "element": "Ram", "source": "value", "value": "stroke", "control": "ram", "sweeps": true,
          "from": [0, 0], "to": [1, 4], "move": "slide", "axis": "y",
          "boxes": { "selection": [[2, 2, 2, 4, 4, 4]] } },
        "shaft": { "element": "Shaft", "source": "spin", "value": "drive", "control": "shaft",
          "axis": "y", "ratio": 2, "boxes": { "selection": [[8, 3, 7, 14, 5, 9]] } },
        "work": { "parent": "Turret", "source": "attachment", "value": "piece", "control": "work",
          "boxes": { "selection": [[12, 2, 4, 14, 4, 6]] } }
      },
      "cells": [
        { "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 1, 16] }] },
        { "at": [1, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 1, 16] }] },
        { "at": [2, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 1, 16] }] }
      ]
    }
    """;

  // "feed" carries the turret one block along x; "swing" goes there and back.
  private const string ShapeJson = """
    {
      "elements": [
        { "name": "Bed", "from": [0, 0, 0], "to": [16, 1, 16] },
        { "name": "Turret", "from": [0, 2, 4], "to": [4, 6, 12] },
        { "name": "Needle", "from": [8, 8, 7], "to": [12, 9, 9], "rotationOrigin": [8, 8, 8] },
        { "name": "Ram", "from": [2, 2, 2], "to": [4, 4, 4] },
        { "name": "Shaft", "from": [8, 3, 7], "to": [14, 5, 9], "rotationOrigin": [8, 4, 8] },
        { "name": "Left", "from": [0, 0, 0], "to": [1, 1, 1],
          "children": [{ "name": "Pin", "from": [0, 0, 0], "to": [1, 1, 1] }] },
        { "name": "Right", "from": [0, 0, 0], "to": [1, 1, 1],
          "children": [{ "name": "Pin", "from": [0, 0, 0], "to": [1, 1, 1] }] }
      ],
      "animations": [
        { "code": "feed", "name": "feed", "quantityframes": 11, "onAnimationEnd": "Hold", "keyframes": [
          { "frame": 0, "elements": { "Turret": { "offsetX": 0 }, "Left": { "offsetX": 0 } } },
          { "frame": 10, "elements": { "Turret": { "offsetX": 16 }, "Left": { "offsetX": 16 } } } ] },
        { "code": "swing", "name": "swing", "quantityframes": 11, "onAnimationEnd": "Hold", "keyframes": [
          { "frame": 0, "elements": { "Turret": { "offsetX": 0 } } },
          { "frame": 5, "elements": { "Turret": { "offsetX": 16 } } },
          { "frame": 10, "elements": { "Turret": { "offsetX": 0 } } } ] }
      ]
    }
    """;

  private static readonly string[] Values =
  [
    "pressure",
    "stroke",
    "drive",
    "piece",
  ];

  private static readonly string[] Ids =
  [
    "turret",
    "needle",
    "ram",
    "shaft",
    "work",
  ];

  private static float[] V(params float[] voxels) => voxels;

  // Each control's box at rest, half way and at the end, in Ids order.
  private static readonly float[][][] Posed =
  [
    [
      V(0, 2, 4, 4, 6, 12),
      V(8, 8, 7, 12, 9, 9),
      V(2, 2, 2, 4, 4, 4),
      V(8, 3, 7, 14, 5, 9),
      V(12, 2, 4, 14, 4, 6),
    ],
    [
      V(8, 2, 4, 12, 6, 12),
      V(7.293f, 8, 4.464f, 11.536f, 9, 8.707f),
      V(2, 4, 2, 4, 6, 4),
      V(7.293f, 3, 3.05f, 12.95f, 5, 8.707f),
      V(20, 2, 4, 22, 4, 6),
    ],
    [
      V(16, 2, 4, 20, 6, 12),
      V(7, 8, 4, 9, 9, 8),
      V(2, 6, 2, 4, 8, 4),
      V(7, 3, 2, 9, 5, 8),
      V(28, 2, 4, 30, 4, 6),
    ],
  ];

  private sealed class HostBlock : Block, IFillerHost, IMotionValues {
    public IReadOnlyCollection<string> Supplied = Values;

    public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);

    public IReadOnlyCollection<string> MotionValues => Supplied;
  }

  private sealed class PoseEntity : BlockEntity, IMotionSource, IControlStates {
    public (string Clip, float Frame)? Pose;
    public (string Clip, float Frame)? Before;
    public readonly Dictionary<string, float> Numbers = [];
    public readonly Dictionary<string, float> NumbersBefore = [];
    public readonly Dictionary<string, ControlState> States = [];

    public MotionState? Motion => Posed(Pose);

    public MotionState? PreviousMotion => Posed(Before ?? Pose);

    public float? MotionValue(string name) =>
      Numbers.TryGetValue(name, out float value) ? value : null;

    public float? PreviousMotionValue(string name) =>
      NumbersBefore.TryGetValue(name, out float value)
        ? value
        : MotionValue(name);

    public ControlState? StateOf(string controlId) =>
      States.TryGetValue(controlId, out ControlState state) ? state : null;

    private static MotionState? Posed((string Clip, float Frame)? pose) =>
      pose is { } at ? MotionState.At(at.Clip, at.Frame) : null;

    // 0 rest, 1 half way, 2 the end; the ram's number passes its far end, which holds it there.
    public void Stand(int step) {
      Pose = ("feed", step * 5);
      Numbers["pressure"] = step * 4;
      Numbers["stroke"] = step;
      Numbers["drive"] = step * 22.5f;
      if (step == 1)
        Numbers["stroke"] = 0.5f;
    }
  }

  private sealed class PlainEntity : BlockEntity;

  private sealed class SourceBehavior(BlockEntity entity)
    : BlockEntityBehavior(entity),
      IMotionSource {
    public MotionState? Motion => MotionState.At("feed", 10);

    public float? MotionValue(string name) => name == "stroke" ? 1f : null;
  }

  private sealed class Scene : IDisposable {
    public readonly TestWorld World = new();
    public readonly HostBlock Block = new();
    public readonly BlockEntity Entity;
    private readonly int _angle;

    public Scene(
      int angle = 0,
      int? rotateY = null,
      float offsetX = 0f,
      string layout = Layout,
      string? shape = ShapeJson,
      BlockEntity? entity = null,
      IReadOnlyCollection<string>? supplied = null,
      string? stages = null,
      bool fails = false
    ) {
      _angle = angle;
      string name = "s" + System.Threading.Interlocked.Increment(ref _next);
      Files[$"motiontest:layouts/{name}.json"] = layout;
      TestBlocks.Configure(
        Block,
        "motiontest:machine",
        50,
        ("side", ExOrientation.SideFromAngle(angle))
      );
      Block.Attributes = new JsonObject(
        new JObject { ["layout"] = "motiontest:" + name }
      );
      Block.Shape = new CompositeShape {
        Base = new AssetLocation("motiontest:block/" + name),
        rotateY = rotateY ?? angle,
        offsetX = offsetX,
      };
      if (supplied != null)
        Block.Supplied = supplied;
      if (stages != null)
        Block.BlockEntityBehaviors =
        [
          new BlockEntityBehaviorType
          {
            Name = nameof(ExRightClickConstructable),
            properties = new JsonObject(
              new JObject { ["stages"] = JArray.Parse(stages) }
            ),
          },
        ];
      var file = new AssetLocation($"motiontest:shapes/block/{name}.json");
      World
        .Api.Assets.TryGet(file, Arg.Any<bool>())
        .Returns(
          shape == null
            ? null
            : new Asset(Encoding.UTF8.GetBytes(shape), file, null)
        );
      Entity = entity ?? new PoseEntity();
      World.Place(At, Block, Entity);
      foreach (int x in new[] { 1, 2 })
        World.PlaceFiller(Cell(x), null, At);
      World.World.Side.Returns(EnumAppSide.Server);
      if (fails) {
        var log = new RecordingLogger();
        log.Expect(EnumLogType.Error, $"motiontest:layouts/{name}.json");
        World.Api.Logger.Returns(log);
      }
      BlockLayouts.Check(World.Api);
    }

    public PoseEntity Pose => (PoseEntity)Entity;

    public BlockPos Cell(int northX) {
      Vec3i r = ExOrientation.RotateOffset(northX, 0, 0, _angle);
      return At.AddCopy(r.X, r.Y, r.Z);
    }

    public Cuboidf[] Selection(int northX) =>
      northX == 0
        ? ControlBoxes.Selection(Block, World.Accessor, At)!
        : World
          .Accessor.GetBlock(Cell(northX))
          .GetSelectionBoxes(World.Accessor, Cell(northX));

    public Cuboidf[] Collision(int northX) =>
      northX == 0
        ? ControlBoxes.Collision(Block, World.Accessor, At)!
        : World
          .Accessor.GetBlock(Cell(northX))
          .GetCollisionBoxes(World.Accessor, Cell(northX));

    public Cuboidf[] Of(string id) => ControlBoxes.BoxesOf(Block, Entity, id);

    public Cuboidf[] Swept(string id) =>
      ControlBoxes.SweptBoxesOf(Block, Entity, id);

    public void Dispose() => World.Dispose();
  }

  private static Cuboidf Turned(float[] voxels, int angle) =>
    ExOrientation.RotateBoxes(
      [
        new Cuboidf(
          voxels[0] / 16f,
          voxels[1] / 16f,
          voxels[2] / 16f,
          voxels[3] / 16f,
          voxels[4] / 16f,
          voxels[5] / 16f
        ),
      ],
      angle
    )[0];

  private static bool Same(Cuboidf a, Cuboidf b) =>
    MathF.Abs(a.X1 - b.X1) < 2e-4f
    && MathF.Abs(a.Y1 - b.Y1) < 2e-4f
    && MathF.Abs(a.Z1 - b.Z1) < 2e-4f
    && MathF.Abs(a.X2 - b.X2) < 2e-4f
    && MathF.Abs(a.Y2 - b.Y2) < 2e-4f
    && MathF.Abs(a.Z2 - b.Z2) < 2e-4f;

  private static void AssertBox(Cuboidf expected, Cuboidf[] boxes) =>
    Assert.True(
      boxes.Length == 1 && Same(expected, boxes[0]),
      $"expected {Text(expected)}, got {string.Join(" ", boxes.Select(Text))}"
    );

  private static string Text(Cuboidf b) =>
    $"[{b.X1 * 16} {b.Y1 * 16} {b.Z1 * 16} {b.X2 * 16} {b.Y2 * 16} {b.Z2 * 16}]";

  private static bool Holds(Cuboidf[] boxes, float[] voxels, int angle) =>
    boxes.Any(b => Same(b, Turned(voxels, angle)));

  private static bool Carries(Cuboidf[] boxes, string id) =>
    boxes.OfType<CuboidfWithId>().Any(b => b.Id == id);

  // Fails when a source is not read, its axis, ends or ratio are dropped, or the angle is not applied.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void Every_source_carries_its_box_at_rest_half_way_and_at_the_end(
    int angle
  ) {
    using var scene = new Scene(angle);

    for (int step = 0; step < 3; step++) {
      scene.Pose.Stand(step);
      for (int i = 0; i < Ids.Length; i++)
        AssertBox(Turned(Posed[step][i], angle), scene.Of(Ids[i]));
    }
  }

  // Fails when a moving box is left out of a cell's selection or collision, or clipped in the north frame.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void Cells_select_and_collide_where_the_part_stands(int angle) {
    using var scene = new Scene(angle);

    foreach (
      (int step, int cell, float from, float to) in new[]
      {
        (0, 0, 0f, 4f),
        (1, 0, 8f, 12f),
        (2, 1, 0f, 4f),
      }
    ) {
      scene.Pose.Stand(step);
      float[] selected = V(from, 2, 4, to, 6, 12);
      float[] solid = V(from, 2, 4, to, 5, 12);

      Assert.True(Holds(scene.Selection(cell), selected, angle));
      Assert.True(Holds(scene.Collision(cell), solid, angle));
      Assert.True(Carries(scene.Selection(cell), "turret"));
      Assert.False(Carries(scene.Selection(1 - cell), "turret"));
      Assert.False(Holds(scene.Collision(1 - cell), solid, angle));
    }
  }

  // Fails when the pose is not turned by the shape's rotateY against the structure angle.
  [Fact]
  public void A_shape_turned_from_the_structure_moves_its_part_as_drawn() {
    using var scene = new Scene(rotateY: 90);
    scene.Pose.Stand(2);

    AssertBox(Turned(V(0, 2, -12, 4, 6, -4), 0), scene.Of("turret"));
  }

  // Fails when the shape's offset is not added to the pivot a part turns about.
  [Fact]
  public void A_shifted_shape_turns_its_part_about_the_shifted_pivot() {
    using var scene = new Scene(offsetX: 0.5f);
    scene.Pose.Stand(2);

    AssertBox(Turned(V(15, 8, 12, 17, 9, 16), 0), scene.Of("needle"));
  }

  // Fails when the sweep takes the present pose twice, or sweeps a part that does not.
  [Fact]
  public void A_sweeping_part_covers_the_way_from_the_previous_pose() {
    using var scene = new Scene();
    scene.Pose.Stand(2);
    scene.Pose.Before = ("feed", 0);
    scene.Pose.NumbersBefore["stroke"] = 0;
    scene.Pose.NumbersBefore["pressure"] = 0;

    AssertBox(Turned(V(0, 2, 4, 20, 6, 12), 0), scene.Swept("turret"));
    AssertBox(Turned(V(2, 2, 2, 4, 8, 4), 0), scene.Swept("ram"));
    AssertBox(Turned(Posed[2][1], 0), scene.Swept("needle"));
    AssertBox(Turned(Posed[2][0], 0), scene.Of("turret"));
  }

  // Fails when the frames between the two poses of one clip are not swept.
  [Fact]
  public void A_sweep_holds_the_frames_passed_between_two_poses() {
    using var scene = new Scene();
    scene.Pose.Pose = ("swing", 10);
    scene.Pose.Before = ("swing", 0);

    AssertBox(Turned(V(0, 2, 4, 20, 6, 12), 0), scene.Swept("turret"));
    AssertBox(Turned(Posed[0][0], 0), scene.Of("turret"));
  }

  // Fails when a hidden control's part keeps its boxes.
  [Fact]
  public void A_part_of_a_hidden_control_is_left_out() {
    using var scene = new Scene();
    scene.Pose.States["turret"] = ControlState.Hidden;

    Assert.False(Carries(scene.Selection(0), "turret"));
    Assert.False(Holds(scene.Collision(0), V(0, 2, 4, 4, 5, 12), 0));
    Assert.True(Carries(scene.Selection(0), "work"));
    Assert.Empty(scene.Of("turret"));
    Assert.Empty(scene.Swept("turret"));
  }

  // Fails when the part of a control that is not built yet stands.
  [Fact]
  public void A_part_stands_once_its_control_is_built() {
    string staged = Layout
      .Replace(
        "\"id\": \"turret\", \"kind\": \"handle\"",
        "\"id\": \"turret\", \"kind\": \"handle\", \"stage\": \"late\""
      )
      .Replace(
        "\"moving\": {",
        """
        "stages": [
          { "name": "frame", "elements": ["Bed"] },
          { "name": "late", "elements": ["Turret"] }
        ],
        "moving": {
        """
      );
    using var scene = new Scene(
      layout: staged,
      stages: """[{ "name": "frame" }, { "name": "late" }]"""
    );
    var built = new ExRightClickConstruction {
      Stages = [new ExConstructionStage(), new ExConstructionStage()],
      CurrentCompletedStage = 0,
    };
    var construction = new ExRightClickConstructable(scene.Entity);
    ReflectionHelpers.SetField(construction, "rcc", built);
    scene.Entity.Behaviors.Add(construction);

    Assert.False(Carries(scene.Selection(0), "turret"));
    built.CurrentCompletedStage = 1;
    Assert.True(Carries(scene.Selection(0), "turret"));
  }

  // Fails when only the entity itself is asked for the pose and the numbers.
  [Fact]
  public void A_behaviour_of_the_entity_gives_the_pose_and_the_numbers() {
    var entity = new PlainEntity();
    using var scene = new Scene(entity: entity);
    entity.Behaviors.Add(new SourceBehavior(entity));

    AssertBox(Turned(Posed[2][0], 0), scene.Of("turret"));
    AssertBox(Turned(Posed[2][2], 0), scene.Of("ram"));
    AssertBox(Turned(Posed[0][3], 0), scene.Of("shaft"));
  }

  // Fails when the block's values and the parts' are not compared both ways, or a part's element is not looked
  // up in the shape.
  [Theory]
  [InlineData("", "", "pressure stroke drive", "moving.work.value")]
  [InlineData("", "", "pressure stroke drive piece level", "moving")]
  [InlineData(
    "\"element\": \"Turret\"",
    "\"element\": \"Turet\"",
    null,
    "moving.turret.element"
  )]
  [InlineData(
    "\"parent\": \"Turret\"",
    "\"parent\": \"Turet\"",
    null,
    "moving.work.parent"
  )]
  public void A_name_the_block_or_shape_lacks_fails_the_layout(
    string from,
    string to,
    string? supplied,
    string field
  ) {
    using var scene = new Scene(
      layout: from.Length == 0 ? Layout : Layout.Replace(from, to),
      supplied: supplied?.Split(' '),
      fails: true
    );

    Assert.Equal(field, BlockLayouts.FailureOf(scene.Block)?.Field);
  }

  // Fails when a moving layout whose shape cannot be read loads.
  [Fact]
  public void A_moving_layout_with_no_shape_fails() {
    using var scene = new Scene(shape: null, fails: true);

    Assert.Equal("moving", BlockLayouts.FailureOf(scene.Block)?.Field);
  }

  // Fails when a path is looked up as a bare name, which the later of two same-named elements answers.
  [Fact]
  public void A_path_picks_one_of_two_elements_of_a_name() {
    ShapeMotion motion = ShapeMotion.From(
      JObject.Parse(ShapeJson).ToObject<Shape>()!
    );
    MotionState end = MotionState.At("feed", 10);

    Assert.Equal(16f, motion.Pose(end, "Left/Pin").M41, 3);
    Assert.Equal(Matrix4x4.Identity, motion.Pose(end, "Right/Pin"));
    Assert.Equal(Matrix4x4.Identity, motion.Pose(end, "Pin"));
  }
}
