using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.Forgings;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>The cupola's top part: a ring of brick courses round the shaft, the chimney over it and the charging
/// door in the ring's east face, built in six stages. The shutter and the tally board work only once the part is
/// built; the frame takes the charge. Its first course is lined in refractory brick once it is built, see
/// <see cref="LiningAct"/>.</summary>
[BlockRegister]
public partial class BlockCupolaTop : BlockShaftTop, IExBlockDefProvider {
  #region Code-first definition

  private static ConstructionStage CommonCourse(
    ConstructionStage s,
    string domain,
    int bricks,
    int mortar
  ) =>
    s.RequireCommon(domain, bricks)
      .Require("game:mortar", mortar, $"{domain}:rcc-ingredient-mortar")
      .Tool(StageTools.Trowel);

  // The stages of an older world, which saved a stage's number and no name.
  private static readonly string[] NumberedStages =
  [
    "frame",
    "first-course",
    "second-course",
    "third-course",
    "fourth-course",
    "hoops",
    "hat",
    "door",
  ];

  // Bit 0 the lowest course; all four of an older world's finished top carry hoops.
  private const int OldHoopMask = 0b1111;

  /// <summary>The cupola top blocktype, <c>side</c> the four horizontal orientations.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      PartBrick.Textures(
        DoorBlock<BlockCupolaTop>(domain, "furnace/cupolatop")
          .Material(EnumBlockMaterial.Brick)
          .MaxStackSize(1)
          .HiddenInHand()
          .Behavior("MultiblockStructure")
          .Behavior("ExOrientable")
          .Behavior("BlockEntityInteract")
          .NoDrops()
          .Construction(c =>
            c.PaidTexture("common", $"{PartBrick.Key}-{{{PartBrick.Key}}}")
              .Numbered(NumberedStages)
              .Gone(
                "hoops",
                "fourth-course",
                row => row.Mark("hoops", OldHoopMask)
              )
              .Gone(
                "hat",
                "fourth-course",
                row => row.Mark("hoops", OldHoopMask).Flag("cap")
              )
              .Gone(
                "door",
                "charging-door",
                row => row.Mark("hoops", OldHoopMask).Flag("cap")
              )
              .Stage("frame", _ => { })
              .Stage(
                "first-course",
                s =>
                  CommonCourse(
                      s,
                      domain,
                      CupolaTopLayout.FirstCourseBricks,
                      CupolaTopLayout.FirstCourseMortar
                    )
                    .RequireBolts(
                      domain,
                      BoltBundles.Of(CupolaTopLayout.HoopBolts)
                    )
              )
              .Stage(
                "second-course",
                s =>
                  CommonCourse(
                    s,
                    domain,
                    CupolaTopLayout.SecondCourseBricks,
                    CupolaTopLayout.SecondCourseMortar
                  )
              )
              .Stage(
                "third-course",
                s =>
                  CommonCourse(
                    s,
                    domain,
                    CupolaTopLayout.ThirdCourseBricks,
                    CupolaTopLayout.ThirdCourseMortar
                  )
              )
              .Stage(
                "fourth-course",
                s =>
                  CommonCourse(
                    s,
                    domain,
                    CupolaTopLayout.FourthCourseBricks,
                    CupolaTopLayout.FourthCourseMortar
                  )
              )
              .Stage(
                "charging-door",
                s =>
                  s.RequireIronPlate(domain, 2)
                    .RequireIronRod(domain, 1)
                    .RequireBolts(
                      domain,
                      BoltBundles.Of(CupolaTopLayout.DoorBolts)
                    )
                    .RequireChains(domain, 1)
                    .RequirePlanks(domain, 1)
                    .Require(
                      $"{domain}:{ForgedPartItemDefinitions.PullHookCode}",
                      1,
                      $"{domain}:rcc-ingredient-pullhook"
                    )
                    .Require(
                      $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                      1,
                      $"{domain}:rcc-ingredient-lever"
                    )
                    .Tool(StageTools.Wrench)
              )
          )
          // `type` names the family member; every furnace part shares the code `iiex:furnace`.
          .VariantGroup("type", "cupolatop")
          .SideVariant()
          .Attribute("placed", new { front = "east", worked = true })
          .ShapeByTypePerOrientation("iiex:furnace/cupolatop", 90)
          .ShapeSelectiveElements(CupolaTopLayout.StageGroups[0][0] + "/*")
          .CreativeCommon("*-n")
          .HandbookPage("iiex-cupola")
          .Layout("iiex:furnace/cupolatop")
          .FillerOffsets(
            Footprint.Derive(
              CupolaFurnaceLayout.Draw,
              "iiex:furnace-cupolatop",
              CupolaFurnaceLayout.Parts
            )
          )
          .MultiblockLayout(CupolaFurnaceLayout.Draw)
          .Attribute(
            "multiblockOutlineVariant",
            new { key = "common", bare = "red" }
          )
          .Replaceable(400)
          .Resistance(20f)
          .LightAbsorption(0)
          .Sound("walk", "game:walk/stone")
          .SoundByType("place", "*", "game:block/anvil")
          .SoundByTool(
            EnumTool.Pickaxe,
            "game:block/rock-hit-pickaxe",
            "game:block/rock-break-pickaxe"
          )
          .SolidNonOpaque()
          // The cap's cone, which the part's own shape does not name.
          .Texture("iron4", "game:block/metal/sheet/iron4")
      ),
    ];

  #endregion

  /// <summary>Three layers of the 3x3 ring with the shaft left open, y up from the door's sill, the door cell
  /// at the east of the first, and two full layers of the chimney; 41 fillers and the principal.</summary>
  internal static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Origin(-2, -1)
        .Layer(
          0,
          """
          # # #
          # . 0
          # # #
          """
        )
        .Layer(
          1,
          """
          # # #
          # . #
          # # #
          """
        )
        .Layer(
          2,
          """
          # # #
          # . #
          # # #
          """
        )
        .Layer(
          3,
          """
          # # #
          # # #
          # # #
          """
        )
        .Layer(
          4,
          """
          # # #
          # # #
          # # #
          """
        )
    );

  /// <inheritdoc/>
  protected override string HearthPath => "furnace-cupolahearth";

  /// <inheritdoc/>
  protected override Vec3i HearthToTop => new(1, 5, 0);

  /// <inheritdoc/>
  protected override BlockFacing DrawnDoorFace => BlockFacing.EAST;

  /// <inheritdoc/>
  protected override string DoorHandbookKey =>
    "iiex:handbook-control-cupolatop-door";

  #region Frame

  /// <inheritdoc/>
  protected internal override (string Key, string Code)? OldBrick =>
    ("brick1", "game:burnedbrick-fire");

  /// <inheritdoc/>
  internal override LiningFurnace Lining =>
    LiningFurnace.CupolaTops[StructureAngle / 90];

  private const string BareLining = "BareY5";
  private const string LinedLining = "LinedY5";

  // The groups a course draws over its stage for the iron on it, by courses above the principal.
  private static readonly string[][] HoopedGroups =
  [
    ["RoundY5", "Y5Hoops"],
    ["RoundY6", "Y6Hoops"],
    ["TaperY7", "TaperHoopsY7"],
    ["TaperY8", "TaperHoopsY8", "TaperFoot", "RoundHead"],
  ];

  private static readonly string[][] BandedGroups =
  [
    ["BandY5"],
    ["BandY6"],
    ["BandY7"],
    ["BandY8"],
  ];

  // The brick each course stands in without hoops, by courses above the principal.
  private static readonly string[][] PlainGroups =
  [
    ["SquareY5"],
    ["SquareY6"],
    ["SquareY7", "StepsY7"],
    ["SquareY8", "HeadY9", SquareHead],
  ];

  // The brick of the chimney a part does not draw while it lacks the chimney's cells.
  private static readonly string[] FurtherBrick =
  [
    "StepsY7",
    "HeadY9",
    SquareHead,
  ];

  /// <inheritdoc/>
  protected internal override IReadOnlyList<FillerCell> FurtherCells(
    BlockEntityTunnelDoor part
  ) {
    BlockPos head = ExOrientation.GlobalPos(part.Pos, -1, 4, 0, StructureAngle);
    return
    [
      .. FootprintCells(part.Pos)
        .Where(c => c.Pos.Y >= part.Pos.Y + 3 && !c.Pos.Equals(head)),
    ];
  }

  /// <summary>Without <see cref="FurtherCells"/> while the part stands in its old form.</summary>
  protected override List<FillerCell> ReservedCells(
    IWorldAccessor world,
    BlockPos pos
  ) {
    List<FillerCell> cells = base.ReservedCells(world, pos);
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityTunnelDoor {
        IsGrown: false
      } part
    ) {
      HashSet<BlockPos> owed = [.. FurtherCells(part).Select(c => c.Pos)];
      cells.RemoveAll(c => owed.Contains(c.Pos));
    }
    return cells;
  }

  // By courses above the principal: the ring's courses under the chimney, then the chimney's two.
  private const int BodyCourses = 2;
  private const int IroningCourses = 4;

  /// <inheritdoc/>
  protected internal override IReadOnlyList<BlockPos> CourseCells(
    BlockPos principal,
    BlockPos cell
  ) {
    int course = cell.Y - principal.Y;
    if (course is < 0 or >= IroningCourses)
      return [];
    List<BlockPos> cells = course == 0 ? [principal.Copy()] : [];
    foreach (FillerCellSpec c in Footprint)
      if (c.Y == course)
        cells.Add(
          ExOrientation.GlobalPos(principal, c.X, c.Y, c.Z, StructureAngle)
        );
    return cells;
  }

  /// <inheritdoc/>
  protected internal override CourseAnswer Takes(
    BlockEntityTunnelDoor part,
    BlockPos cell,
    CourseIron iron
  ) {
    if (CourseCells(part.Pos, cell).Count == 0)
      return new(
        iron is CourseIron.Hoop or CourseIron.ThinHoop
          ? ItemHoop.NothingToHoopCode
          : ItemBand.NothingToBandCode
      );
    BlockPos hearth = ExOrientation
      .GlobalPos(part.Pos, -1, 0, 0, StructureAngle)
      .DownCopy(HearthToTop.Y);
    int course = cell.Y - part.Pos.Y;
    if (course < BodyCourses)
      return new(
        CupolaCourse.PartRefusal(
          part.Api.World.BlockAccessor,
          hearth,
          part.IsConstructed,
          part.IronAt(cell),
          iron
        )
      );
    if (
      CupolaCourse.ChimneyRefusal(
        part.Api.World.BlockAccessor,
        hearth,
        part.IsConstructed,
        part.IronAt(cell),
        iron,
        course > BodyCourses && part.IronAt(cell.DownCopy()) == CourseIron.None
      ) is { } refused
    )
      return new(refused);
    if (!Hooped(iron))
      return new(null);
    (int bricks, int mortar) = TaperCost(course);
    return new(
      null,
      part.GetBehavior<ExRightClickConstructable>()
        ?.StoredVariant(PartBrick.Key),
      bricks,
      mortar
    );
  }

  private static (int Bricks, int Mortar) TaperCost(int course) =>
    course == BodyCourses ? CupolaTopLayout.HoopedY7 : CupolaTopLayout.HoopedY8;

  /// <inheritdoc/>
  /// <remarks>The upper chimney course keeps its iron under the cap or a further course, the lower one under an
  /// ironed upper course.</remarks>
  protected internal override string? KeepsIron(
    BlockEntityTunnelDoor part,
    BlockPos cell
  ) =>
    (cell.Y - part.Pos.Y) switch {
      IroningCourses - 1 when part.IsCapped || part.ChimneyCourses > 0 =>
        "iiex-cupola-capfirst",
      BodyCourses when part.IronAt(cell.UpCopy()) != CourseIron.None =>
        "iiex-cupola-ironabove",
      _ => null,
    };

  /// <inheritdoc/>
  /// <remarks>A hooped chimney course gives back its taper's brick, in the kind paid, and its mortar; a banded one
  /// nothing. One hooped with no brick recorded is a converted part's and gives back the brick its third or fourth
  /// course stored.</remarks>
  protected internal override IReadOnlyList<(string Code, int Count)> Returns(
    BlockEntityTunnelDoor part,
    BlockPos cell
  ) {
    int course = cell.Y - part.Pos.Y;
    if (course < BodyCourses || !Hooped(part.IronAt(cell)))
      return [];
    string? brick =
      part.PaidBrick(course)
      ?? part.GetBehavior<ExRightClickConstructable>()
        ?.StoredVariant($"brick{course + 1}");
    if (string.IsNullOrEmpty(brick))
      return [];
    (int bricks, int mortar) = TaperCost(course);
    return [(brick, bricks), (PartIronClick.MortarCode, mortar)];
  }

  /// <inheritdoc/>
  protected internal override CourseIron IronReturns(int course, bool hooped) =>
    course switch {
      0 or 1 => hooped ? CourseIron.Hoop : CourseIron.Band,
      2 or 3 => hooped ? CourseIron.ThinHoop : CourseIron.SmallBand,
      _ => CourseIron.None,
    };

  private static bool Hooped(CourseIron iron) =>
    iron is CourseIron.Hoop or CourseIron.ThinHoop;

  /// <inheritdoc/>
  /// <remarks>The ids are a place and a form of it: <c>y7</c> or <c>y8</c>, the chimney's lower and upper course,
  /// <c>bare</c>, <c>hooped</c> or <c>banded</c>; <c>y9</c>, the head's place, <c>bare</c> or <c>hooped</c> under
  /// the head, <c>raised</c> or <c>raisedhooped</c> under a further course, and <c>old</c> on an ironed part that
  /// is not <see cref="BlockEntityTunnelDoor.IsGrown"/>. Shown for the form that stands, Hidden for the
  /// others.</remarks>
  protected internal override ControlState? CourseState(
    BlockEntityTunnelDoor part,
    string controlId
  ) {
    string? form =
      controlId.StartsWith("y7") ? Finish(part.IronAt(part.Pos.UpCopy(2)))
      : controlId.StartsWith("y8") ? Finish(HeadIron(part))
      : controlId.StartsWith("y9") ? HeadForm(part)
      : null;
    return form == null ? null
      : controlId[2..] == form ? ControlState.Shown
      : ControlState.Hidden;
  }

  private static string Finish(CourseIron iron) =>
    iron == CourseIron.None ? "bare"
    : Hooped(iron) ? "hooped"
    : "banded";

  // Empty for an old part's bare head, which draws nothing in the head's place.
  private static string HeadForm(BlockEntityTunnelDoor part) {
    CourseIron iron = HeadIron(part);
    if (!part.IsGrown)
      return iron == CourseIron.None ? "" : "old";
    return part.ChimneyCourses > 0
      ? Hooped(iron)
        ? "raisedhooped"
        : "raised"
      : Hooped(iron)
        ? "hooped"
        : "bare";
  }

  /// <inheritdoc/>
  protected internal override string[] HiddenGroups(
    BlockEntityTunnelDoor part
  ) =>
    [
      .. Enumerable
        .Range(0, PlainGroups.Length)
        .SelectMany(k => HiddenBrick(part, k)),
      .. part.IsLined(0) ? [BareLining] : Array.Empty<string>(),
    ];

  // A lifted head is drawn over the further courses, see DrawnGroups.
  private static IEnumerable<string> HiddenBrick(
    BlockEntityTunnelDoor part,
    int course
  ) {
    CourseIron iron = part.IronAt(part.Pos.UpCopy(course));
    return PlainGroups[course]
      .Where(group =>
        Hooped(iron)
        || group == SquareHead && part.ChimneyCourses > 0
        || iron == CourseIron.None
          && !part.IsGrown
          && FurtherBrick.Contains(group)
      );
  }

  /// <summary>The shape's groups <paramref name="part"/> draws for the irons on its courses.</summary>
  internal string[] IronGroups(BlockEntityTunnelDoor part) =>
    [
      .. Enumerable
        .Range(0, HoopedGroups.Length)
        .SelectMany(k =>
        {
          CourseIron iron = part.IronAt(part.Pos.UpCopy(k));
          return iron == CourseIron.None ? []
            : Hooped(iron) ? HoopedGroups[k]
            : BandedGroups[k];
        }),
    ];

  /// <inheritdoc/>
  /// <remarks>Nine cells a course, the middle one with no boxes, and nine for the cap.</remarks>
  protected internal override IReadOnlyList<FillerCell> StackCells(
    BlockEntityTunnelDoor part,
    int courses,
    bool capped
  ) {
    float bore = Hooped(HeadIron(part)) ? 0f : 2f;
    List<FillerCell> cells = [];
    for (int i = 0; i < courses; i++)
      for (int x = -1; x <= 1; x++)
        for (int z = -1; z <= 1; z++)
          cells.Add(
            At(
              x,
              i,
              z,
              [
                .. (i == courses - 1 ? HeadWalls : CourseWalls).SelectMany(w =>
              Walls(x, z, w.Low, w.High, w.Out, bore)
            ),
              ]
            )
          );
    if (capped)
      cells.AddRange(
        from x in new[] { -1, 1, 0 }
        from z in new[] { -1, 1, 0 }
        select At(x, courses, z, HatBoxes(x, z))
      );
    return cells;

    FillerCell At(int x, int above, int z, Cuboidf[] boxes) =>
      new(
        ExOrientation.GlobalPos(part.Pos, x - 1, 5 + above, z, StructureAngle),
        false,
        ExOrientation.RotateBoxes(boxes, StructureAngle)
      );
  }

  // The brick of a further course's cells in voxels: how far out of the shaft cell's faces it stands between two
  // heights. The topmost course carries the head.
  private static readonly (float Low, float High, float Out)[] CourseWalls =
  [
    (0, 16, 6),
  ];

  private static readonly (float Low, float High, float Out)[] HeadWalls =
  [
    (0, 8, 6),
    (8, 12, 7),
    (12, 16, 8),
  ];

  // The four walls of a square ring round the shaft cell, cut to the cell x, z from it. `reach` and `bore` are
  // voxels out of the shaft cell's faces.
  private static IEnumerable<Cuboidf> Walls(
    int x,
    int z,
    float low,
    float high,
    float reach,
    float bore
  ) {
    (float X1, float Z1, float X2, float Z2)[] walls =
    [
      (-reach, -reach, 16 + reach, -bore),
      (-reach, 16 + bore, 16 + reach, 16 + reach),
      (-reach, -bore, -bore, 16 + bore),
      (16 + bore, -bore, 16 + reach, 16 + bore),
    ];
    foreach (var wall in walls)
      if (Cut(x, z, low, high, wall.X1, wall.Z1, wall.X2, wall.Z2) is { } box)
        yield return box;
  }

  // The part of a box, in voxels from the shaft cell's corner, that lies in the cell x, z from it; null for none.
  private static Cuboidf? Cut(
    int x,
    int z,
    float low,
    float high,
    float fromX,
    float fromZ,
    float toX,
    float toZ
  ) {
    float x1 = Math.Max(fromX - x * 16, 0);
    float z1 = Math.Max(fromZ - z * 16, 0);
    float x2 = Math.Min(toX - x * 16, 16);
    float z2 = Math.Min(toZ - z * 16, 16);
    return x1 < x2 && z1 < z2
      ? new Cuboidf(x1 / 16, low / 16, z1 / 16, x2 / 16, high / 16, z2 / 16)
      : null;
  }

  // The hat's slope in three steps, in voxels over its feet and out of the shaft cell's faces.
  private static readonly (float Low, float High, float Out)[] HatSteps =
  [
    (6, 8, 9),
    (8, 10.5f, 3.5f),
    (10.5f, 13, -2.5f),
  ];

  // The hat's four legs from its feet to its brim, in voxels from the shaft cell's corner.
  private static readonly (float X1, float Z1, float X2, float Z2)[] HatLegs =
  [
    (6.5f, 21, 9.5f, 22),
    (6.5f, -6, 9.5f, -5),
    (21, 6.5f, 22, 9.5f),
    (-6, 6.5f, -5, 9.5f),
  ];

  private static Cuboidf[] HatBoxes(int x, int z) =>
    [
      .. HatSteps
        .Select(s =>
          Cut(x, z, s.Low, s.High, -s.Out, -s.Out, 16 + s.Out, 16 + s.Out)
        )
        .Concat(
          HatLegs.Select(l =>
            Cut(x, z, 0, HatSteps[0].Low, l.X1, l.Z1, l.X2, l.Z2)
          )
        )
        .OfType<Cuboidf>(),
    ];

  /// <inheritdoc/>
  protected internal override CourseAnswer TakesCourse(
    BlockEntityTunnelDoor part,
    CourseIron iron,
    IPlayer? player
  ) {
    CourseIron worn = HeadIron(part);
    if (worn == CourseIron.None)
      return new("iiex-cupola-capbind");
    if (iron != worn)
      return new(
        Hooped(worn) ? "iiex-cupola-coursehooped" : "iiex-cupola-coursebanded"
      );
    if (part.ChimneyCourses >= CupolaTopLayout.MostCourses)
      return new("iiex-cupola-coursefull");
    if (
      StructureFillers
        .ClaimedCells(part.Api.World, part.CourseToLay, player)
        .Count > 0
    )
      return new(CellClaims.Code);
    if (!part.HasCourseRoom)
      return new(BlockEntityTunnelDoor.CapBlockedCode);
    (int bricks, int mortar) = CourseCost(worn);
    return new(null, Brick(part), bricks, mortar);
  }

  /// <inheritdoc/>
  protected internal override IReadOnlyList<(
    string Code,
    int Count
  )> CourseReturns(BlockEntityTunnelDoor part) {
    CourseIron worn = HeadIron(part);
    if (CourseIrons.ItemCode(worn) is not { } iron)
      return [];
    (int bricks, int mortar) = CourseCost(worn);
    return Brick(part) is { } brick
      ? [(brick, bricks), (PartIronClick.MortarCode, mortar), (iron, 1)]
      : [(iron, 1)];
  }

  // The upper drawn course, whose iron every further course repeats.
  private static CourseIron HeadIron(BlockEntityTunnelDoor part) =>
    part.IronAt(part.Pos.UpCopy(IroningCourses - 1));

  private static (int Bricks, int Mortar) CourseCost(CourseIron worn) =>
    Hooped(worn) ? CupolaTopLayout.HoopedCourse : CupolaTopLayout.BandedCourse;

  private static string? Brick(BlockEntityTunnelDoor part) =>
    part.GetBehavior<ExRightClickConstructable>()?.StoredVariant(PartBrick.Key);

  /// <inheritdoc/>
  protected internal override bool IsHead(
    BlockEntityTunnelDoor part,
    BlockPos cell
  ) => cell.Y - part.Pos.Y >= IroningCourses;

  /// <inheritdoc/>
  protected internal override string? CapCode =>
    $"{Code.Domain}:{CupolaHatDefinitions.HatCode}";

  private const string SquareHead = "SquareHead";

  // The head's group, and the group of a further course under it.
  private static readonly (string Head, string Course)[] CourseGroups =
  [
    ("RoundHead", "RoundCourse"),
    (SquareHead, "SquareCourse"),
  ];

  /// <summary>The shape's groups <paramref name="part"/> draws beyond its stages, each with the blocks it is lifted
  /// from its place in the drawing: the lining, the irons', the further courses' and the head over them.</summary>
  internal IReadOnlyList<(string Group, int Lift)> DrawnGroups(
    BlockEntityTunnelDoor part
  ) {
    int courses = part.ChimneyCourses;
    List<(string, int)> drawn = part.IsLined(0) ? [(LinedLining, 0)] : [];
    bool liftsSquare = courses > 0 && !Hooped(HeadIron(part));
    foreach (
      string group in IronGroups(part).Concat(liftsSquare ? [SquareHead] : [])
    ) {
      string? course = CourseGroups.FirstOrDefault(g => g.Head == group).Course;
      if (course != null)
        for (int i = 0; i < courses; i++)
          drawn.Add((course, i));
      drawn.Add((group, course == null ? 0 : courses));
    }
    return drawn;
  }

  /// <inheritdoc/>
  protected internal override MeshData? ExtraMesh(
    BlockEntityTunnelDoor part,
    ITesselatorAPI tesselator
  ) {
    IReadOnlyList<(string Group, int Lift)> groups = DrawnGroups(part);
    bool capped = part.CapStands;
    int courses = part.ChimneyCourses;
    if (
      (groups.Count == 0 && !capped)
      || part.Api is not ICoreClientAPI capi
      || part.GetBehavior<ExRightClickConstructable>() is not { } construction
    )
      return null;

    ITexPositionSource source = construction.PaidTextureSource(
      tesselator,
      out string paidKey
    );
    return ExMeshCache.GetOrCreate(
      capi,
      this,
      $"irons|{string.Join(",", groups)}|{(capped ? courses : -1)}|{paidKey}",
      () => {
        AssetLocation own = ExMeshCache.ShapePathOf(this);
        MeshData? mesh = null;
        string[] still =
        [
          .. groups.Where(g => g.Lift == 0).Select(g => g.Group),
        ];
        if (still.Length > 0)
          Add(Draw(own, still, false), 0, 0);
        foreach ((string group, int lift) in groups.Where(g => g.Lift > 0))
          Add(
            Draw(
              own,
              [group],
              lift % 2 != 0 && CourseGroups.Any(g => g.Course == group)
            ),
            lift,
            0
          );
        // Over the stack, one cell north of the principal in the shape's frame.
        if (capped)
          Add(
            Draw(
              new AssetLocation(
                Code.Domain,
                $"shapes/furnace/{CupolaHatDefinitions.HatCode}.json"
              ),
              null,
              false
            ),
            5 + courses,
            -1
          );
        ExMesh.RotateByShape(mesh, this);
        return mesh;

        void Add(MeshData? drawn, int up, int south) {
          drawn?.Translate(0f, up, south);
          if (mesh == null)
            mesh = drawn;
          else if (drawn != null)
            mesh.AddMeshData(drawn);
        }
      }
    );

    MeshData? Draw(AssetLocation path, string[]? names, bool shifted) {
      if (ExMeshCache.LoadShape(capi, path) is not { } shape)
        return null;
      Shape drawn =
        names == null ? shape : ExShapeElements.Pruned(shape, names);
      if (shifted)
        ShiftUv(drawn.Elements);
      tesselator.TesselateShape(
        "block shape",
        drawn,
        out MeshData mesh,
        source
      );
      return mesh;
    }
  }

  // Half the texture's height, two brick courses, so the bond runs on.
  private const float UvShift = 8f;

  // Moves the side faces up or down the texture where they stay on it. A cloned shape shares its faces with the
  // cached one, so each is replaced and none written to.
  private static void ShiftUv(ShapeElement[]? elements) {
    foreach (ShapeElement element in elements ?? []) {
      ShapeElementFace[] faces = element.FacesResolved ?? [];
      for (int i = 0; i < Math.Min(faces.Length, 4); i++) {
        if (faces[i] is not { Uv: { Length: 4 } uv } face)
          continue;
        float shift =
          Math.Max(uv[1], uv[3]) + UvShift <= 16f ? UvShift
          : Math.Min(uv[1], uv[3]) >= UvShift ? -UvShift
          : 0f;
        faces[i] = new ShapeElementFace {
          Texture = face.Texture,
          Uv = [uv[0], uv[1] + shift, uv[2], uv[3] + shift],
          Rotation = face.Rotation,
          Glow = face.Glow,
          Enabled = face.Enabled,
          ReflectiveMode = face.ReflectiveMode,
        };
      }
      ShiftUv(element.Children);
    }
  }

  #endregion
}
