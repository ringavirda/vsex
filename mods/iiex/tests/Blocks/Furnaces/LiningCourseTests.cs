using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lining courses of each furnace and their bill, by place above a hearth part.</summary>
public class LiningCourseTests {
  private static readonly BlockPos Core = new(0, 16, 0);

  private static BlockColdBlastHearth HearthBlock(string side) =>
    TestBlocks.Configure(
      new BlockColdBlastHearth(),
      $"iiex:furnace-coldblasthearth-{side}",
      1,
      ("side", side)
    );

  private static BlockCupolaHearth CupolaBlock(string side) =>
    TestBlocks.Configure(
      new BlockCupolaHearth(),
      $"iiex:furnace-cupolahearth-{side}",
      2,
      ("side", side)
    );

  private static TestWorld WithCupolaAt(BlockPos hearth) {
    var world = new TestWorld();
    world.Place(hearth, CupolaBlock("n"));
    return world;
  }

  private static void Put(TestWorld world, BlockPos at, string code, int id) =>
    world.Place(at, TestBlocks.Configure(new Block(), code, id));

  private static TestWorld WithHearthAt(params BlockPos[] hearths) {
    var world = new TestWorld();
    foreach (BlockPos at in hearths)
      world.Place(at, HearthBlock("n"));
    return world;
  }

  private static LiningCourse Course(TestWorld world, int x, int y, int z) {
    LiningCourse? course = LiningCourse.At(
      world.Accessor,
      Core.AddCopy(x, y, z)
    );
    Assert.NotNull(course);
    return course;
  }

  // The north wall's middle cell of each lining level.
  private static (int X, int Y, int Z) WallAt(int y) =>
    y == 8 ? (0, 8, -1) : (0, y, -2);

  private static BlockFacing[] LinedSides(LiningCell cell) {
    int turn = Array.IndexOf(BandedBrick.Sides, cell.Side);
    string[] drawn = cell.Kind == BandedBrick.Lined ? ["s"] : ["s", "w"];
    return
    [
      .. drawn.Select(d =>
        BlockFacing.FromFirstLetter(
          BandedBrick.Sides[(Array.IndexOf(BandedBrick.Sides, d) + turn) % 4]
        )
      ),
    ];
  }

  // Fails when the bill is rounded down, or when the throat's level takes a lining.
  [Fact]
  public void Courses_HoldTheCellsAndBillOfThePage() {
    var world = WithHearthAt(Core);
    var rows =
      new List<(int Y, int Cells, int Faces, int Bricks, int Mortar)>();
    foreach (int y in new[] { 3, 4, 5, 6, 7, 8 }) {
      (int x, _, int z) = WallAt(y);
      LiningCourse course = Course(world, x, y, z);
      Assert.True(course.Takes);
      Assert.Equal(Core, course.Hearth);
      Assert.Equal(y, course.Y);
      int faces = course.Cells.Sum(c => c.Faces);
      (int bricks, int mortar) = LiningCourse.Bill(faces);
      rows.Add((y, course.Cells.Count, faces, bricks, mortar));
    }

    Assert.Equal(
      [
        (3, 12, 12, 18, 2),
        (4, 12, 12, 18, 2),
        (5, 12, 12, 18, 2),
        (6, 8, 12, 18, 2),
        (7, 8, 12, 18, 2),
        (8, 4, 4, 6, 1),
      ],
      rows
    );
    Assert.Equal(6, LiningFurnace.Blast.Courses);
    Assert.Equal(56, rows.Sum(r => r.Cells));
    Assert.Equal(64, rows.Sum(r => r.Faces));
    Assert.Equal(96, rows.Sum(r => r.Bricks));
    Assert.Equal(11, rows.Sum(r => r.Mortar));
    foreach ((int x, int z) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) }) {
      LiningCourse throat = Course(world, x, 9, z);
      Assert.False(throat.Takes);
      Assert.Equal(9, throat.Y);
      Assert.Empty(throat.Cells);
    }
  }

  // Fails when the mortar or the bricks are rounded down.
  [Theory]
  [InlineData(1, 2, 1)]
  [InlineData(8, 12, 1)]
  [InlineData(9, 14, 2)]
  public void Bill_RoundsUp(int faces, int bricks, int mortar) =>
    Assert.Equal((bricks, mortar), LiningCourse.Bill(faces));

  // Fails when a cell's kind is read from the chargeable cells of any level, or its outward side from the far
  // side of a wall that is two bricks thick.
  [Fact]
  public void Cells_CountByKind_AndTheMiddlesOfTheLegsLookOut() {
    var world = WithHearthAt(Core);
    List<LiningCell> cells =
    [
      .. new[] { 3, 4, 5, 6, 7, 8 }.SelectMany(y =>
      {
        (int x, _, int z) = WallAt(y);
        return Course(world, x, y, z).Cells;
      }),
    ];

    Assert.Equal(
      40,
      cells.Count(c => c.Kind == BandedBrick.Lined && !c.Outward)
    );
    Assert.Equal(8, cells.Count(c => c.Kind == BandedBrick.LinedCorner));
    Assert.Equal(
      new HashSet<BlockPos>(
        new[] { 6, 7 }.SelectMany(y =>
          new[] { (0, -2), (2, 0), (0, 2), (-2, 0) }.Select(a =>
            Core.AddCopy(a.Item1, y, a.Item2)
          )
        )
      ),
      cells.Where(c => c.Outward).Select(c => c.Pos).ToHashSet()
    );
    Assert.All(
      cells,
      c => Assert.Equal(c.Kind == BandedBrick.Lined ? 1 : 2, c.Faces)
    );
  }

  // Fails when a letter names the lined side itself, or when the hearth's turn is applied to the letters.
  [Theory]
  [InlineData("n", 0)]
  [InlineData("w", 90)]
  [InlineData("s", 180)]
  [InlineData("e", 270)]
  public void LinedSides_FaceTheCharge_HoweverTheHearthIsTurned(
    string side,
    int angle
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = Core.Copy(),
      Block = HearthBlock(side),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    StructureRig rig = StructureRig.Around(
      world,
      furnace,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      angle
    );
    HashSet<BlockPos> charged =
    [
      .. rig
        .Cells.Where(c =>
          c.Wanted is IiexCodes.ChargeShaft or IiexCodes.HearthCell
        )
        .Select(c => c.Pos),
    ];

    int faces = 0;
    foreach (int y in new[] { 3, 4, 5, 6, 7, 8 }) {
      (int x, _, int z) = WallAt(y);
      foreach (LiningCell cell in Course(world, x, y, z).Cells) {
        Assert.DoesNotContain(cell.Pos, charged);
        BlockFacing[] lined = LinedSides(cell);
        Assert.Equal(
          BlockFacing
            .HORIZONTALS.Where(f => charged.Contains(cell.Pos.AddCopy(f)))
            .ToHashSet(),
          lined.ToHashSet()
        );
        faces += lined.Length;
      }
    }
    Assert.Equal(64, faces);
  }

  // Fails when any brick near a hearth, or a wall with no hearth under it, answers with a course.
  [Fact]
  public void OtherCells_HaveNoCourse() {
    var world = WithHearthAt(Core);
    foreach (
      (int x, int y, int z) in new[]
      {
        (0, 3, -3),
        (-2, 3, -2),
        (0, 3, -1),
        (0, 2, -2),
        (0, 10, -1),
        (9, 3, 9),
      }
    )
      Assert.Null(LiningCourse.At(world.Accessor, Core.AddCopy(x, y, z)));

    Assert.Null(
      LiningCourse.At(new TestWorld().Accessor, Core.AddCopy(0, 3, -2))
    );
  }

  // Fails when a hearth further below wins over the nearer one.
  [Fact]
  public void TwoHearths_TheNearerBelowWins() {
    BlockPos upper = Core.AddCopy(0, 2, 0);
    var world = WithHearthAt(Core, upper);

    LiningCourse course = Course(world, 0, 5, -2);

    Assert.Equal(upper, course.Hearth);
    Assert.Equal(3, course.Y);
  }

  // Fails when a corner counts as lined by a diagonal neighbour, or when the cupola takes the blast row's levels.
  [Fact]
  public void Cupola_HasTwoCoursesOfFourMiddleCells() {
    var world = WithCupolaAt(Core);
    var cells = new List<LiningCell>();
    foreach (int y in new[] { 3, 4 }) {
      LiningCourse course = Course(world, 0, y, -1);
      Assert.Same(LiningFurnace.Cupola, course.Furnace);
      Assert.Equal(Core, course.Hearth);
      Assert.Equal(y, course.Y);
      Assert.Equal(4, course.Cells.Count);
      Assert.Equal((6, 1), course.Furnace.Bill(course.Cells));
      cells.AddRange(course.Cells);
    }

    Assert.Equal(2, LiningFurnace.Cupola.Courses);
    Assert.True(LiningFurnace.Cupola.TakesHooped);
    Assert.False(LiningFurnace.Blast.TakesHooped);
    Assert.Equal(
      new HashSet<BlockPos>(
        new[] { 3, 4 }.SelectMany(y =>
          BlockFacing.HORIZONTALS.Select(f => Core.AddCopy(0, y, 0).AddCopy(f))
        )
      ),
      cells.Select(c => c.Pos).ToHashSet()
    );
    Assert.All(
      cells,
      c => {
        Assert.Equal(BandedBrick.Lined, c.Kind);
        Assert.Equal(1, c.Faces);
        Assert.True(c.Outward);
      }
    );
  }

  // Fails when the cupola's cells are read from the whole of its layout.
  [Fact]
  public void Cupola_HasNoCourseBesideItsOtherLevels() {
    var world = WithCupolaAt(Core);
    foreach (int y in new[] { 0, 1, 2, 5, 6 })
      foreach (BlockFacing f in BlockFacing.HORIZONTALS)
        Assert.Null(
          LiningCourse.At(world.Accessor, Core.AddCopy(0, y, 0).AddCopy(f))
        );
  }

  // Fails when a letter names the lined side itself.
  [Theory]
  [InlineData("n", 0)]
  [InlineData("w", 90)]
  [InlineData("s", 180)]
  [InlineData("e", 270)]
  public void Cupola_LinedSidesFaceTheCharge_HoweverTheHearthIsTurned(
    string side,
    int angle
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    var furnace = new BlockEntityCupolaFurnace {
      Pos = Core.Copy(),
      Block = CupolaBlock(side),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    StructureRig rig = StructureRig.Around(
      world,
      furnace,
      BlockCupolaHearth.Definitions("iiex").Single(),
      angle
    );
    HashSet<BlockPos> charged =
    [
      .. rig
        .Cells.Where(c =>
          c.Wanted is IiexCodes.ChargeShaft or IiexCodes.HearthCell
        )
        .Select(c => c.Pos),
    ];

    foreach (int y in new[] { 3, 4 })
      foreach (LiningCell cell in Course(world, 0, y, -1).Cells)
        Assert.Equal(
          BlockFacing
            .HORIZONTALS.Where(f => charged.Contains(cell.Pos.AddCopy(f)))
            .ToHashSet(),
          LinedSides(cell).ToHashSet()
        );
  }

  // Fails when the first row wins over the nearer hearth.
  [Fact]
  public void ACupolaBesideABlastFurnace_TheNearerHearthWins() {
    BlockPos cupola = Core.AddCopy(0, 0, -3);
    var world = WithHearthAt(Core);
    BlockPos cell = cupola.AddCopy(0, 3, 1);
    Assert.Equal(cell, Core.AddCopy(0, 3, -2));
    Assert.Same(
      LiningFurnace.Blast,
      LiningCourse.At(world.Accessor, cell)!.Furnace
    );

    world.Place(cupola, CupolaBlock("n"));
    LiningCourse course = LiningCourse.At(world.Accessor, cell)!;

    Assert.Same(LiningFurnace.Cupola, course.Furnace);
    Assert.Equal(cupola, course.Hearth);
  }

  // Fails when cells are counted for courses, when a full refractory block or a lined kind is not a lining, or
  // when an empty cell, a common brick or a fire brick is one.
  [Fact]
  public void ToLine_CountsTheBareCourses() {
    var world = WithCupolaAt(Core);
    (int, int) ToLine() =>
      LiningCourse.ToLine(world.Accessor, Core, LiningFurnace.Cupola);
    BlockPos[] Ring(int y) =>
      [
        .. BlockFacing.HORIZONTALS.Select(f =>
          Core.AddCopy(0, y, 0).AddCopy(f)
        ),
      ];
    Assert.Equal((2, 2), ToLine());

    string[] linings =
    [
      "iiex:bandedbrick-lined-red-n",
      "iiex:bandedbrick-linedface-red-n",
      "iiex:hoopedbrick-linedface-red-n",
      "game:refractorybricks-good-tier2",
    ];
    for (int i = 0; i < 4; i++)
      Put(world, Ring(3)[i], linings[i], 10 + i);
    Assert.Equal((1, 2), ToLine());

    Put(world, Ring(4)[0], "iiex:bandedbrick-linedcorner-red-n", 14);
    Put(world, Ring(4)[1], "iiex:hoopedbrick-face-tier1-n", 15);
    Put(world, Ring(4)[2], "iiex:bandedbrick-plain-tier3", 16);
    Assert.Equal((1, 2), ToLine());
    string[] bare =
    [
      "game:claybricks-good-fire",
      "iiex:bandedbrick-face-red-n",
      "iiex:hoopedbrick-face-red-n",
    ];
    for (int i = 0; i < bare.Length; i++) {
      Put(world, Ring(4)[3], bare[i], 17 + i);
      Assert.Equal((1, 2), ToLine());
    }

    Put(world, Ring(4)[3], "game:refractorybricks-good-tier1", 20);
    Assert.Equal((0, 2), ToLine());
  }

  // Fails when a foot's cell asks only for the cells of its own level, or when the bill is counted from faces.
  [Fact]
  public void Foot_IsOneCourseFromAnyOfItsCells() {
    LiningCell[] cells =
    [
      new(new BlockPos(1, 0, 0), BandedBrick.Lined, "n", 1, true),
      new(new BlockPos(-1, 0, 0), BandedBrick.Lined, "n", 1, true),
      new(new BlockPos(0, 1, 1), BandedBrick.Lined, "n", 1, true),
    ];
    var foot = LiningFurnace.Foot(b => b is BlockCupolaHearth, cells);
    var world = WithCupolaAt(Core);

    foreach (LiningCell cell in cells) {
      LiningCourse course = LiningCourse.At(
        world.Accessor,
        Core.AddCopy(cell.Pos.X, cell.Pos.Y, cell.Pos.Z),
        [foot]
      )!;
      Assert.Equal(Core, course.Hearth);
      Assert.Equal(0, course.Y);
      Assert.Equal(
        cells.Select(c => Core.AddCopy(c.Pos.X, c.Pos.Y, c.Pos.Z)),
        course.Cells.Select(c => c.Pos)
      );
      Assert.Equal((5, 1), foot.Bill(course.Cells));
    }
    Assert.Equal(1, foot.Courses);
    Assert.False(foot.TakesHooped);
    Assert.Equal((1, 1), LiningCourse.ToLine(world.Accessor, Core, foot));
  }
}
