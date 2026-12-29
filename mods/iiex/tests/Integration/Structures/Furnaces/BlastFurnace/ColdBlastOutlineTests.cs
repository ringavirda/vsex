using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cold blast hearth's and top's selection outline as a player meets it: a body hit outlines the one
/// box of its cell, and a look at a tap or the charging door selects that control and outlines its box alone.</summary>
[Collection(IiexWorldCollection.Name)]
public class ColdBlastOutlineTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private BlockPos? _cell;

  // Taken from the shared chunk only by the tests that place a block in it.
  private BlockPos _pos => _cell ??= shared.Cell(8).AddCopy(4, 0, 4);

  private void Built(string code) {
    var block = (BlockFilledMegastructure)
      _world.World.GetBlock(new AssetLocation(code));
    block.OnLoaded(_world.Api);
    _world.Place(_pos, block);
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        _pos,
        block.StructureAngle
      )
    )
      _world.PlaceFiller(cell.Pos, principal: _pos);
  }

  private BlockSelection? Look(Vec3d at, Vec3d from) =>
    new AABBIntersectionTest(
      new BellyHelveAimTests.Sight(_world)
    ).GetSelectedBlock(from, at);

  // Fails when a generated cell of the hearth gains a box with no id: the cell then selects two boxes where it
  // has one.
  [Fact]
  public void A_body_hit_on_the_hearth_outlines_one_box() {
    Built("iiex:furnace-coldblasthearth-n");

    Cuboidf[]? outline = ControlOutline.Boxes(
      _world.Accessor,
      _pos.AddCopy(0, 0, 2),
      null,
      0
    );

    Assert.NotNull(outline);
    Assert.Single(outline);
    BlockPos cell = _pos.AddCopy(0, 0, 2);
    Assert.Single(
      _world.Accessor.GetBlock(cell).GetSelectionBoxes(_world.Accessor, cell)
    );
  }

  // Fails when the iron tap cell loses its control box: the look then lands on the cell's body, or the outline takes
  // in more or less than the tap's one box (mutant: the tap's id dropped in coldblasthearth.json).
  [Fact]
  public void A_look_at_the_iron_tap_mouth_selects_the_tap_and_outlines_its_box() {
    Built("iiex:furnace-coldblasthearth-n");
    Vec3d at = new(_pos.X + 2.5, _pos.Y + 1.5, _pos.Z + 0.5);

    BlockSelection? sel = Look(at, at.Clone().Add(4, 0, 0));

    Assert.NotNull(sel);
    Assert.Equal("irontap", sel.SelectionBoxId);
    Cuboidf[]? outline = ControlOutline.Boxes(
      _world.Accessor,
      sel.Position,
      sel.SelectionBoxId,
      sel.SelectionBoxIndex
    );
    Assert.NotNull(outline);
    Cuboidf[] boxes = _world
      .Accessor.GetBlock(sel.Position)
      .GetSelectionBoxes(_world.Accessor, sel.Position);
    Cuboidf tap = Assert.Single(
      boxes.OfType<CuboidfWithId>(),
      b => b.Id == "irontap"
    );
    Cuboidf joined = Assert.Single(outline);
    Assert.Equal(
      [tap.X1, tap.Y1, tap.Z1, tap.X2, tap.Y2, tap.Z2],
      [joined.X1, joined.Y1, joined.Z1, joined.X2, joined.Y2, joined.Z2]
    );
  }

  // Fails when the top's door cell loses its door leaf: the look then lands on the cell's body box. The door control
  // outlines the shut leaf boxes of its cells, those that meet face to face across cells as one.
  [Fact]
  public void A_look_at_the_top_door_selects_the_door_and_outlines_every_leaf_of_it() {
    Built("iiex:furnace-coldblasttop-n");
    Vec3d at = new(_pos.X + 0.2, _pos.Y + 0.8, _pos.Z + 0.5);

    BlockSelection? sel = Look(
      at,
      new Vec3d(_pos.X - 1, _pos.Y + 0.8, _pos.Z + 0.5)
    );

    Assert.NotNull(sel);
    Assert.Equal("tunneldoor", sel.SelectionBoxId);
    Cuboidf[]? outline = ControlOutline.Boxes(
      _world.Accessor,
      sel.Position,
      sel.SelectionBoxId,
      sel.SelectionBoxIndex
    );
    Assert.NotNull(outline);
    ExBlockDef top = BlockColdBlastTop.Definitions("iiex").Single();
    int leaves = LayoutCells
      .Of(top)
      .Values.Append(LayoutCells.Principal(top)!)
      .SelectMany(c => c.Doors ?? [])
      .Where(d => d.Control == TunnelDoorVerbs.DoorControl)
      .Sum(d => d.Shut.Length);
    Assert.InRange(outline.Length, 1, leaves);
  }

  // Fails when the door cell selects more than its one body box and the door's leaf, or a point of the leaf's face
  // hits another box (mutant: the per-collision body boxes restored beside the door leaf).
  [Theory]
  [InlineData("iiex:furnace-cupolatop-n")]
  [InlineData("iiex:furnace-coldblasttop-n")]
  public void The_door_cell_selects_one_body_box_and_the_door(string code) {
    Built(code);
    Cuboidf[] boxes = _world
      .Accessor.GetBlock(_pos)
      .GetSelectionBoxes(_world.Accessor, _pos);
    Assert.Equal(2, boxes.Length);
    Assert.Single(boxes, b => b is not CuboidfWithId);
    Cuboidf box = Assert.Single(boxes, b => b is CuboidfWithId);
    Assert.Equal(TunnelDoorVerbs.DoorControl, ((CuboidfWithId)box).Id);

    int dx = box.X2 > 1f ? 1 : -1;
    foreach (double up in new[] { 0.1, 0.5, 0.9 })
      foreach (double along in new[] { 0.1, 0.5, 0.9 }) {
        Vec3d at = new(
          _pos.X + (dx > 0 ? box.X2 : box.X1) - dx * 0.001,
          _pos.Y + box.Y1 + (Math.Min(box.Y2, 1f) - box.Y1) * up,
          _pos.Z + box.Z1 + (box.Z2 - box.Z1) * along
        );

        BlockSelection? sel = Look(at, at.Clone().Add(dx * 3, 0, 0));

        Assert.NotNull(sel);
        Assert.Equal(_pos, sel.Position);
        Assert.Equal(TunnelDoorVerbs.DoorControl, sel.SelectionBoxId);
        Assert.Equal(Array.IndexOf(boxes, box), sel.SelectionBoxIndex);
      }
  }

  // Fails when a look into the doorway of a top whose shutter is up lands on the plain body, so no outline shows and
  // the click goes to the brick (mutant: the open leaf of the principal in cupolatop.json emptied).
  [Theory]
  [InlineData("iiex:furnace-cupolatop-n", 1)]
  [InlineData("iiex:furnace-coldblasttop-n", -1)]
  public void A_look_into_the_doorway_with_the_shutter_up_selects_the_door(
    string code,
    int dx
  ) {
    Built(code);
    var door = new BlockEntityTunnelDoor {
      Pos = _pos.Copy(),
      Block = _world.Accessor.GetBlock(_pos),
    };
    _world.Place(_pos, door.Block, door);
    ReflectionHelpers.SetField(door, "<IsOpen>k__BackingField", true);
    Assert.Equal(ControlState.Open, door.StateOf(TunnelDoorVerbs.DoorControl));
    Vec3d at = new(_pos.X + 0.5, _pos.Y + 0.75, _pos.Z + 0.5);

    try {
      BlockSelection? sel = Look(at, at.Clone().Add(dx * 3, 0, 0));

      Assert.NotNull(sel);
      Assert.Equal(_pos, sel.Position);
      Assert.Equal(TunnelDoorVerbs.DoorControl, sel.SelectionBoxId);
      Cuboidf[]? outline = ControlOutline.Boxes(
        _world.Accessor,
        sel.Position,
        sel.SelectionBoxId,
        sel.SelectionBoxIndex
      );
      Assert.NotNull(outline);
      Assert.NotEmpty(outline);
    } finally {
      ReflectionHelpers.SetField(door, "<IsOpen>k__BackingField", false);
    }
  }

  // Fails when a top's lever cell selects other than one full id-less body box and the tally box (mutant: the body
  // box cut short in cupolatop.json or coldblasttop.json, the tally dropped, or a leaf piece in the lever cell).
  [Theory]
  [InlineData("iiex:furnace-cupolatop-n", true)]
  [InlineData("iiex:furnace-coldblasttop-n", false)]
  public void The_lever_cell_selects_one_full_body_and_the_tally(
    string code,
    bool tallyEast
  ) {
    Built(code);
    BlockPos cell = _pos.AddCopy(0, 1, 0);

    Cuboidf[] boxes = _world
      .Accessor.GetBlock(cell)
      .GetSelectionBoxes(_world.Accessor, cell);

    Cuboidf body = Assert.Single(boxes, b => b is not CuboidfWithId);
    Assert.Equal(
      [0f, 0f, 0f, 1f, 1f, 1f],
      [body.X1, body.Y1, body.Z1, body.X2, body.Y2, body.Z2]
    );
    Cuboidf tally = Assert.Single(
      boxes.OfType<CuboidfWithId>(),
      b => b.Id == TunnelDoorVerbs.TallyControl
    );
    Assert.True(tallyEast ? tally.X1 >= 1f : tally.X2 <= 0f);
    Assert.Equal(2, boxes.Length);
  }

  // Fails when the tally board's box cannot be reached from outside the board's face (mutant: the id dropped from the
  // generated row, or a box with no id covering the board in the lever cell).
  [Theory]
  [InlineData("iiex:furnace-cupolatop-n", "cupolatop")]
  [InlineData("iiex:furnace-coldblasttop-n", "coldblasttop")]
  public void A_look_at_the_board_face_selects_the_tally(
    string code,
    string table
  ) {
    Built(code);
    CellBoxes lever = LayoutCells.Of(
      (
        table == "cupolatop"
          ? BlockCupolaTop.Definitions("iiex")
          : BlockColdBlastTop.Definitions("iiex")
      ).Single()
    )[(0, 1, 0)];
    Cuboidf tally = Assert
      .Single(lever.Controls!, c => c.Id == TunnelDoorVerbs.TallyControl)
      .Box;
    int dx = tally.X2 > 1f ? 1 : -1;
    Cuboidf[] shut =
    [
      .. lever
        .Doors!.SelectMany(d => d.Shut)
        .Where(b => b.Y2 > tally.Y1 && b.Y1 < tally.Y2),
    ];
    float z = new[] { tally.Z1 + 0.03f, tally.Z2 - 0.03f }.First(z =>
      shut.All(b => z < b.Z1 || z > b.Z2)
    );
    Vec3d at = new(
      _pos.X + (dx > 0 ? tally.X2 : tally.X1) - dx * 0.001,
      _pos.Y + 1 + (tally.Y1 + tally.Y2) / 2,
      _pos.Z + z
    );

    BlockSelection? sel = Look(at, at.Clone().Add(dx * 3, 0, 0));

    Assert.NotNull(sel);
    Assert.Equal(_pos.AddCopy(0, 1, 0), sel.Position);
    Assert.Equal(TunnelDoorVerbs.TallyControl, sel.SelectionBoxId);
  }

  #region The lining cells

  private const string Common = "game:brickcourse-four-running-black";
  private const string Refractory = "game:refractorybricks-good-tier1";
  private const string Lined = "iiex:bandedbrick-lined-black-s";

  private sealed class Tinted(int color) : Block {
    public override int GetColor(ICoreClientAPI capi, BlockPos pos) => color;
  }

  // A standing cold blast furnace with its hearth banded; the lining cells are the ring's, lowest course first.
  private sealed class Wall {
    public readonly TestWorld World = new();
    public readonly BlockEntityBlastFurnaceCold Furnace;
    public readonly StructureRig Rig;
    public readonly List<BlockPos> Cells;
    private int _nextId = 700;
    private readonly Dictionary<string, Block> _blocks = [];

    public Wall() {
      World.World.Side.Returns(EnumAppSide.Server);
      Block hearth = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      );
      hearth.Attributes = new JsonObject(
        (JObject)
          BlockColdBlastHearth.Definitions("iiex").Single().ToJson()[
            "attributes"
          ]!
      );
      Furnace = new BlockEntityBlastFurnaceCold {
        Pos = new BlockPos(0, 16, 0),
        Block = hearth,
      };
      World.Place(Furnace.Pos, hearth, Furnace);
      World.Attach(Furnace);
      FurnaceLayoutRig.BandHearth(Furnace);
      Rig = StructureRig
        .Around(
          World,
          Furnace,
          BlockColdBlastHearth.Definitions("iiex").Single(),
          0
        )
        .Complete();
      Cells =
      [
        .. Rig
          .Cells.Where(c => c.Wanted == IiexCodes.Lining)
          .Select(c => c.Pos)
          .OrderBy(p => p.Y),
      ];
    }

    public void Lay(BlockPos at, string code) {
      if (!_blocks.TryGetValue(code, out Block? block))
        World.Register(
          _blocks[code] = block =
            TestBlocks.Configure(
              code.Contains("bandedbrick")
                ? new BlockBandedBrick()
                : new Block(),
              code,
              _nextId++
            )
        );
      World.Place(at, block);
    }

    public List<BlockPos> Course(int y) =>
      [.. Cells.Where(c => c.Y == Furnace.Pos.Y + y)];

    // A change of board rebuilds the cached text.
    public string Info(bool board) => Furnace.InfoText(null, board);

    public string Report() {
      Furnace.Api = World.ClientApi;
      World.ClientApi.ClearReceivedCalls();
      Furnace.Interact(World.Player().Player);
      return (string)
        World
          .ClientApi.ReceivedCalls()
          .Single(c => c.GetMethodInfo().Name == "ShowChatMessage")
          .GetArguments()[0]!;
    }
  }

  // Fails when a bare common brick in a lining cell reads as wrong, or counts the furnace whole (mutant: common
  // brick put into IiexCodes.Lining).
  [Theory]
  [InlineData(Common)]
  [InlineData("game:claybricks-good-fire")]
  [InlineData("iiex:bandedbrick-face-fire-n")]
  public void A_bare_brick_in_a_lining_cell_is_unfinished_not_wrong(string code) {
    var wall = new Wall();
    Assert.Equal(56, wall.Cells.Count);

    wall.Lay(wall.Rig.Cell(0, 8, -1), code);

    Assert.Equal(1, wall.Rig.Missing);
    Assert.Contains("is at stage", wall.Rig.MissingReport);
  }

  // Fails when the furnace names a reason for any block in a lining cell.
  [Fact]
  public void Another_block_in_a_lining_cell_is_wrong() {
    var wall = new Wall();

    wall.Lay(wall.Rig.Cell(0, 8, -1), "game:wool-red");

    Assert.Equal(1, wall.Rig.Missing);
    Assert.Contains("wants", wall.Rig.MissingReport);
    Assert.DoesNotContain("is at stage", wall.Rig.MissingReport);
  }

  // Fails when the report writes the line once a cell, or the count does not fall as courses are lined.
  [Fact]
  public void The_courses_to_line_are_told_once_and_fall_to_none() {
    TestLang
      .Service.Get("iiex:bf-info-toline", Arg.Any<object[]>())
      .Returns(ci => "toline " + string.Join('/', ci.Arg<object[]>()));
    try {
      var wall = new Wall();
      foreach (BlockPos at in wall.Cells)
        wall.Lay(at, Common);
      Assert.Equal(12, wall.Course(3).Count);

      for (int y = 3; y <= 8; y++) {
        string line = $"toline {9 - y}/8";
        Assert.Equal(
          [line],
          wall.Report().Split('\n').Where(l => l.StartsWith("toline"))
        );
        Assert.Contains(line, wall.Info(y % 2 == 0));
        foreach (BlockPos at in wall.Course(y))
          wall.Lay(at, Lined);
      }

      Assert.Equal(0, wall.Rig.Missing);
      Assert.DoesNotContain("toline", wall.Info(false));
    } finally {
      TestLang
        .Service.Get("iiex:bf-info-toline", Arg.Any<object[]>())
        .Returns("iiex:bf-info-toline");
    }
  }

  // Fails when a course of both kinds counts as bare (mutant: ToLine takes only the lined kinds, or only the full
  // refractory brick).
  [Fact]
  public void A_course_half_full_and_half_lined_counts_as_lined() {
    var wall = new Wall();
    List<BlockPos> course = wall.Course(3);
    for (int i = 0; i < course.Count; i++)
      wall.Lay(course[i], i % 2 == 0 ? Refractory : Lined);
    foreach (BlockPos at in wall.Course(4))
      wall.Lay(at, Common);

    Assert.Equal(
      (1, 6),
      LiningCourse.ToLine(
        wall.World.Accessor,
        wall.Furnace.Pos,
        LiningFurnace.Blast
      )
    );
  }

  // Fails when an empty cell of the wall is tinted as the first refractory brick in place of a lined one
  // (mutant: the hearth's multiblockOutlineAs attribute dropped), or as the first lined brick in place of the
  // cream one the bare hearth shows (mutant: its multiblockOutlineVariant attribute dropped).
  [Fact]
  public void An_empty_lining_cell_is_outlined_as_lined_brick() {
    var wall = new Wall();
    BlockPos at = wall.Rig.Cell(0, 8, -1);
    wall.World.Register(
      TestBlocks.Configure(
        new Tinted(0x112233),
        "iiex:bandedbrick-lined-red-s",
        690
      )
    );
    wall.World.Register(
      TestBlocks.Configure(
        new Tinted(0x445566),
        "iiex:bandedbrick-lined-cream-s",
        691
      )
    );
    wall.World.Accessor.SetBlock(0, at);

    Assert.Equal(
      ProjectionColors.Of(0x445566),
      Assert
        .Single(wall.Furnace.IncompleteOutline(), c => c.At.Equals(at))
        .Color
    );
  }

  #endregion
}
