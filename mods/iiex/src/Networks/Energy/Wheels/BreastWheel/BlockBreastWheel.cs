using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Recipes;
using IronIndustryExpanded.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;

/// <summary>
/// The breast wheel in its two sizes: a megablock in a race bed, its core the principal, a part laid a stage.
/// A filler on the gear-side wall hosts the pinion shaft's end on the <c>"mpshaft"</c> run. The <c>type</c> variant
/// picks one of two hands, mirrored along the axle, the mirrored one with gear side and port on the far wall.
/// </summary>
[BlockRegister]
public partial class BlockBreastWheel
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    IClickPipelineHost,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    HiddenLips(this, world) ?? [];

  private const string DrawnType = "breastwheel";

  private const string MirrorType = "breastwheelmirror";

  private const string FirstCourseStage = "course-1";

  /// <summary>Iron rods each centre stage of the normal wheel pays, whatever arms and braces the stage draws.</summary>
  public const int NormalCentreRods = 4;

  /// <summary>A size's footprint and bill counts. Along runs from the drawn hand's gear-side wall (-1) to its far wall,
  /// across from the tail-race side to the breast, rows from the tail race up; the port is a gear-side wall cell, on
  /// the far wall of a mirrored wheel.</summary>
  private readonly record struct Wheel(
    string Name,
    string Asset,
    int FarWall,
    int CoreAlong,
    int AcrossMin,
    int AcrossMax,
    int Rows,
    int PortAcross,
    int PortRow,
    int PentroughRow,
    int Bricks,
    int Mortar,
    int AxleShafts,
    int Rods,
    int RingShrouds,
    int ShroudBolts,
    int Plates,
    int PentroughPlates,
    int Beams,
    int SluiceRods,
    int[] MasonryVolumes
  ) {
    public int Courses => MasonryVolumes.Length - 1;

    /// <summary>Wheel turns in one cycle of the <c>turn</c> clip: its frames over 30 a second.</summary>
    public int TurnsPerCycle => Name == "large" ? 5 : 1;

    public int ZMin => -1 - CoreAlong;

    public int ZMax => FarWall - CoreAlong;

    public bool Mirrored { get; init; }

    public Vec3i Port => new(PortAcross, PortRow, Mirrored ? ZMax : ZMin);

    public string PortFace => Mirrored ? "south" : "north";
  }

  private static readonly Wheel Normal = new(
    "normal",
    "breastwheel",
    1,
    0,
    -2,
    3,
    6,
    1,
    2,
    3,
    60,
    16,
    3,
    30,
    12,
    24,
    4,
    2,
    3,
    1,
    [16000, 56909, 53417, 47574]
  );

  private static readonly Wheel Large = new(
    "large",
    "breastwheellarge",
    3,
    1,
    -3,
    4,
    8,
    2,
    3,
    5,
    126,
    29,
    5,
    48,
    16,
    32,
    20,
    6,
    7,
    2,
    [67200, 92872, 96142, 83825, 73422, 17920]
  );

  /// <summary>The id of the handwheel's box, which works the sluice.</summary>
  public const string SluiceControl = "sluice";

  /// <summary>The id of the box that reads the pentrough's water.</summary>
  public const string PentroughControl = "pentrough";

  /// <summary>The id of the box that reads the wheel.</summary>
  public const string WheelControl = "wheel";

  /// <summary>The id of the box that reads the port's shaft.</summary>
  public const string PortControl = "port";

  #region Code-first definition

  /// <summary>Splits <paramref name="total"/> over the masonry stages by the volume each lays, the bed first: each
  /// course stage takes its rounded share and at least 1, the bed the remainder.</summary>
  private static int[] Apportion(int total, int[] volumes) {
    double sum = volumes.Sum(v => (double)v);
    int[] shares = new int[volumes.Length];
    for (int i = 1; i < shares.Length; i++)
      shares[i] = Math.Max(1, (int)Math.Round(total * volumes[i] / sum));
    shares[0] = total - shares.Skip(1).Sum();
    return shares;
  }

  // The pinion shaft's end on the "mpshaft" run, facing out of the gear-side wall.
  private static FillerBehaviorSpec PortMember(Wheel w) =>
    FillerBehaviorSpec.Of<BEBehaviorBreastWheelPort>(
      w.PortFace,
      new { networkType = "mpshaft" }
    );

  /// <summary>The bricks and mortar of the bed stage of the wheel of <paramref name="size"/>, which its bench recipe pays.</summary>
  /// <param name="size">"normal" or "large".</param>
  internal static (int Bricks, int Mortar) BedBill(string size) {
    Wheel w = size == "large" ? Large : Normal;
    return (
      Apportion(w.Bricks, w.MasonryVolumes)[0],
      Apportion(w.Mortar, w.MasonryVolumes)[0]
    );
  }

  /// <summary>Whether the pinion shaft's port on the gear-side wall of <paramref name="block"/> shows its
  /// <c>LipN</c> half: the world face it turns to is the N face of a main shaft along that axis.</summary>
  /// <param name="block">A breast wheel blocktype of either hand, read for its hand and shape rotation.</param>
  /// <param name="world">The world the main shaft blocktypes of the block's domain are registered in.</param>
  /// <returns>True for <c>LipN</c>, false for <c>LipS</c>; null when no main shaft blocktype along that axis is
  /// registered.</returns>
  internal static bool? PortShowsLipN(Block block, IWorldAccessor world) {
    // NorthFace is where the drawing's south face turns to; the drawn hand's port is opposite it.
    BlockFacing face = ShaftEnds.NorthFace(block);
    if (block.Variant?["type"] != MirrorType)
      face = face.Opposite;
    Block? shaft = world.GetBlock(
      new AssetLocation(
        block.Code.Domain,
        "mpenergy-shaft-main-" + (face.Axis == EnumAxis.X ? "we" : "ns")
      )
    );
    return shaft == null ? null : face == ShaftEnds.NorthFace(shaft);
  }

  /// <summary>The lip group the port of <paramref name="block"/> hides, as <see cref="PortShowsLipN"/> picks the
  /// half it shows; both wheels name the pinion shaft's port groups alike.</summary>
  /// <param name="block">A breast wheel blocktype.</param>
  /// <param name="world">The world the main shaft blocktypes are registered in.</param>
  /// <returns><c>CouplingNLipN</c> or <c>CouplingNLipS</c>; null when the port's axis has no main shaft blocktype,
  /// which keeps both halves.</returns>
  internal static string[]? HiddenLips(Block block, IWorldAccessor world) =>
    PortShowsLipN(block, world) switch {
      true => ["CouplingNLipS"],
      false => ["CouplingNLipN"],
      null => null,
    };

  /// <summary>The normal and the large breast wheel blocktypes, then their mirrored hands in the same order, each in
  /// seven bricks and four sides. A mirrored hand is in no creative tab and no handbook entry.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      Define(domain, Normal),
      Define(domain, Large),
      Define(domain, Normal with { Mirrored = true }),
      Define(domain, Large with { Mirrored = true }),
    ];

  private static ExBlockDef Define(string domain, Wheel w) {
    bool large = w.Name == "large";
    string suffix = large ? "large" : "";
    string bolt = $"{domain}:{FastenerItemDefinitions.BoltCode}";
    string type = w.Mirrored ? MirrorType : DrawnType;
    string drawing =
      $"{domain}:mpenergy/{w.Asset}{(w.Mirrored ? "-mirror" : "")}";
    ExBlockDef def = ExBlockDef
      .Create(
        domain,
        "mpenergy",
        $"mpenergy/{w.Asset}{(w.Mirrored ? "mirror" : "")}"
      )
      .Class<BlockBreastWheel>()
      .EntityClass<BlockEntityBreastWheel>()
      .Material(EnumBlockMaterial.Metal)
      .MiningTier(0)
      .Resistance(9.5f)
      .MaxStackSize(1)
      .HiddenInHand()
      .NoDrops() // the RCC scatters the construction materials
      .HandbookPage("iiex-powerline")
      .Handbook($"mpenergy-{type}-{w.Name}-*")
      .Behavior(
        "ExSideChoice",
        new {
          key = "type",
          drawn = DrawnType,
          mirror = MirrorType,
          face = "north",
        }
      )
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .VariantGroup("type", type)
      .VariantGroup("size", w.Name)
      .VariantGroup("brick", RecipeIngredients.Bricks)
      .SideVariant()
      .Attribute("placed", new { front = "south", worked = false })
      .ShapeSpunPerOrientation(drawing)
      .ShapeSelectiveElements("Masonry/TailRace/*")
      .Texture(
        "brick",
        "game:block/clay/brick/four/running/cream1",
        "game:block/clay/brick/four/running/{brick}1"
      )
      .Construction(c => {
        int[] bricks = Apportion(w.Bricks, w.MasonryVolumes);
        int[] mortar = Apportion(w.Mortar, w.MasonryVolumes);
        c.Stage(
          "bed",
          s =>
            s.Require(
                "game:burnedbrick-{brick}",
                bricks[0],
                $"{domain}:rcc-ingredient-brick"
              )
              .Require(
                "game:mortar",
                mortar[0],
                $"{domain}:rcc-ingredient-mortar"
              )
        );
        for (int course = 0; course < w.Courses; course++) {
          int n = course;
          c.Stage(
            $"course-{n + 1}",
            s =>
              s.Require(
                  "game:burnedbrick-{brick}",
                  bricks[n + 1],
                  $"{domain}:rcc-ingredient-brick"
                )
                .Require(
                  "game:mortar",
                  mortar[n + 1],
                  $"{domain}:rcc-ingredient-mortar"
                )
                .Tool(StageTools.Trowel)
          );
        }
        c.Stage(
          "soles",
          s =>
            s.Require(
                $"{domain}:castplate-casing",
                3,
                $"{domain}:rcc-ingredient-breastwheelsole"
              )
              .Tool(StageTools.Wrench)
        );
        c.Stage(
          "axle",
          s =>
            s.Require(
                $"{domain}:mpenergy-shaft-main-ns",
                w.AxleShafts,
                $"{domain}:rcc-ingredient-flywheelaxle",
                type: "block"
              )
              .Require(
                $"{domain}:{PlainBearingItemDefinitions.BearingCode}-{PlainBearingItemDefinitions.Plain}",
                2,
                $"{domain}:rcc-ingredient-breastwheelbearing"
              )
              .Require(bolt, BoltBundles.Of(4), $"{domain}:rcc-ingredient-bolt")
              .Tool(StageTools.Wrench)
        );
        foreach (char side in "NS")
          c.Stage(
            side == 'N' ? "centre-north" : "centre-south",
            s =>
              s.Require(
                  $"{domain}:cast-breastwheel-centre",
                  1,
                  $"{domain}:rcc-ingredient-breastwheelcentre"
                )
                .RequireIronRod(domain, large ? w.Rods / 2 : NormalCentreRods)
                .Tool(StageTools.Wrench)
          );
        if (large)
          c.Stage(
            "middle-ring",
            s =>
              s.Require(
                  $"{domain}:cast-breastwheellarge-middlering",
                  8,
                  $"{domain}:rcc-ingredient-breastwheelmiddlering"
                )
                .Tool(StageTools.Wrench)
          );
        c.Stage(
          "shroud-north",
          s =>
            s.Require(
                $"{domain}:{(large ? BreastWheelItemDefinitions.LargeRingShroudCode : BreastWheelItemDefinitions.RingShroudCode)}",
                w.RingShrouds,
                $"{domain}:rcc-ingredient-breastwheelringshroud"
              )
              .Require(
                bolt,
                BoltBundles.Of(w.ShroudBolts / 2),
                $"{domain}:rcc-ingredient-bolt"
              )
              .Tool(StageTools.Wrench)
        );
        c.Stage(
          "shroud-south",
          s =>
            s.Require(
                $"{domain}:cast-breastwheel{suffix}-shroud",
                w.RingShrouds,
                $"{domain}:rcc-ingredient-breastwheelshroud"
              )
              .Require(
                bolt,
                BoltBundles.Of(w.ShroudBolts / 2),
                $"{domain}:rcc-ingredient-bolt"
              )
              .Tool(StageTools.Wrench)
        );
        if (large)
          for (int half = 0; half < 2; half++) {
            int h = half;
            c.Stage(
              $"stays-{h + 1}",
              s =>
                s.RequireIronPlate(domain, w.Plates / 2)
                  .Require(
                    $"{domain}:cast-breastwheellarge-stays",
                    8,
                    $"{domain}:rcc-ingredient-breastwheelstays"
                  )
                  .Tool(StageTools.Hammer)
            );
          }
        else
          c.Stage(
            "sole",
            s => s.RequireIronPlate(domain, w.Plates).Tool(StageTools.Hammer)
          );
        c.Stage(
          "pinion",
          s => {
            s.Require(
                $"{domain}:{SpurGearItemDefinitions.Code}",
                1,
                $"{domain}:rcc-ingredient-breastwheelpinion"
              )
              .Require(
                $"{domain}:mpenergy-shaft-main-ns",
                1,
                $"{domain}:rcc-ingredient-breastwheelpinionshaft",
                type: "block"
              )
              .Require(
                $"{domain}:{PlainBearingItemDefinitions.BearingCode}-{PlainBearingItemDefinitions.Plain}",
                1,
                $"{domain}:rcc-ingredient-breastwheelbearing"
              );
            s.Require(bolt, BoltBundles.Of(2), $"{domain}:rcc-ingredient-bolt")
              .Tool(StageTools.Wrench)
              .OpensPorts();
          }
        );
        if (large)
          c.Stage(
            "pentrough",
            s =>
              s.Require(
                  $"{domain}:castplate-casing",
                  w.PentroughPlates,
                  $"{domain}:rcc-ingredient-breastwheelpentroughplate"
                )
                .Require(
                  $"{domain}:cast-breastwheel{suffix}-beam",
                  w.Beams,
                  $"{domain}:rcc-ingredient-breastwheelbeam"
                )
                .Tool(StageTools.Wrench)
          );
        c.Stage(
          large ? "shuttle-sluice" : "pentrough-sluice",
          s => {
            if (!large)
              s.Require(
                  $"{domain}:castplate-casing",
                  w.PentroughPlates,
                  $"{domain}:rcc-ingredient-breastwheelpentroughplate"
                )
                .Require(
                  $"{domain}:cast-breastwheel{suffix}-beam",
                  w.Beams,
                  $"{domain}:rcc-ingredient-breastwheelbeam"
                );
            s.Require(
                $"{domain}:{(large ? BreastWheelItemDefinitions.LargeShuttleCode : BreastWheelItemDefinitions.ShuttleCode)}",
                1,
                $"{domain}:rcc-ingredient-breastwheelshuttle"
              )
              .Require(
                "game:rod-iron",
                w.SluiceRods,
                $"{domain}:rcc-ingredient-breastwheelsluiceshaft"
              )
              .Require(
                $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                2,
                $"{domain}:rcc-ingredient-breastwheelbush"
              )
              .Require(
                $"{domain}:{PinionItemDefinitions.Code}",
                2,
                $"{domain}:rcc-ingredient-breastwheelrackpinion"
              )
              .Require(
                $"{domain}:{KeyedBossItemDefinitions.HandWheelCode}",
                1,
                $"{domain}:rcc-ingredient-breastwheelhandwheel"
              )
              .Tool(StageTools.Wrench);
          }
        );
      })
      .Layout(drawing)
      .FillerOffsets([
        new FillerCellSpec(
          w.Port.X,
          w.Port.Y,
          w.Port.Z,
          Behaviors: [PortMember(w)]
        ),
      ])
      .LightAbsorption(0)
      // The wheel overhangs its cells; the placed cell must not cull neighbour faces around it.
      .SolidNonOpaque();
    return w.Mirrored
      ? def
      : def.CreativeTab("general", "*-n").CreativeTab("iiex", "*-n");
  }

  #endregion

  /// <summary>Wheel turns in one cycle of the <c>turn</c> clip.</summary>
  public int TurnsPerCycle =>
    (Variant["size"] == "large" ? Large : Normal).TurnsPerCycle;

  /// <summary>The port filler's offset from the principal in the north frame: along the wheel's gear-side wall,
  /// across and up by the size's table.</summary>
  public Vec3i PortOffset => Size.Port;

  /// <summary>The world position of the port filler for a wheel whose principal is at <paramref name="pos"/>,
  /// rotated into the placed orientation.</summary>
  public BlockPos PortCell(BlockPos pos) {
    Vec3i r = ExOrientation.RotateOffset(PortOffset, StructureAngle);
    return pos.AddCopy(r.X, r.Y, r.Z);
  }

  private Wheel Size =>
    (Variant["size"] == "large" ? Large : Normal) with {
      Mirrored = Variant["type"] == MirrorType,
    };

  /// <summary>The row of the pentrough's floor, counted in blocks up from the principal's.</summary>
  internal int PentroughRow => Size.PentroughRow;

  private IEnumerable<BlockPos> Cells(
    BlockPos pos,
    IEnumerable<Vec3i> offsets
  ) =>
    offsets.Select(o => {
      Vec3i r = ExOrientation.RotateOffset(o, StructureAngle);
      return pos.AddCopy(r.X, r.Y, r.Z);
    });

  private IEnumerable<int> Along(Wheel w) =>
    Enumerable.Range(-w.CoreAlong, w.FarWall);

  /// <summary>The cells the pentrough takes its water from for a wheel whose principal is at
  /// <paramref name="pos"/>: against its back face at its row, and on its open top, each across its
  /// breadth.</summary>
  public IReadOnlyList<BlockPos> IntakeCells(BlockPos pos) {
    Wheel w = Size;
    return
    [
      .. Cells(
        pos,
        Along(w).Select(z => new Vec3i(w.AcrossMax + 1, w.PentroughRow, z))
      ),
      .. Cells(
        pos,
        Along(w).Select(z => new Vec3i(w.AcrossMax, w.PentroughRow + 1, z))
      ),
    ];
  }

  /// <summary>The tail race's mouth for a wheel whose principal is at <paramref name="pos"/>: the cells
  /// beyond the wheel's last column at row 0, across its breadth, in order along the axle.</summary>
  public IReadOnlyList<BlockPos> MouthCells(BlockPos pos) {
    Wheel w = Size;
    return
    [
      .. Cells(pos, Along(w).Select(z => new Vec3i(w.AcrossMin - 1, 0, z))),
    ];
  }

  /// <summary>The cell of <see cref="MouthCells"/> that keeps the tail water: the middle one.</summary>
  public BlockPos MouthMiddle(BlockPos pos) {
    IReadOnlyList<BlockPos> mouth = MouthCells(pos);
    return mouth[mouth.Count / 2];
  }

  private readonly ClickPipeline clicks = new ClickPipeline()
    .Controls(new ControlRouter().Verb(SluiceControl, TurnSluice))
    .TakesBlocks();

  /// <summary>Opens the sluice a quarter on a click on the handwheel's box and closes one on a sneak click, once the
  /// wheel is built; the wheel's construction takes every click before.</summary>
  public ClickPipeline Clicks => clicks;

  private static ClickAnswer TurnSluice(StructureClick c) {
    if (Entity(c) is not { IsConstructed: true } wheel)
      return ClickAnswer.Pass;
    if (c.World.Side == EnumAppSide.Server)
      wheel.TurnSluice(c.Shift ? -1 : 1);
    return ClickAnswer.Taken;
  }

  private static BlockEntityBreastWheel? Entity(StructureClick context) =>
    context.World.BlockAccessor.GetBlockEntity(
      context.PrincipalSelection.Position
    ) as BlockEntityBreastWheel;

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    LoadColorMapAnyway = true;
  }

  /// <summary>The handwheel's box of a built wheel shows the click that moves the sluice a notch, open while it is not
  /// full open and close while it is not shut; every other box and an unbuilt wheel show the construction help.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is not BlockEntityBreastWheel { IsConstructed: true } wheel
      || ControlHit.Of(this, wheel, selection).Id != SluiceControl
    )
      return baseHelp;
    var help = new List<WorldInteraction>(baseHelp);
    if (wheel.Notch < BlockEntityBreastWheel.SluiceNotches)
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-breastwheel-open",
          MouseButton = EnumMouseButton.Right,
        }
      );
    if (wheel.Notch > 0)
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-breastwheel-close",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
        }
      );
    return [.. help];
  }

  /// <summary>Every footprint cell is air, water or replaceable by a filler.</summary>
  protected override bool HasRoom(IWorldAccessor world, BlockPos pos) =>
    StructureFillers.CanPlace(
      world,
      ReservedCells(world, pos)
        .Where(cell => !world.BlockAccessor.GetBlock(cell.Pos).IsLiquid())
    );

  /// <summary>The craftable wheel until its first course stands; from then on nothing, as the construction scatters
  /// the materials of every stage, the bed's among them.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    world.BlockAccessor.GetBlockEntity(pos) is { } entity
    && !StructureStanding.Of(entity).Reached(FirstCourseStage)
      ? base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier)
      : [];
}
