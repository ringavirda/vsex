using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.Forgings;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>The cold blast furnace's top part: two brick courses round the shaft with the lever and tally board
/// on the second, a stepped chimney stack of three more over the throat, and the charging door in the ring's west
/// face, in one kind of common brick, built in five stages. The shutter and the tally board work only once the part
/// is built; the frame takes the charge. A built part takes a band on each of its two door courses and a small band
/// on each of the three of the chimney.</summary>
[BlockRegister]
public partial class BlockColdBlastTop
  : BlockShaftTop,
    IExBlockDefProvider,
    IFinishedLook {
  #region Code-first definition

  // The stage names by number of the alpha, whose trees saved no name.
  private static readonly string[] NumberedStages =
  [
    "frame",
    "first-course",
    "second-course",
    "third-course",
    "bands",
    "shutter",
  ];

  private static ConstructionStage Course(
    ConstructionStage s,
    string domain,
    int bricks
  ) =>
    s.RequireCommon(domain, bricks)
      .Require(
        "game:mortar",
        ColdBlastTopLayout.CourseMortar,
        $"{domain}:rcc-ingredient-mortar"
      )
      .Tool(StageTools.Trowel);

  /// <summary>The cold blast top blocktype, <c>side</c> the four horizontal orientations.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      PartBrick
        .Textures(DoorBlock<BlockColdBlastTop>(domain, "furnace/coldblasttop"))
        .Material(EnumBlockMaterial.Brick)
        .MaxStackSize(1)
        .HiddenInHand()
        .Behavior("MultiblockStructure")
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .NoDrops()
        .Construction(c =>
          c.PaidTexture("common", $"{PartBrick.Key}-{{{PartBrick.Key}}}")
            .Stage("frame", _ => { })
            .Stage(
              "first-course",
              s =>
                Course(s, domain, ColdBlastTopLayout.FirstCourseBrick)
                  .RequireIronPlate(domain, 1)
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(4),
                    $"{domain}:rcc-ingredient-bolt"
                  )
            )
            .Stage(
              "second-course",
              s =>
                Course(s, domain, ColdBlastTopLayout.SecondCourseBrick)
                  .RequirePlanks(domain, 1)
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(12),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                    1,
                    $"{domain}:rcc-ingredient-lever"
                  )
            )
            .Stage(
              "third-course",
              s => Course(s, domain, ColdBlastTopLayout.ThirdCourseBrick)
            )
            .Stage(
              "door-shutter",
              s =>
                s.RequireChains(domain, 1)
                  .RequireIronPlate(domain, 1)
                  .Tool(StageTools.Hammer)
            )
            .Numbered(NumberedStages)
            .Gone("bands", "third-course", g => g.Mark("bands", 31))
            .Gone("shutter", "door-shutter", g => g.Mark("bands", 31))
        )
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "coldblasttop")
        .SideVariant()
        .Attribute("placed", new { front = "west", worked = true })
        .ShapeByTypePerOrientation("iiex:furnace/coldblasttop", 270)
        .ShapeSelectiveElements(ColdBlastTopLayout.StageGroups[0] + "/*")
        .CreativeCommon("*-n")
        .HandbookPage("iiex-blastfurnace")
        .Layout("iiex:furnace/coldblasttop")
        .FillerOffsets(
          Footprint.Derive(
            ColdBlastFurnaceLayout.Draw,
            "iiex:furnace-coldblasttop",
            ColdBlastFurnaceLayout.Parts
          )
        )
        .MultiblockLayout(ColdBlastFurnaceLayout.Draw)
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
        .SolidNonOpaque(),
    ];

  #endregion

  /// <summary>Three layers of the 3x3 ring with the shaft left open and two full layers of the chimney, y up from
  /// the door's sill, the door cell at the west of the first; 41 fillers and the principal.</summary>
  internal static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Origin(0, -1)
        .Layer(
          0,
          """
          # # #
          0 . #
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
  public string[] FinishedElements =>
    [.. ColdBlastTopLayout.StageGroups.Select(group => $"{group}/*")];

  // Layers of the footprint and courses of a top standing without its chimney cells.
  internal const int OldLayers = 3;

  private static readonly string[] OldGroups = ["OldY12Brick", "OldY12Band"];

  private static readonly string[] GrownGroups =
  [
    "Y12Steps",
    "Y13Stack",
    "Y14Head",
    .. ColdBlastTopLayout.BandGroups.Skip(OldLayers - 1),
  ];

  /// <summary>Without the chimney cells while the part stands in its old form, its third course in full
  /// boxes.</summary>
  protected override List<FillerCell> ReservedCells(
    IWorldAccessor world,
    BlockPos pos
  ) {
    List<FillerCell> cells = base.ReservedCells(world, pos);
    if (
      world.BlockAccessor.GetBlockEntity(pos)
      is not BlockEntityTunnelDoor { IsGrown: false }
    )
      return cells;
    return
    [
      .. cells
        .Where(c => c.Pos.Y < pos.Y + OldLayers)
        .Select(c =>
          c.Pos.Y == pos.Y + OldLayers - 1
            ? c with
            {
              CollisionBoxes = [new Cuboidf(0, 0, 0, 1, 1, 1)],
            }
            : c
        ),
    ];
  }

  /// <inheritdoc/>
  protected internal override IReadOnlyList<FillerCell> FurtherCells(
    BlockEntityTunnelDoor part
  ) =>
    [.. FootprintCells(part.Pos).Where(c => c.Pos.Y >= part.Pos.Y + OldLayers)];

  /// <inheritdoc/>
  protected internal override (string Key, string Code)? OldBrick =>
    ("fire1", "game:burnedbrick-fire");

  /// <summary>Refusal of a band on a part with stages left to build, resolved through <c>placefailure-</c>.</summary>
  internal const string UnbuiltCode = "iiex-bandunbuilt";

  /// <summary>Refusal of a band on a course that has one, resolved through <c>placefailure-</c>.</summary>
  internal const string BandedCode = "iiex-bandalready";

  /// <summary>Refusal of the small band or a hoop on a door course, resolved through <c>placefailure-</c>.</summary>
  internal const string WantsBandCode = "iiex-courseband";

  /// <summary>Refusal of the wide band or a hoop on a chimney course, resolved through <c>placefailure-</c>.</summary>
  internal const string WantsSmallCode = "iiex-coursesmallband";

  private static CourseIron IronOf(int course) =>
    course < ColdBlastTopLayout.WideCourses
      ? CourseIron.Band
      : CourseIron.SmallBand;

  /// <inheritdoc/>
  protected internal override IReadOnlyList<BlockPos> CourseCells(
    BlockPos principal,
    BlockPos cell
  ) {
    int course = cell.Y - principal.Y;
    if (course is < 0 or >= ColdBlastTopLayout.Courses)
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
    int course = cell.Y - part.Pos.Y;
    if (
      iron == CourseIron.None
      || course is < 0 or >= ColdBlastTopLayout.Courses
    )
      return new(ItemBand.NothingToBandCode);
    if (!part.IsConstructed)
      return new(UnbuiltCode);
    if ((part.BandMask & (1 << course)) != 0)
      return new(BandedCode);
    CourseIron wanted = IronOf(course);
    if (iron != wanted)
      return new(wanted == CourseIron.Band ? WantsBandCode : WantsSmallCode);
    return new(null);
  }

  /// <inheritdoc/>
  protected internal override CourseIron IronReturns(int course, bool hooped) =>
    hooped || course is < 0 or >= ColdBlastTopLayout.Courses
      ? CourseIron.None
      : IronOf(course);

  /// <inheritdoc/>
  protected internal override string[] HiddenGroups(
    BlockEntityTunnelDoor part
  ) =>
    [
      .. part.IsGrown ? OldGroups : GrownGroups,
      .. Enumerable
        .Range(0, ColdBlastTopLayout.Courses)
        .Where(i => (part.BandMask & (1 << i)) == 0)
        .Select(i => ColdBlastTopLayout.BandGroups[i]),
      .. !part.IsGrown && (part.BandMask & (1 << (OldLayers - 1))) == 0
        ? ["OldY12Band"]
        : System.Array.Empty<string>(),
    ];

  /// <summary>How many courses of a door and of the chimney carry no band.</summary>
  /// <param name="part">The part's entity; one in its old form has no course above the third.</param>
  internal static (int Wide, int Small) Bare(BlockEntityTunnelDoor part) {
    int mask = part.BandMask;
    int[] bare =
    [
      .. Enumerable
        .Range(0, CoursesOf(part))
        .Where(i => (mask & (1 << i)) == 0),
    ];
    int wide = bare.Count(i => i < ColdBlastTopLayout.WideCourses);
    return (wide, bare.Length - wide);
  }

  /// <summary>The brick courses <paramref name="part"/> stands in, door and chimney.</summary>
  internal static int CoursesOf(BlockEntityTunnelDoor part) =>
    part.IsGrown ? ColdBlastTopLayout.Courses : OldLayers;

  /// <inheritdoc/>
  protected internal override string? IronInfo(BlockEntityTunnelDoor part) =>
    Bare(part) is var (wide, small) && wide + small > 0
      ? Lang.Get(IiexLang.TunneldoorBare, wide, small)
      : null;

  /// <inheritdoc/>
  protected override string HearthPath => "furnace-coldblasthearth";

  /// <inheritdoc/>
  protected override Vec3i HearthToTop => new(-1, 10, 0);

  /// <inheritdoc/>
  protected override BlockFacing DrawnDoorFace => BlockFacing.WEST;

  /// <inheritdoc/>
  protected override string DoorHandbookKey =>
    "iiex:handbook-control-coldblasttop-door";
}
