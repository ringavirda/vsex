using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Lining;

/// <summary>What the lining asks of one furnace. Offsets are from the hearth part's principal cell and are read
/// without its turn.</summary>
/// <param name="IsHearth">Whether a block is the furnace's hearth part, at any stage.</param>
/// <param name="Asked">The cells a click is read on, each with the course it asks: the course's level above the
/// hearth.</param>
/// <param name="CellsOf">The cells of a course, each <see cref="LiningCell.Pos"/> an offset; empty for a level that
/// takes no lining.</param>
/// <param name="Bill">The price of lining the given cells of one course.</param>
/// <param name="TakesHooped">Whether a hooped common brick is lined; otherwise it is a gap in the course.</param>
internal sealed record LiningFurnace(
  System.Func<Block, bool> IsHearth,
  IReadOnlyList<(Vec3i At, int Course)> Asked,
  System.Func<int, IReadOnlyList<LiningCell>> CellsOf,
  System.Func<IReadOnlyList<LiningCell>, (int Bricks, int Mortar)> Bill,
  bool TakesHooped
) {
  /// <summary>The bricks of the lined courses that meet the lining's opening only at an edge: each cell's offset,
  /// and the two sides toward the lined cells that edge lies between, the west or east one first.</summary>
  public IReadOnlyList<(
    Vec3i At,
    BlockFacing First,
    BlockFacing Second
  )> Corners { get; init; } = [];

  /// <summary>The common bricks a lined cell is made of, elements of <see cref="BandedBrick.CommonBricks"/>;
  /// a cell laid in another is a gap. Null for every one.</summary>
  public IReadOnlyList<string>? Bricks { get; init; }

  /// <summary>The first part of the refusal codes for a gap and a finished course.</summary>
  public string Refusals { get; init; } = "iiex-lining";

  /// <summary>The puddling furnace's stack foot, one row for each turn of its hearth of the drawn hand.</summary>
  public static readonly IReadOnlyList<LiningFurnace> PuddlingFeet = Turns(
    false,
    PuddlingFoot
  );

  private static readonly IReadOnlyList<LiningFurnace> MirroredFeet = Turns(
    true,
    PuddlingFoot
  );

  /// <summary>The cold blast furnace: the six courses above the hearth part, and the throat's level above them,
  /// which takes no lining.</summary>
  public static readonly LiningFurnace Blast = Ring(
    block => block is BlockColdBlastHearth,
    ColdBlastFurnaceLayout.Draw,
    first: 3,
    last: 8,
    refusesAbove: true,
    takesHooped: false
  );

  /// <summary>The cupola furnace: the two laid courses.</summary>
  public static readonly LiningFurnace Cupola = Ring(
    block => block is BlockCupolaHearth,
    CupolaFurnaceLayout.Draw,
    first: 3,
    last: 4,
    refusesAbove: false,
    takesHooped: true
  );

  /// <summary>The cold blast furnace's hearth part, one row for each turn: its course at the level of the taps with
  /// the floor under the bore, and its course at the level of the tuyeres with
  /// the tops open to the shaft. The part keeps them, so no click is read against these rows; a click is asked on
  /// every cell the part fills from the floor to the course at the level of the tuyeres.</summary>
  public static readonly IReadOnlyList<LiningFurnace> BlastHearths =
  [
    .. BandedBrick.Sides.Select((_, turn) => BlastHearth(turn * 90)),
  ];

  /// <summary>The puddling furnace's hearth part, one row for each turn of the drawn hand: the course from the bed up
  /// to the door's lintel, and the course above it. The part keeps them, so no click is read against these rows; a click
  /// is asked on its whole wall cells, clear of the door, its lever's chain and the bed.</summary>
  public static readonly IReadOnlyList<LiningFurnace> PuddlingHearths = Turns(
    false,
    HearthCourses
  );

  private static readonly IReadOnlyList<LiningFurnace> MirroredHearths = Turns(
    true,
    HearthCourses
  );

  /// <summary>The puddling furnace's fire end, one row for each turn of the drawn hand: the course from the grate up to
  /// the fire-hole's lintel, and the course above it. The part keeps them, so no click is read against these rows; a
  /// click is asked on every cell the part fills at both levels but the firing hole and the grate.</summary>
  public static readonly IReadOnlyList<LiningFurnace> PuddlingFireboxes = Turns(
    false,
    FireboxCourses
  );

  private static readonly IReadOnlyList<LiningFurnace> MirroredFireboxes =
    Turns(true, FireboxCourses);

  /// <summary>The stack foot of a puddling furnace whose hearth stands in <paramref name="frame"/>.</summary>
  public static LiningFurnace PuddlingFootOf(PuddlingFrame frame) =>
    (frame.Mirrored ? MirroredFeet : PuddlingFeet)[frame.Angle / 90];

  /// <summary>The puddling hearth part's courses in <paramref name="frame"/>.</summary>
  public static LiningFurnace PuddlingHearthOf(PuddlingFrame frame) =>
    (frame.Mirrored ? MirroredHearths : PuddlingHearths)[frame.Angle / 90];

  /// <summary>The puddling fire end's courses in <paramref name="frame"/>.</summary>
  public static LiningFurnace PuddlingFireboxOf(PuddlingFrame frame) =>
    (frame.Mirrored ? MirroredFireboxes : PuddlingFireboxes)[frame.Angle / 90];

  /// <summary>The cupola's hearth part, one row for each turn as <see cref="BlastHearths"/>: its course at the level
  /// of the tap and its course at the level of the tuyeres. The floor lies under the sand and takes no
  /// lining.</summary>
  public static readonly IReadOnlyList<LiningFurnace> CupolaHearths =
  [
    .. BandedBrick.Sides.Select(
      (_, turn) =>
        HearthPart(
          block => block is BlockCupolaHearth,
          BlockCupolaHearth.Footprint,
          CupolaFurnaceLayout.Draw,
          [],
          turn * 90
        )
    ),
  ];

  /// <summary>The cupola's top part, one row for each turn: its course at the level of the charging door. The part
  /// keeps it, so no click is read against these rows; a click is asked on every cell of the course but the
  /// door's.</summary>
  public static readonly IReadOnlyList<LiningFurnace> CupolaTops =
  [
    .. BandedBrick.Sides.Select((_, turn) => CupolaTop(turn * 90)),
  ];

  /// <summary>A part that takes no lining.</summary>
  public static readonly LiningFurnace None = new(
    _ => false,
    [],
    _ => [],
    _ => (0, 0),
    TakesHooped: false
  );

  /// <summary>The furnaces a click on laid brick is read against.</summary>
  public static readonly IReadOnlyList<LiningFurnace> All =
  [
    Blast,
    Cupola,
    .. PuddlingFeet,
    .. MirroredFeet,
  ];

  /// <summary>The levels of the courses that take a lining, lowest first.</summary>
  public IEnumerable<int> Levels =>
    Asked
      .Select(a => a.Course)
      .Distinct()
      .Where(c => CellsOf(c).Count > 0)
      .Order();

  /// <summary>How many courses take a lining.</summary>
  public int Courses => Levels.Count();

  /// <summary>A furnace whose whole foot is one course, its bare sides billed by <see cref="LiningCourse.Bill"/>.</summary>
  /// <param name="isHearth">Whether a block is the furnace's hearth part.</param>
  /// <param name="cells">The foot's lined cells, each <see cref="LiningCell.Pos"/> an offset from the hearth
  /// principal; not empty. The course is named by the lowest level among them.</param>
  /// <param name="asked">The offsets a click is read on; null for the cells of the course alone.</param>
  /// <exception cref="InvalidOperationException"><paramref name="cells"/> is empty.</exception>
  public static LiningFurnace Foot(
    System.Func<Block, bool> isHearth,
    IReadOnlyList<LiningCell> cells,
    IReadOnlyList<Vec3i>? asked = null
  ) {
    int course = cells.Min(c => c.Pos.Y);
    return new LiningFurnace(
      isHearth,
      [
        .. (
          asked ?? [.. cells.Select(c => new Vec3i(c.Pos.X, c.Pos.Y, c.Pos.Z))]
        ).Select(at => (at, course)),
      ],
      y => y == course ? cells : [],
      lining => LiningCourse.Bill(lining.Sum(c => c.Faces)),
      TakesHooped: false
    ) {
      Refusals = "iiex-lining-foot",
    };
  }

  // One row for each turn of one hand, in the order of BandedBrick.Sides.
  private static IReadOnlyList<LiningFurnace> Turns(
    bool mirrored,
    System.Func<PuddlingFrame, LiningFurnace> of
  ) =>
    [
      .. BandedBrick.Sides.Select(
        (_, turn) => of(new PuddlingFrame(turn * 90, mirrored))
      ),
    ];

  private static LiningFurnace HearthCourses(PuddlingFrame frame) =>
    Part(
      block => block is BlockPuddlingHearth,
      frame,
      [
        (new Vec3i(0, 1, -2), "n", 1),
        (new Vec3i(1, 1, -2), "n", 1),
        (new Vec3i(1, 1, 0), "s", 1),
        (new Vec3i(0, 1, 0), "s", 1),
        (new Vec3i(0, 2, -2), "n", 1),
        (new Vec3i(1, 2, -2), "n", 1),
        (new Vec3i(1, 2, 0), "s", 1),
        (new Vec3i(0, 2, 0), "s", 2),
      ],
      [
        new Vec3i(0, 1, -2),
        new Vec3i(1, 1, -2),
        new Vec3i(1, 1, 0),
        new Vec3i(0, 2, -2),
        new Vec3i(1, 2, -2),
      ]
    );

  private static LiningFurnace FireboxCourses(PuddlingFrame frame) =>
    Part(
      block => block is BlockPuddlingFirebox,
      frame,
      [
        (new Vec3i(0, 1, -2), "n", 1),
        (new Vec3i(1, 1, -2), "n", 1),
        (new Vec3i(-1, 1, -1), "w", 1),
        (new Vec3i(1, 1, 0), "s", 1),
        (new Vec3i(0, 1, 0), "s", 3),
        (new Vec3i(1, 1, -1), "w", 2),
        (new Vec3i(0, 2, -2), "n", 1),
        (new Vec3i(1, 2, -2), "n", 1),
        (new Vec3i(-1, 2, -1), "w", 1),
        (new Vec3i(1, 2, 0), "s", 1),
        (new Vec3i(0, 2, 0), "s", 2),
      ],
      [
        new Vec3i(-1, 1, -2),
        new Vec3i(0, 1, -2),
        new Vec3i(1, 1, -2),
        new Vec3i(-1, 1, -1),
        new Vec3i(1, 1, -1),
        new Vec3i(-1, 1, 0),
        new Vec3i(1, 1, 0),
        new Vec3i(-1, 2, -2),
        new Vec3i(0, 2, -2),
        new Vec3i(1, 2, -2),
        new Vec3i(-1, 2, -1),
        new Vec3i(-1, 2, 0),
        new Vec3i(0, 2, 0),
        new Vec3i(1, 2, 0),
      ]
    );

  private static LiningFurnace CupolaTop(int angle) {
    BlockPos Turned(int x, int z) =>
      ExOrientation.GlobalPos(new BlockPos(0, 0, 0), x, 0, z, angle);
    LiningCell Wall(int x, int z, string side) =>
      new(
        Turned(x, z),
        BandedBrick.Lined,
        ExOrientation.RotateSideWord(side, angle),
        1,
        false
      );
    return Foot(
      block => block is BlockCupolaTop,
      [Wall(-1, -1, "n"), Wall(0, 0, "e"), Wall(-1, 1, "s"), Wall(-2, 0, "w")],
      [
        .. BlockCupolaTop
          .Footprint.Where(c => c.Y == 0)
          .Select(c => Turned(c.X, c.Z))
          .Select(at => new Vec3i(at.X, at.Y, at.Z)),
      ]
    ) with {
      Refusals = "iiex-lining",
    };
  }

  // The three cells under the bore are lined on top, with the first course.
  private static LiningFurnace BlastHearth(int angle) =>
    HearthPart(
      block => block is BlockColdBlastHearth,
      BlockColdBlastHearth.Footprint,
      ColdBlastFurnaceLayout.Draw,
      [
        .. Enumerable
          .Range(-1, 3)
          .Select(x => new LiningCell(
            new BlockPos(x, 0, 0),
            BandedBrick.Lined,
            "n",
            1,
            false
          )),
      ],
      angle,
      // The shaft is 3 by 3 over the hearth, so the upper course's cells under it are lined on top too.
      cell =>
        cell.Pos.Y == 2 && System.Math.Abs(cell.Pos.X) < 2
          ? cell with {
            Faces = cell.Faces + 1,
          }
          : cell
    );

  // The two courses a hearth part keeps, at levels 1 and 2 of its layout; the floor's cells go with the first.
  // A change of a course's cell is made before the turn.
  private static LiningFurnace HearthPart(
    System.Func<Block, bool> isHearth,
    IReadOnlyList<FillerCellSpec> footprint,
    Action<MultiblockLayoutBuilder> draw,
    IReadOnlyList<LiningCell> floor,
    int angle,
    System.Func<LiningCell, LiningCell>? change = null
  ) {
    LiningFurnace ring = Ring(
      isHearth,
      draw,
      first: 1,
      last: 2,
      refusesAbove: false,
      takesHooped: false
    );
    LiningCell Turned(LiningCell cell) =>
      cell with {
        Pos = ExOrientation.GlobalPos(
          new BlockPos(0, 0, 0),
          cell.Pos.X,
          cell.Pos.Y,
          cell.Pos.Z,
          angle
        ),
        Side = ExOrientation.RotateSideWord(cell.Side, angle),
      };
    ILookup<int, LiningCell> courses = floor
      .Select(c => (Course: 1, Cell: Turned(c)))
      .Concat(
        ring.Levels.SelectMany(y =>
          ring.CellsOf(y)
            .Select(c => (Course: y, Cell: Turned(change?.Invoke(c) ?? c)))
        )
      )
      .ToLookup(c => c.Course, c => c.Cell);
    return ring with {
      Asked = AskedOn(
        footprint
          .Select(c => new Vec3i(c.X, c.Y, c.Z))
          .Prepend(new Vec3i(0, 0, 0)),
        angle
      ),
      CellsOf = y => [.. courses[y]],
      Corners = [],
    };
  }

  /// <summary>The course a click on the cell at <paramref name="offset"/> from the principal asks; null where none
  /// is asked.</summary>
  public int? CourseAt(BlockPos offset) {
    foreach ((Vec3i at, int course) in Asked)
      if (at.X == offset.X && at.Y == offset.Y && at.Z == offset.Z)
        return course;
    return null;
  }

  // The cells a click is read on, drawn unturned, each with the course of its level; a level of none is left out.
  private static (Vec3i At, int Course)[] AskedOn(
    IEnumerable<Vec3i> cells,
    int angle
  ) =>
    [
      .. from cell in cells
      let course = PartLining.CourseAt(cell.Y)
      where course != null
      let at = ExOrientation.GlobalPos(
        new BlockPos(0, 0, 0),
        cell.X,
        cell.Y,
        cell.Z,
        angle
      )
      select (new Vec3i(at.X, at.Y, at.Z), course.Value),
    ];

  // A part whose courses are its levels; cells and asked are drawn, in the frame of neither hand nor turn.
  private static LiningFurnace Part(
    System.Func<Block, bool> isPart,
    PuddlingFrame frame,
    (Vec3i At, string Side, int Faces)[] cells,
    Vec3i[] asked
  ) {
    ILookup<int, LiningCell> courses = cells.ToLookup(
      c => c.At.Y,
      c => new LiningCell(
        frame.At(new BlockPos(0, 0, 0), c.At),
        BandedBrick.Lined,
        frame.Side(c.Side),
        c.Faces,
        false
      )
    );
    PuddlingFrame hand = frame with { Angle = 0 };
    return new LiningFurnace(
      isPart,
      AskedOn(asked.Select(hand.Offset), frame.Angle),
      y => [.. courses[y]],
      lining => LiningCourse.Bill(lining.Sum(c => c.Faces)),
      TakesHooped: false
    );
  }

  private static LiningFurnace PuddlingFoot(PuddlingFrame frame) {
    BlockPos Turned(Vec3i at) => frame.At(new BlockPos(0, 0, 0), at);
    BlockFacing Facing(string side) =>
      BlockFacing.FromFirstLetter(frame.Side(side));
    return Foot(
      block =>
        block is BlockPuddlingHearth hearth
        && PuddlingFrame.Of(hearth) == frame,
      [
        .. StackFoot
          .Rows.Where(r => r.Lines)
          .Select(r => new LiningCell(
            Turned(r.Cell),
            r.Floor ? BandedBrick.LinedTop : BandedBrick.Lined,
            frame.Side(r.Side),
            1,
            false
          )),
      ],
      [.. StackFoot.Rows.Select(r => frame.Offset(r.Cell))]
    ) with {
      Bricks = StackFoot.CommonBricks,
      Corners =
      [
        .. StackFoot.Corners.Select(c =>
        {
          (BlockFacing first, BlockFacing second) = (
            Facing(c.First),
            Facing(c.Second)
          );
          return first.Axis == EnumAxis.X
            ? (frame.Offset(c.Cell), first, second)
            : (frame.Offset(c.Cell), second, first);
        }),
      ],
    };
  }

  // The courses of a shaft furnace's brick round the bore, from level first to level last of its layout.
  private static LiningFurnace Ring(
    System.Func<Block, bool> isHearth,
    Action<MultiblockLayoutBuilder> draw,
    int first,
    int last,
    bool refusesAbove,
    bool takesHooped
  ) {
    var attributes = (JObject)
      ExBlockDef.Create("iiex", "layoutprobe").MultiblockLayout(draw).ToJson()[
        "attributes"
      ]!;
    HashSet<(int X, int Y, int Z)> drawn =
    [
      .. attributes["multiblockStructure"]!["offsets"]!.Select(o =>
        ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!)
      ),
    ];
    IReadOnlySet<(int X, int Y, int Z)> charged = MultiblockCellRoles
      .FromAttributes(new JsonObject(attributes))
      .CellsOf(FurnaceCellRoles.Chargeable);
    var cells = new List<LiningCell>();
    foreach ((int x, int y, int z) in drawn) {
      if (y < first || y > last || charged.Contains((x, y, z)))
        continue;
      BlockFacing[] lined =
      [
        .. BlockFacing.HORIZONTALS.Where(f =>
          charged.Contains((x + f.Normali.X, y, z + f.Normali.Z))
        ),
      ];
      if (lined.Length == 0)
        continue;
      bool outward = lined.Any(f =>
        !drawn.Contains((x - f.Normali.X, y, z - f.Normali.Z))
      );
      cells.Add(
        new LiningCell(
          new BlockPos(x, y, z),
          lined.Length == 1 ? BandedBrick.Lined : BandedBrick.LinedCorner,
          SideOf(lined),
          lined.Length,
          outward
        )
      );
    }
    ILookup<int, LiningCell> courses = cells.ToLookup(c => c.Pos.Y);
    List<(Vec3i At, int Course)> asked =
    [
      .. cells.Select(c => (new Vec3i(c.Pos.X, c.Pos.Y, c.Pos.Z), c.Pos.Y)),
    ];
    // The throat's cells stand straight above the last course.
    if (refusesAbove)
      asked.AddRange(
        courses[last]
          .Select(c => (new Vec3i(c.Pos.X, last + 1, c.Pos.Z), last + 1))
      );
    return new LiningFurnace(
      isHearth,
      asked,
      y => [.. courses[y]],
      lining => LiningCourse.Bill(lining.Sum(c => c.Faces)),
      takesHooped
    ) {
      Corners = CornersOf(cells, drawn, charged),
    };
  }

  private static IReadOnlyList<(
    Vec3i At,
    BlockFacing First,
    BlockFacing Second
  )> CornersOf(
    List<LiningCell> cells,
    HashSet<(int X, int Y, int Z)> drawn,
    IReadOnlySet<(int X, int Y, int Z)> charged
  ) {
    HashSet<(int X, int Y, int Z)> lined =
    [
      .. cells.Select(c => (c.Pos.X, c.Pos.Y, c.Pos.Z)),
    ];
    return
    [
      .. from cell in drawn
      where !charged.Contains(cell) && !lined.Contains(cell)
      from x in (BlockFacing[])[BlockFacing.WEST, BlockFacing.EAST]
      from z in (BlockFacing[])[BlockFacing.NORTH, BlockFacing.SOUTH]
      where
        lined.Contains((cell.X + x.Normali.X, cell.Y, cell.Z))
        && lined.Contains((cell.X, cell.Y, cell.Z + z.Normali.Z))
        && charged.Contains(
          (cell.X + x.Normali.X, cell.Y, cell.Z + z.Normali.Z)
        )
      select (new Vec3i(cell.X, cell.Y, cell.Z), x, z),
    ];
  }

  // The turn that lays the drawn lining, south or south and west, on the lined sides.
  private static string SideOf(BlockFacing[] lined) {
    string[] drawn = lined.Length == 1 ? ["s"] : ["s", "w"];
    HashSet<string> wanted = [.. lined.Select(f => f.Code[..1])];
    int turn = Enumerable
      .Range(0, 4)
      .First(t =>
        wanted.SetEquals(
          drawn.Select(d =>
            BandedBrick.Sides[(Array.IndexOf(BandedBrick.Sides, d) + t) % 4]
          )
        )
      );
    return BandedBrick.Sides[turn];
  }
}
